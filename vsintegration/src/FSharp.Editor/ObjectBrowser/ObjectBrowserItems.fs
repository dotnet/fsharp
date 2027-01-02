// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Collections.Generic
open System.Collections.Immutable
open System.ComponentModel
open System.IO
open System.Linq
open System.Reflection.Metadata
open System.Reflection.PortableExecutable

open Microsoft.CodeAnalysis

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Symbols

/// Turns the F# symbol graph into the immutable item arrays an object list hands to the shell.
/// Every symbol access is guarded: an entity imported from a broken reference throws rather than
/// reporting itself unresolved, and one bad entity must not take the whole tree down.
[<RequireQualifiedAccess>]
module internal ObjectBrowserItems =

    /// FCS answers in 'T option; the tree speaks voption, so the conversion lives here at the boundary.
    let private tryGet (f: unit -> 'T option) =
        try
            match f () with
            | Some value -> ValueSome value
            | None -> ValueNone
        with _ ->
            ValueNone

    let private tryValue (f: unit -> 'T) =
        try
            ValueSome(f ())
        with _ ->
            ValueNone

    let private items (f: unit -> #seq<'T>) : seq<'T> =
        try
            f () :> seq<'T>
        with _ ->
            Seq.empty

    /// FCS reports no namespace for an entity nested in a module or a type. The tree lists it with its
    /// container, so it belongs to the container's namespace.
    let rec private namespaceOf (entity: FSharpEntity) =
        match tryGet (fun () -> entity.Namespace) with
        | ValueNone -> tryGet (fun () -> entity.DeclaringEntity) |> ValueOption.bind namespaceOf
        | ns -> ns

    let private accessibilityOf (symbol: FSharpSymbol) =
        tryValue (fun () -> symbol.Accessibility)

    let private isEditorHidden (attributes: seq<FSharpAttribute>) =
        try
            attributes
            |> Seq.exists (fun attr ->
                match attr.AttributeType.TryFullName with
                | Some "System.ComponentModel.EditorBrowsableAttribute" ->
                    attr.ConstructorArguments
                    |> Seq.exists (fun (_, value) ->
                        match value with
                        | :? int as state -> state = int EditorBrowsableState.Never
                        | _ -> false)
                | _ -> false)
        with _ ->
            false

    let private tryTypeKind (entity: FSharpEntity) =
        try
            if
                entity.IsUnresolved
                || entity.IsNamespace
                || entity.IsArrayType
                || entity.IsByRef
                || entity.IsMeasure
            then
                ValueNone
            elif entity.IsInterface then
                ValueSome ObjectTypeKind.Interface
            elif entity.IsEnum then
                ValueSome ObjectTypeKind.Enum
            elif entity.IsDelegate then
                ValueSome ObjectTypeKind.Delegate
            elif entity.IsFSharpExceptionDeclaration then
                ValueSome ObjectTypeKind.Exception
            elif entity.IsFSharpModule then
                ValueSome ObjectTypeKind.Module
            elif entity.IsValueType then
                ValueSome ObjectTypeKind.Struct
            else
                ValueSome ObjectTypeKind.Class
        with _ ->
            ValueNone

    let private isNamespace (entity: FSharpEntity) =
        try
            entity.IsNamespace
        with _ ->
            true

    let rec private compiledClassNameOf (entity: FSharpEntity) =
        match tryGet (fun () -> entity.TryFullName) with
        | ValueSome fullName ->
            match namespaceOf entity with
            // Checking the separator by index keeps `ns + "."` from being built for every entity.
            | ValueSome ns when
                fullName.Length > ns.Length
                && fullName[ns.Length] = '.'
                && fullName.StartsWith(ns, StringComparison.Ordinal)
                ->
                fullName.Substring(ns.Length + 1)
            | _ -> fullName
        // An abbreviation has no compiled name, so it gets the one a type in its place would have.
        | ValueNone ->
            let name =
                match items (fun () -> entity.GenericParameters) |> Seq.length with
                | 0 -> entity.DisplayNameCore
                | count -> $"%s{entity.DisplayNameCore}`%d{count}"

            match tryGet (fun () -> entity.DeclaringEntity) with
            | ValueSome container when not (isNamespace container) -> $"%s{compiledClassNameOf container}.%s{name}"
            | _ -> name

    /// Object Browser lists nested types alongside their containers, qualified by them: `Outer.Inner`.
    let private classNameOf entity =
        let compiledName = compiledClassNameOf entity

        if compiledName.IndexOf('`') < 0 then
            compiledName
        else
            let parameters =
                items (fun () -> entity.GenericParameters)
                |> Seq.map (fun parameter -> $"'%s{parameter.DisplayName}")
                |> Seq.toArray

            CSharpNames.withTypeArguments parameters compiledName

    let private qualify ns name =
        match ns with
        | ValueSome ns -> $"%s{ns}.%s{name}"
        | ValueNone -> name

    let private displayContext = FSharpDisplayContext.Empty.WithShortTypeNames true

    let private formatType (fsharpType: FSharpType) =
        try
            fsharpType.Format displayContext
        with _ ->
            ""

    let private instantiate (instantiation: TypeInstantiation) (fsharpType: FSharpType) =
        match instantiation with
        | [] -> fsharpType
        | _ -> fsharpType.Instantiate instantiation

    let private withSignature name signature =
        if String.IsNullOrEmpty signature then
            name
        else
            $"%s{name}: %s{signature}"

    // Entities

    /// A type that is not listed takes its nested types with it: FCS reports a public type as public even
    /// inside a private one.
    let private flatten (isListed: FSharpSymbol -> bool) (entity: FSharpEntity) =
        let rec collect (entity: FSharpEntity) =
            seq {
                let isNamespace = isNamespace entity

                if isNamespace || isListed entity then
                    if not isNamespace then
                        entity

                    for nested in items (fun () -> entity.NestedEntities) do
                        yield! collect nested
            }

        collect entity

    let private typesOfSignature isListed (signature: FSharpAssemblySignature) =
        items (fun () -> signature.Entities)
        |> Seq.collect (flatten isListed)
        |> Seq.filter (fun entity -> (tryTypeKind entity).IsSome)
        |> Seq.toImmutableArray

    let typesOfAssembly isListed (assembly: FSharpAssembly) =
        match tryValue (fun () -> assembly.Contents) with
        | ValueSome contents -> typesOfSignature isListed contents
        | ValueNone -> ImmutableArray.empty

    let private listAll (_: FSharpSymbol) = true

    let projectSymbols (signature: FSharpAssemblySignature) (context: FSharpProjectContext) =
        let referencedAssemblies = context.GetReferencedAssemblies() |> Seq.toImmutableArray

        let referencedNames =
            HashSet<string>(
                referencedAssemblies
                |> Seq.chooseV (fun assembly -> tryValue (fun () -> assembly.SimpleName)),
                StringComparer.OrdinalIgnoreCase
            )

        let isListed (symbol: FSharpSymbol) =
            match
                tryValue (fun () ->
                    not (referencedNames.Contains symbol.Assembly.SimpleName)
                    || symbol.IsAccessible context.AccessibilityRights)
            with
            | ValueSome isListed -> isListed
            | ValueNone -> false

        {
            Types = typesOfSignature listAll signature
            ReferencedAssemblies = referencedAssemblies
            IsListed = isListed
        }

    // Items

    let private typeItem projectId library (instantiation: TypeInstantiation) (entity: FSharpEntity) kind =
        let ns = namespaceOf entity
        let className = classNameOf entity
        let access = accessibilityOf entity

        let displayText =
            match instantiation with
            | [] -> className
            | _ ->
                let arguments = instantiation |> Seq.map (snd >> formatType) |> Seq.toArray
                CSharpNames.withTypeArguments arguments (compiledClassNameOf entity)

        {
            Data = ObjectItemData.Type(entity, kind, instantiation)
            DisplayText = displayText
            FullName = qualify ns displayText
            GlyphIndex = ObjectBrowserGlyph.forType kind access
            IsHidden = isEditorHidden (items (fun () -> entity.Attributes))
            Accessibility = access
            NavPath =
                ValueSome
                    {
                        Library = library
                        Namespace = ns
                        Class = ValueSome className
                        Member = ValueNone
                        CanonicalMember = ValueNone
                    }
            ProjectId = projectId
        }

    /// The container facts (namespace, class name, qualified container) are entity-level and are
    /// computed once per entity, not once per member.
    let private memberItem projectId library ns className container (symbol: FSharpSymbol) kind isInherited name displayText =
        let access = accessibilityOf symbol

        let canonicalName =
            tryValue (fun () -> CSharpNames.tryMemberName symbol)
            |> ValueOption.flatten
            |> ValueOption.defaultValue name

        {
            Data = ObjectItemData.Member(symbol, kind, isInherited)
            DisplayText = displayText
            FullName = $"%s{container}.%s{displayText}"
            GlyphIndex = ObjectBrowserGlyph.forMember kind access
            IsHidden = false
            Accessibility = access
            NavPath =
                ValueSome
                    {
                        Library = library
                        Namespace = ns
                        Class = ValueSome className
                        Member = ValueSome name
                        CanonicalMember = ValueSome canonicalName
                    }
            ProjectId = projectId
        }

    let private namespaceItem projectId library name types =
        {
            Data = ObjectItemData.Namespace types
            DisplayText = name
            FullName = name
            GlyphIndex = ObjectBrowserGlyph.forNamespace
            IsHidden = false
            Accessibility = ValueNone
            NavPath =
                ValueSome
                    {
                        Library = library
                        Namespace = ValueSome name
                        Class = ValueNone
                        Member = ValueNone
                        CanonicalMember = ValueNone
                    }
            ProjectId = projectId
        }

    let projectItem projectId name =
        {
            Data = ObjectItemData.Project
            DisplayText = name
            FullName = name
            GlyphIndex = ObjectBrowserGlyph.forProject
            IsHidden = false
            Accessibility = ValueNone
            NavPath =
                ValueSome
                    {
                        Library = name
                        Namespace = ValueNone
                        Class = ValueNone
                        Member = ValueNone
                        CanonicalMember = ValueNone
                    }
            ProjectId = projectId
        }

    /// The nav path carries the display name, not the assembly path: `LocateNavInfoNode` resolves
    /// nodes against display text, so canonical nav-info nodes must be spelled the same way.
    let referenceItem projectId name (path: string voption) =
        {
            Data = ObjectItemData.Reference(name, path, ReferenceOwner.FSharp)
            DisplayText = name
            FullName = name
            GlyphIndex = ObjectBrowserGlyph.forAssembly
            IsHidden = false
            Accessibility = ValueNone
            NavPath =
                ValueSome
                    {
                        Library = name
                        Namespace = ValueNone
                        Class = ValueNone
                        Member = ValueNone
                        CanonicalMember = ValueNone
                    }
            ProjectId = projectId
        }

    let referenceItemsOfProject (project: Project) =
        seq {
            for reference in project.MetadataReferences.OfType<PortableExecutableReference>() do
                reference.FilePath

            for reference in project.ProjectReferences do
                match project.Solution.GetProject reference.ProjectId with
                | null -> ()
                | referencedProject -> referencedProject.OutputFilePath
        }
        |> Seq.filter (String.IsNullOrWhiteSpace >> not)
        |> Seq.map (fun path -> referenceItem project.Id (Path.GetFileNameWithoutExtension path) (ValueSome path))
        |> Seq.sortBy _.DisplayText
        |> Seq.toImmutableArray

    let private isFSharpAssembly (reader: MetadataReader) =
        let isMarker (name: StringHandle) =
            reader.StringComparer.Equals(name, nameof FSharpInterfaceDataVersionAttribute)

        reader.GetAssemblyDefinition().GetCustomAttributes()
        |> Seq.exists (fun handle ->
            let constructor = (reader.GetCustomAttribute handle).Constructor

            match constructor.Kind with
            | HandleKind.MemberReference ->
                let owner =
                    (reader.GetMemberReference(MemberReferenceHandle.op_Explicit constructor)).Parent

                owner.Kind = HandleKind.TypeReference
                && isMarker (reader.GetTypeReference(TypeReferenceHandle.op_Explicit owner)).Name
            // FSharp.Core defines the attribute it carries.
            | HandleKind.MethodDefinition ->
                let definition =
                    reader.GetMethodDefinition(MethodDefinitionHandle.op_Explicit constructor)

                isMarker (reader.GetTypeDefinition(definition.GetDeclaringType())).Name
            | _ -> false)

    /// ValueNone for a native library or a module without an assembly manifest.
    let readAssemblyFile (path: string) =
        use stream =
            new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite ||| FileShare.Delete)

        use file = new PEReader(stream)

        if file.HasMetadata && file.GetMetadataReader().IsAssembly then
            let reader = file.GetMetadataReader()

            ValueSome
                {
                    Version = reader.GetAssemblyDefinition().Version
                    IsFSharp = isFSharpAssembly reader
                }
        else
            ValueNone

    /// An assembly a C# or VB project references too belongs to that language, unless it was compiled from F#.
    let private ownerOfReference tryReadAssembly (solution: Solution) =
        let otherPaths =
            HashSet<string>(
                seq {
                    for project in solution.Projects do
                        if
                            project.Language = LanguageNames.CSharp
                            || project.Language = LanguageNames.VisualBasic
                        then
                            for reference in project.MetadataReferences.OfType<PortableExecutableReference>() do
                                if not (String.IsNullOrWhiteSpace reference.FilePath) then
                                    reference.FilePath
                },
                StringComparer.OrdinalIgnoreCase
            )

        let otherPathsByName =
            otherPaths.ToLookup(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase)

        fun (path: string) ->
            let sameName = otherPathsByName[Path.GetFileNameWithoutExtension path]

            if Seq.isEmpty sameName then
                ReferenceOwner.FSharp
            else
                match tryReadAssembly path with
                | ValueSome { IsFSharp = false; Version = version } ->
                    let hasSameVersion other =
                        match tryReadAssembly other with
                        | ValueSome info -> info.Version = version
                        | ValueNone -> false

                    if otherPaths.Contains path || sameName |> Seq.exists hasSameVersion then
                        ReferenceOwner.OtherLanguage
                    else
                        ReferenceOwner.FSharp
                | _ -> ReferenceOwner.FSharp

    /// The assemblies Object Browser lists beside the projects. A referenced project already has a row
    /// of its own, so its output is left out.
    let referenceItemsOfProjects (tryReadAssembly: string -> AssemblyFileInfo voption) (solution: Solution) (projects: Project seq) =
        let projectOutputs =
            HashSet<string>(
                seq {
                    for project in solution.Projects do
                        project.OutputFilePath
                        project.OutputRefFilePath
                },
                StringComparer.OrdinalIgnoreCase
            )

        let ownerOf = ownerOfReference tryReadAssembly solution

        let listed =
            Dictionary<string, ResizeArray<string>>(StringComparer.OrdinalIgnoreCase)

        let versionOf path =
            tryReadAssembly path |> ValueOption.map _.Version

        /// Projects can reference different versions of an assembly. The files are read only when the names
        /// are equal and the paths are not.
        let isNew name path =
            match listed.TryGetValue name with
            | true, paths ->
                let isListed =
                    paths.Exists(fun other -> String.Equals(other, path, StringComparison.OrdinalIgnoreCase))
                    || (let version = versionOf path
                        paths.Exists(fun other -> versionOf other = version))

                if not isListed then
                    paths.Add path

                not isListed
            | _ ->
                listed[name] <- ResizeArray [ path ]
                true

        seq {
            for project in projects do
                for item in referenceItemsOfProject project do
                    match item.Data with
                    | ObjectItemData.Reference(name, (ValueSome path as assemblyPath), _) ->
                        if not (projectOutputs.Contains path) && isNew name path then
                            { item with
                                Data = ObjectItemData.Reference(name, assemblyPath, ownerOf path)
                            }
                    | _ -> ()
        }
        |> Seq.toImmutableArray

    let haveReferencesChanged (oldProject: Project) (newProject: Project) =
        let changes = newProject.GetChanges oldProject

        changes.GetAddedMetadataReferences().Any()
        || changes.GetRemovedMetadataReferences().Any()
        || changes.GetAddedProjectReferences().Any()
        || changes.GetRemovedProjectReferences().Any()

    let tryFindReferencedAssembly (symbols: ProjectSymbols) (name: string) =
        let matches (assembly: FSharpAssembly) =
            match tryValue (fun () -> assembly.SimpleName) with
            | ValueSome simpleName -> String.Equals(simpleName, name, StringComparison.OrdinalIgnoreCase)
            | ValueNone -> false

        symbols.ReferencedAssemblies |> Seq.tryFindV matches

    let folderItem projectId name childKind =
        {
            Data = ObjectItemData.Folder childKind
            DisplayText = name
            FullName = name
            GlyphIndex = ObjectBrowserGlyph.forFolder
            IsHidden = false
            Accessibility = ValueNone
            NavPath = ValueNone
            ProjectId = projectId
        }

    let pendingItem projectId =
        let text = SR.ObjectBrowserPending()

        {
            Data = ObjectItemData.Pending
            DisplayText = text
            FullName = text
            GlyphIndex = ObjectBrowserGlyph.forPending
            IsHidden = false
            Accessibility = ValueNone
            NavPath = ValueNone
            ProjectId = projectId
        }

    // Lists

    let typeItems projectId library (types: FSharpEntity seq) =
        seq {
            for entity in types do
                match tryTypeKind entity with
                | ValueSome kind -> typeItem projectId library [] entity kind
                | ValueNone -> ()
        }
        |> Seq.sortBy _.DisplayText
        |> Seq.toImmutableArray

    let namespaceItems projectId library (types: FSharpEntity seq) =
        seq {
            for entity in types do
                match namespaceOf entity with
                | ValueSome ns -> ns, entity
                | ValueNone -> ()
        }
        |> Seq.groupBy fst
        |> Seq.map (fun (ns, group) -> namespaceItem projectId library ns (group |> Seq.map snd |> Seq.toImmutableArray))
        |> Seq.sortBy _.DisplayText
        |> Seq.toImmutableArray

    /// Types that sit directly under the project or assembly, outside any namespace.
    let globalTypeItems projectId library (types: FSharpEntity seq) =
        types
        |> Seq.filter (fun entity -> (namespaceOf entity).IsNone)
        |> typeItems projectId library

    let private valueKind (value: FSharpMemberOrFunctionOrValue) =
        if value.IsProperty then
            ObjectMemberKind.Property
        elif value.IsEvent then
            ObjectMemberKind.Event
        elif value.LiteralValue.IsSome then
            ObjectMemberKind.Constant
        elif value.CompiledName.StartsWith("op_", StringComparison.Ordinal) then
            ObjectMemberKind.Operator
        elif not value.IsMember && not value.FullType.IsFunctionType then
            ObjectMemberKind.Field
        else
            ObjectMemberKind.Method

    let private isBrowsableValue (value: FSharpMemberOrFunctionOrValue) =
        not value.IsCompilerGenerated
        && not value.IsPropertyGetterMethod
        && not value.IsPropertySetterMethod
        && not value.IsEventAddMethod
        && not value.IsEventRemoveMethod

    /// `DisplayName` is what source has to write: a keyword or a name with a space comes in backticks, which
    /// the tree leaves out, and an operator in parentheses, which it keeps.
    let private memberNameOf (value: FSharpMemberOrFunctionOrValue) =
        let name = value.DisplayName

        if name.StartsWith("``", StringComparison.Ordinal) then
            value.DisplayNameCore
        else
            name

    let private implementedSignature (value: FSharpMemberOrFunctionOrValue) =
        if value.IsExplicitInterfaceImplementation then
            Seq.tryHeadV value.ImplementedAbstractSignatures
        else
            ValueNone

    /// FCS gives a constructor from metadata the return type of its IL method, `unit`.
    let private constructorSignature (value: FSharpMemberOrFunctionOrValue) (format: FSharpType -> string) =
        let returnsUnit = "-> unit"
        let signature = format value.FullType

        match value.DeclaringEntity with
        | Some entity when signature.EndsWith(returnsUnit, StringComparison.Ordinal) ->
            $"%s{signature.Substring(0, signature.Length - returnsUnit.Length)}-> %s{format (entity.AsType())}"
        | _ -> signature

    /// The name, the kind and the signature a value is listed with; ValueNone leaves it out. Formatting a type
    /// is the slow part and a search drops most values by name, so the signature is computed on request, with
    /// the types written by the function it gets.
    let private tryDescribeValue (value: FSharpMemberOrFunctionOrValue) =
        match implementedSignature value with
        | _ when not (isBrowsableValue value) -> ValueNone
        // FCS names a constructor "``.ctor``"; F# source and signatures spell it `new`.
        | ValueNone when value.IsConstructor -> ValueSome(struct ("new", valueKind value, constructorSignature value))
        | ValueNone -> ValueSome(struct (memberNameOf value, valueKind value, (fun format -> format value.FullType)))
        // FCS has no property or event for one that implements an interface, only the accessors, and it
        // does not report them as accessors.
        | ValueSome signature ->
            let isAccessor (prefix: string) =
                signature.Name.StartsWith(prefix, StringComparison.Ordinal)

            let name = $"%s{formatType signature.DeclaringType}.%s{memberNameOf value}"

            if isAccessor "add_" || isAccessor "remove_" then
                ValueNone
            elif isAccessor "get_" then
                ValueSome(struct (name, ObjectMemberKind.Property, (fun format -> format value.ReturnParameter.Type)))
            elif isAccessor "set_" then
                let newValueType () =
                    (value.CurriedParameterGroups |> Seq.concat |> Seq.last).Type

                ValueSome(struct (name, ObjectMemberKind.Property, (fun format -> format (newValueType ()))))
            else
                ValueSome(struct (name, valueKind value, (fun format -> format value.FullType)))

    /// A derived type sees neither the constructors nor the private members of its base, and reaches
    /// what implements an interface only through the interface.
    let private isInheritable (value: FSharpMemberOrFunctionOrValue) =
        not value.IsConstructor
        && not value.IsExplicitInterfaceImplementation
        && not value.Accessibility.IsPrivate

    let private caseFieldText (field: FSharpField) =
        let fieldType = formatType field.FieldType

        let fieldType =
            if field.FieldType.IsFunctionType || field.FieldType.IsTupleType then
                $"(%s{fieldType})"
            else
                fieldType

        if field.IsNameGenerated then
            fieldType
        else
            $"%s{field.Name}: %s{fieldType}"

    let private caseText (case: FSharpUnionCase) =
        match case.Fields |> Seq.map caseFieldText |> String.concat " * " with
        | "" -> case.Name
        | fields -> $"%s{case.Name} of %s{fields}"

    /// One guard per produced item: a member that throws on any property is skipped, and cannot
    /// take its siblings down with it.
    let private declaredMemberItems
        projectId
        library
        (isListed: FSharpSymbol -> bool)
        isInherited
        (includeName: string -> bool)
        (instantiation: TypeInstantiation)
        (entity: FSharpEntity)
        =
        let ns = namespaceOf entity
        let className = classNameOf entity
        let container = qualify ns className
        let isEnum = tryTypeKind entity = ValueSome ObjectTypeKind.Enum

        let make (symbol: #FSharpSymbol) =
            memberItem projectId library ns className container symbol

        let makeWithSignature symbol kind name (signature: (FSharpType -> string) -> string) =
            let declared = withSignature name (signature formatType)

            let displayed =
                match instantiation with
                | [] -> declared
                | _ -> withSignature name (signature (instantiate instantiation >> formatType))

            make symbol kind isInherited declared displayed

        seq {
            for value in items (fun () -> entity.MembersFunctionsAndValues) do
                match
                    tryValue (fun () ->
                        match tryDescribeValue value with
                        | ValueSome(struct (name, kind, signature)) when
                            includeName name && (not isInherited || isInheritable value) && isListed value
                            ->
                            ValueSome(makeWithSignature value kind name signature)
                        | _ -> ValueNone)
                with
                | ValueSome(ValueSome item) -> item
                | _ -> ()

            for field in items (fun () -> entity.FSharpFields) do
                match
                    tryValue (fun () ->
                        if
                            not field.IsCompilerGenerated
                            // The field that holds the number behind an enum value.
                            && not (isEnum && field.Name = "value__")
                            && includeName field.Name
                            && (not isInherited || not field.Accessibility.IsPrivate)
                            && isListed field
                        then
                            // Every value of an enum has the type of the enum, so the type is not repeated.
                            if isEnum then
                                ValueSome(make field ObjectMemberKind.EnumMember isInherited field.Name field.Name)
                            else
                                let kind =
                                    if field.IsLiteral then
                                        ObjectMemberKind.Constant
                                    else
                                        ObjectMemberKind.Field

                                ValueSome(makeWithSignature field kind field.Name (fun format -> format field.FieldType))
                        else
                            ValueNone)
                with
                | ValueSome(ValueSome item) -> item
                | _ -> ()

            for case in items (fun () -> entity.UnionCases) do
                match
                    tryValue (fun () ->
                        if includeName case.Name && isListed case then
                            let text = caseText case
                            ValueSome(make case ObjectMemberKind.EnumMember isInherited text text)
                        else
                            ValueNone)
                with
                | ValueSome(ValueSome item) -> item
                | _ -> ()
        }
        // An abstract member and its default implementation are two symbols with one signature, and so
        // are the two accessors of a property that implements an interface.
        |> Seq.distinctBy _.DisplayText
        |> Seq.toImmutableArray

    let private includeAllNames (_: string) = true

    /// The definition of a base type, with the arguments it has in a derived type of this instantiation.
    let private tryBase instantiation (baseType: FSharpType) =
        tryValue (fun () ->
            let baseType = instantiate instantiation baseType

            if baseType.HasTypeDefinition then
                let definition = baseType.TypeDefinition
                ValueSome(struct (definition, (Seq.zip definition.GenericParameters baseType.GenericArguments |> Seq.toList)))
            else
                ValueNone)
        |> ValueOption.flatten

    let private tryBaseEntity instantiation (entity: FSharpEntity) =
        tryGet (fun () -> entity.BaseType) |> ValueOption.bind (tryBase instantiation)

    /// What a type inherits can come from another assembly, and is found there.
    let private libraryOfBase library (entity: FSharpEntity) (baseEntity: FSharpEntity) =
        match tryValue (fun () -> struct (entity.Assembly.SimpleName, baseEntity.Assembly.SimpleName)) with
        | ValueSome(struct (own, other)) when not (String.Equals(own, other, StringComparison.OrdinalIgnoreCase)) -> other
        | _ -> library

    let memberItems projectId library isListed instantiation (entity: FSharpEntity) =
        let declared =
            declaredMemberItems projectId library isListed false includeAllNames instantiation entity

        let seen =
            HashSet<string>(declared |> Seq.map _.DisplayText, StringComparer.Ordinal)

        let rec inherited library instantiation (entity: FSharpEntity) depth =
            seq {
                if depth < 16 then
                    match tryBaseEntity instantiation entity with
                    | ValueSome(struct (baseEntity, baseInstantiation)) ->
                        let library = libraryOfBase library entity baseEntity

                        yield!
                            declaredMemberItems projectId library isListed true includeAllNames baseInstantiation baseEntity
                            |> Seq.filter (fun item -> seen.Add item.DisplayText)

                        yield! inherited library baseInstantiation baseEntity (depth + 1)
                    | ValueNone -> ()
            }

        seq {
            yield! declared |> Seq.sortBy _.DisplayText
            yield! inherited library instantiation entity 0
        }
        |> Seq.toImmutableArray

    let baseTypeItems projectId library instantiation (entity: FSharpEntity) =
        seq {
            match tryBaseEntity instantiation entity with
            | ValueSome baseEntity -> baseEntity
            | ValueNone -> ()

            for interfaceType in items (fun () -> entity.DeclaredInterfaces) do
                match tryBase instantiation interfaceType with
                | ValueSome definition -> definition
                | ValueNone -> ()
        }
        |> Seq.chooseV (fun struct (baseEntity, baseInstantiation) ->
            tryTypeKind baseEntity
            |> ValueOption.map (typeItem projectId (libraryOfBase library entity baseEntity) baseInstantiation baseEntity))
        |> Seq.sortBy _.DisplayText
        |> Seq.toImmutableArray

    /// Nothing sits above a module or a root interface, so neither offers a Base Types folder. The other
    /// kinds are not looked at: this runs for every visible row during paint.
    let hasBaseTypes (entity: FSharpEntity) kind =
        match kind with
        | ObjectTypeKind.Module -> false
        | ObjectTypeKind.Interface -> not (Seq.isEmpty (items (fun () -> entity.DeclaredInterfaces)))
        | _ -> true

    let private searchMembers projectId library isListed (searchText: string) (entity: FSharpEntity) =
        let container = qualify (namespaceOf entity) (classNameOf entity)

        let includeName name =
            $"%s{container}.%s{name}".IndexOf(searchText, StringComparison.OrdinalIgnoreCase)
            >= 0

        declaredMemberItems projectId library isListed false includeName [] entity

    /// Rows are made only for what matches: its qualified name contains the text. Inherited members are
    /// skipped; a hit on one is reported under its declaring type anyway.
    let private searchItems projectId library isListed childKind (searchText: string) (types: FSharpEntity seq) =
        let matches (fullName: string) =
            fullName.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0

        match childKind with
        | ObjectListKind.Namespaces ->
            namespaceItems projectId library types
            |> Seq.filter (fun item -> matches item.FullName)
            |> Seq.toImmutableArray
        | ObjectListKind.Members ->
            types
            |> Seq.collect (searchMembers projectId library isListed searchText)
            |> Seq.toImmutableArray
        | _ ->
            types
            |> Seq.filter (fun entity -> matches (qualify (namespaceOf entity) (classNameOf entity)))
            |> typeItems projectId library

    /// Searches what the rows of projects and assemblies hold. The first row tells when a project is still being
    /// checked, so that nothing found in it does not read as "no matches".
    /// The result is asked for again after every edit, and the assemblies take most of the time, so what they gave is
    /// kept until the version of the references moves.
    let search
        (tryGetSymbols: ProjectId -> ProjectSymbols voption)
        (referencesVersion: ProjectId -> uint32)
        childKind
        (searchText: string)
        (readRows: unit -> ImmutableArray<ObjectListItem>)
        =
        let kept =
            Dictionary<struct (ProjectId * string), struct (uint32 * ImmutableArray<ObjectListItem>)>()

        let searchRow (row: ObjectListItem) version symbols =
            let searchTypes =
                searchItems row.ProjectId row.DisplayText symbols.IsListed childKind searchText

            match row.Data with
            | ObjectItemData.Project -> searchTypes symbols.Types
            | ObjectItemData.Reference(name, _, _) ->
                let key = struct (row.ProjectId, name)

                match kept.TryGetValue key with
                | true, struct (keptVersion, found) when keptVersion = version -> found
                | _ ->
                    let found =
                        match tryFindReferencedAssembly symbols name with
                        | ValueSome assembly -> assembly |> typesOfAssembly symbols.IsListed |> searchTypes
                        | ValueNone -> ImmutableArray.empty

                    kept[key] <- struct (version, found)
                    found
            | _ -> ImmutableArray.empty

        fun () ->
            let rows = readRows ()

            // The version goes first: a check that lands in between makes the next search read more, not less.
            let states = Dictionary<ProjectId, struct (uint32 * ProjectSymbols voption)>()

            for row in rows do
                if not (states.ContainsKey row.ProjectId) then
                    states[row.ProjectId] <- struct (referencesVersion row.ProjectId, tryGetSymbols row.ProjectId)

            let isPending (row: ObjectListItem) =
                let struct (_, symbols) = states[row.ProjectId]
                symbols.IsNone

            seq {
                match rows |> Seq.tryFindV isPending with
                | ValueSome row -> pendingItem row.ProjectId
                | ValueNone -> ()

                for row in rows do
                    match states[row.ProjectId] with
                    | struct (version, ValueSome symbols) -> yield! searchRow row version symbols
                    | _ -> ()
            }
            |> Seq.toImmutableArray

    let trySymbol (item: ObjectListItem) =
        match item.Data with
        | ObjectItemData.Type(entity = entity) -> ValueSome(entity :> FSharpSymbol)
        | ObjectItemData.Member(symbol, _, _) -> ValueSome symbol
        | _ -> ValueNone

    let tryDeclarationRange (item: ObjectListItem) =
        trySymbol item
        |> ValueOption.bind (fun symbol -> tryGet (fun () -> symbol.DeclarationLocation))
