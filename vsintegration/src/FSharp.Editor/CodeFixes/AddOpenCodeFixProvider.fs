// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Composition
open System.Collections.Generic
open System.Collections.Immutable
open System.Runtime.CompilerServices
open System.Threading

open Microsoft.CodeAnalysis.Text
open Microsoft.CodeAnalysis.CodeFixes

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.EditorServices
open FSharp.Compiler.Symbols
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text

open CancellableTasks

[<RequireQualifiedAccess>]
type internal MemberReceiver =
    | Value of FSharpType voption
    | Type of FSharpEntity

type internal ReceiverTypes =
    {
        Receiver: FSharpType
        // The receiver, its base types and its interfaces, each under the name of its definition.
        Named: ResizeArray<struct (string * FSharpType)>
    }

type internal EntityFinder =
    (ShortIdents option * ShortIdents option * ShortIdents option * ShortIdents)
        -> struct (InsertionContextEntity * InsertionContext * int)[]

type internal NameCandidate =
    {
        Entity: InsertionContextEntity
        Context: InsertionContext
        Symbol: AssemblySymbol
        NamespaceIdentCount: int
    }

[<ExportCodeFixProvider(FSharpConstants.FSharpLanguageName, Name = CodeFix.AddOpen); Shared>]
type internal AddOpenCodeFixProvider [<ImportingConstructor>] (assemblyContentProvider: AssemblyContentProvider) =
    inherit CodeFixProvider()

    let maxOpenSuggestions = 5
    let maxQualifySuggestions = 3

    let systemFirst (name: ReadOnlySpan<char>) (sortText: string) =
        let isInSystem =
            name.Equals("System".AsSpan(), StringComparison.Ordinal)
            || name.StartsWith("System.".AsSpan(), StringComparison.Ordinal)

        (if isInSystem then 0 else 1), sortText

    let openOrder (declaration: string) =
        // A name in double backticks may hold spaces, so what follows the keywords is the name.
        let keywords =
            if declaration.StartsWith("open type ", StringComparison.Ordinal) then
                "open type "
            else
                "open "

        systemFirst (declaration.AsSpan keywords.Length) declaration

    let qualificationOrder (fullName: string) =
        systemFirst (fullName.AsSpan()) fullName

    let fixUnderscoresInMenuText (text: string) = text.Replace("_", "__")

    let qualifySymbolFix (firstIdentSpan: TextSpan) (fullName, qualifier) =
        {
            Name = CodeFix.AddOpen
            Message = fixUnderscoresInMenuText fullName
            Changes = [ TextChange(firstIdentSpan, qualifier) ]
        }

    // An open below the use would not bring the name into scope, as for an attribute on the header of a module.
    let tryOpenNamespaceFix (useStart: int) parseTree ctx name declaration multipleNames sourceText =
        let displayText = declaration + (if multipleNames then " (" + name + ")" else "")

        let change =
            OpenDeclarationHelper.getOpenDeclarationChange parseTree sourceText ctx declaration

        if change.Span.Start > useStart then
            None
        else
            Some
                {
                    Name = CodeFix.AddOpen
                    Message = fixUnderscoresInMenuText displayText
                    Changes = [ change ]
                }

    let declaringEntity (symbol: FSharpSymbol) =
        match symbol with
        | :? FSharpEntity as entity -> entity.DeclaringEntity
        | :? FSharpMemberOrFunctionOrValue as mfv -> mfv.DeclaringEntity
        | _ -> None

    let rec tryFindModuleOrTypeNamedByLeading (leadingIdentCount: int) (nameIdentCount: int) (symbol: FSharpSymbol) =
        match declaringEntity symbol with
        | Some parent when not parent.IsNamespace ->
            if nameIdentCount - 1 = leadingIdentCount then
                ValueSome parent
            else
                tryFindModuleOrTypeNamedByLeading leadingIdentCount (nameIdentCount - 1) parent
        | _ -> ValueNone

    let isCSharpStyleExtension (method: FSharpMemberOrFunctionOrValue) =
        not method.IsExtensionMember && method.HasAttribute<ExtensionAttribute>()

    let tryGetOpenDeclaration (candidate: NameCandidate) ns =
        let symbol = candidate.Symbol

        match symbol.Symbol, tryFindModuleOrTypeNamedByLeading candidate.NamespaceIdentCount symbol.CleanedIdents.Length symbol.Symbol with
        | (:? FSharpMemberOrFunctionOrValue as method), _ when isCSharpStyleExtension method -> ValueNone
        | _, ValueSome opened when opened.IsFSharpModule -> ValueSome $"open {ns}"
        | _, ValueSome opened when opened.GenericParameters.Count > 0 -> ValueNone
        | _, ValueSome _ -> ValueSome $"open type {ns}"
        | _, ValueNone -> ValueSome $"open {ns}"

    let isReachedByName (symbol: AssemblySymbol) =
        match symbol.Symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv -> not mfv.IsExtensionMember
        | _ -> true

    let isQualifiable (entity: InsertionContextEntity) = not (entity.LastIdent.StartsWith "op_")

    let memberReceiverOf (symbol: FSharpSymbol option) =
        match symbol with
        | Some(:? FSharpEntity as entity) when entity.IsNamespace || entity.IsFSharpModule -> ValueNone
        | Some(:? FSharpEntity as entity) -> ValueSome(MemberReceiver.Type entity)
        | Some(:? FSharpMemberOrFunctionOrValue as value) -> ValueSome(MemberReceiver.Value(ValueSome value.FullType))
        | Some(:? FSharpField as field) -> ValueSome(MemberReceiver.Value(ValueSome field.FieldType))
        | Some(:? FSharpParameter as parameter) -> ValueSome(MemberReceiver.Value(ValueSome parameter.Type))
        | Some _ -> ValueSome(MemberReceiver.Value ValueNone)
        | None -> ValueNone

    let tryGetMemberReceiver
        (parseResults: FSharpParseFileResults)
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (longIdent: LongIdent)
        (unresolvedIdentRange: range)
        =
        match ParsedInput.GetRangeOfExprLeftOfDot(unresolvedIdentRange.Start, parseResults.ParseTree) with
        | Some receiverRange when not (Position.posGt receiverRange.End unresolvedIdentRange.Start) ->
            match longIdent |> List.takeWhile (fun ident -> ident.idRange <> unresolvedIdentRange) with
            | [] -> ValueSome(MemberReceiver.Value ValueNone)
            | receiverIdents ->
                let lastIdent = List.last receiverIdents
                let lineText = sourceText.Lines[Line.toZ lastIdent.idRange.EndLine].ToString()

                checkResults.GetSymbolUseAtLocation(
                    lastIdent.idRange.EndLine,
                    lastIdent.idRange.EndColumn,
                    lineText,
                    receiverIdents |> List.map _.idText
                )
                |> Option.map _.Symbol
                |> memberReceiverOf
        | _ -> ValueNone

    let tryGetDefinitionName (ty: FSharpType) =
        let ty = ty.ErasedType

        if ty.HasTypeDefinition then
            ty.TypeDefinition.TryFullName
        else
            None

    let getReceiverTypes (receiver: FSharpType) =
        let named = ResizeArray()
        let names = HashSet<string>(StringComparer.Ordinal)

        // An anonymous record has no definition, but has a base type.
        let rec addWithBaseTypes (ty: FSharpType) =
            match tryGetDefinitionName ty with
            | Some name when names.Add name ->
                named.Add(struct (name, ty))
                ty.BaseType |> Option.iter addWithBaseTypes
            | Some _ -> ()
            | None -> ty.BaseType |> Option.iter addWithBaseTypes

        addWithBaseTypes receiver

        for implemented in receiver.AllInterfaces do
            match tryGetDefinitionName implemented with
            | Some name -> named.Add(struct (name, implemented))
            | None -> ()

        { Receiver = receiver; Named = named }

    let hasPublicDefaultConstructor (entity: FSharpEntity) =
        entity.MembersFunctionsAndValues
        |> Seq.exists (fun candidate ->
            candidate.IsConstructor
            && candidate.Accessibility.IsPublic
            && candidate.CurriedParameterGroups |> Seq.forall (fun group -> group.Count = 0))

    let unmanagedPrimitives =
        HashSet<string>(
            [
                "System.Boolean"
                "System.Byte"
                "System.SByte"
                "System.Int16"
                "System.UInt16"
                "System.Int32"
                "System.UInt32"
                "System.Int64"
                "System.UInt64"
                "System.IntPtr"
                "System.UIntPtr"
                "System.Char"
                "System.Single"
                "System.Double"
                "System.Decimal"
            ],
            StringComparer.Ordinal
        )

    let isStructType (ty: FSharpType) =
        if ty.HasTypeDefinition then
            ty.TypeDefinition.IsValueType
        elif ty.IsAnonRecordType then
            // Only the base type tells a struct anonymous record from a reference one.
            ty.BaseType |> Option.bind tryGetDefinitionName = Some "System.ValueType"
        else
            ty.IsStructTupleType

    // Follows the compiler, which does not look at the fields of an imported struct.
    // The depth bounds a struct whose fields mention ever larger instantiations of itself.
    let rec isUnmanaged (depth: int) (ty: FSharpType) =
        let ty = ty.StripAbbreviations()
        // Erasure turns a struct tuple into an imported `ValueTuple`, whose fields are not looked at.
        let ty = if ty.IsStructTupleType then ty else ty.ErasedType

        depth < 16
        && if ty.HasTypeDefinition then
               let definition = ty.TypeDefinition

               match definition.TryFullName with
               | Some name when unmanagedPrimitives.Contains name -> true
               | _ when definition.IsEnum -> true
               | _ when not definition.IsValueType -> false
               | _ ->
                   let instantiation =
                       Seq.zip definition.GenericParameters ty.GenericArguments |> Seq.toList

                   let isUnmanagedField (field: FSharpField) =
                       field.IsStatic
                       || isUnmanaged (depth + 1) (field.FieldType.Instantiate instantiation)

                   if definition.IsFSharpUnion then
                       definition.UnionCases
                       |> Seq.forall (fun unionCase -> Seq.forall isUnmanagedField unionCase.Fields)
                   else
                       Seq.forall isUnmanagedField definition.FSharpFields
           else
               isStructType ty && Seq.forall (isUnmanaged (depth + 1)) ty.GenericArguments

    // The underlying type of an enum is that of its `value__` field.
    let isEnumOf (underlying: FSharpType) (ty: FSharpType) =
        ty.HasTypeDefinition
        && ty.TypeDefinition.IsEnum
        && (underlying.IsGenericParameter
            || ty.TypeDefinition.FSharpFields
               |> Seq.exists (fun field ->
                   String.Equals(field.Name, "value__", StringComparison.Ordinal)
                   && tryGetDefinitionName field.FieldType = tryGetDefinitionName underlying))

    let meetsKindConstraint (actual: FSharpType) (typeConstraint: FSharpGenericParameterConstraint) =
        let ty = actual.ErasedType

        (not typeConstraint.IsNonNullableValueTypeConstraint
         || isStructType ty && tryGetDefinitionName ty <> Some "System.Nullable`1")
        && (not typeConstraint.IsReferenceTypeConstraint || not (isStructType ty))
        && (not typeConstraint.IsUnmanagedConstraint || isUnmanaged 0 actual)
        && (not typeConstraint.IsEnumConstraint
            || isEnumOf typeConstraint.EnumConstraintTarget ty)
        && (not typeConstraint.IsRequiresDefaultConstructorConstraint
            || isStructType ty
            || ty.HasTypeDefinition && hasPublicDefaultConstructor ty.TypeDefinition)

    // The depth bounds a constraint that mentions its own parameter.
    let rec fitsType (depth: int) (extended: FSharpType) (actual: FSharpType) : bool =
        if depth > 8 || actual.IsGenericParameter then
            true
        elif extended.IsGenericParameter then
            fitsParameter depth extended.GenericParameter actual
        else
            tryGetDefinitionName extended = tryGetDefinitionName actual
            && fitsArguments depth extended actual

    and fitsArguments (depth: int) (extended: FSharpType) (actual: FSharpType) : bool =
        let extendedArguments = extended.ErasedType.GenericArguments
        let actualArguments = actual.ErasedType.GenericArguments

        extendedArguments.Count = actualArguments.Count
        && Seq.forall2 (fitsType (depth + 1)) extendedArguments actualArguments

    and fitsOneOf (depth: int) (extended: FSharpType) (actual: ReceiverTypes) : bool =
        match tryGetDefinitionName extended with
        | Some extendedName -> actual.Named.Exists(fun struct (name, ty) -> name = extendedName && fitsArguments depth extended ty)
        | None -> fitsType depth extended actual.Receiver

    and fitsParameter (depth: int) (parameter: FSharpGenericParameter) (actual: FSharpType) : bool =
        actual.IsGenericParameter
        || parameter.Constraints
           |> Seq.forall (fun typeConstraint ->
               meetsKindConstraint actual typeConstraint
               && (not typeConstraint.IsDelegateConstraint
                   || fitsDelegate depth typeConstraint.DelegateConstraintData actual)
               && (not typeConstraint.IsCoercesToConstraint
                   || typeConstraint.CoercesToTarget.IsGenericParameter
                   || fitsOneOf (depth + 1) typeConstraint.CoercesToTarget (getReceiverTypes actual)))

    // A standard delegate takes an object before the arguments that the constraint names.
    and fitsDelegate (depth: int) (constrained: FSharpGenericParameterDelegateConstraint) (actual: FSharpType) : bool =
        let ty = actual.ErasedType

        if not (ty.HasTypeDefinition && ty.TypeDefinition.IsDelegate) then
            false
        else
            let definition = ty.TypeDefinition

            let signature =
                if definition.IsFSharp then
                    let signature = definition.FSharpDelegateSignature

                    let parameterTypes =
                        [ for _, parameterType in signature.DelegateArguments -> parameterType ]

                    ValueSome(struct (parameterTypes, signature.DelegateReturnType))
                else
                    definition.TryGetMembersFunctionsAndValues()
                    |> Seq.tryFindV (fun candidate -> String.Equals(candidate.DisplayName, "Invoke", StringComparison.Ordinal))
                    |> ValueOption.map (fun invoke ->
                        let parameterTypes =
                            [
                                for group in invoke.CurriedParameterGroups do
                                    for parameter in group -> parameter.Type
                            ]

                        struct (parameterTypes, invoke.ReturnParameter.Type))

            match signature with
            | ValueNone -> true
            | ValueSome(struct (parameterTypes, returnType)) ->
                let instantiation =
                    Seq.zip definition.GenericParameters ty.GenericArguments |> Seq.toList

                let fitsInstantiated (extended: FSharpType) (parameterType: FSharpType) =
                    fitsType (depth + 1) extended (parameterType.Instantiate instantiation)

                let expected = constrained.DelegateTupledArgumentType

                match parameterTypes with
                | first :: rest when tryGetDefinitionName (first.Instantiate instantiation) = Some "System.Object" ->
                    fitsInstantiated constrained.DelegateReturnType returnType
                    && (expected.IsGenericParameter
                        || match rest with
                           | [] -> expected.IsUnitType
                           | [ single ] -> fitsInstantiated expected single
                           | _ ->
                               expected.IsTupleType
                               && expected.GenericArguments.Count = rest.Length
                               && Seq.forall2 fitsInstantiated expected.GenericArguments rest)
                | _ -> false

    let fsharpExtensionExtendsOneOf (receiverTypes: ReceiverTypes) (extension: FSharpMemberOrFunctionOrValue) =
        match extension.ApparentEnclosingEntity |> Option.bind _.TryFullName with
        | Some extendedName -> receiverTypes.Named.Exists(fun struct (name, _) -> name = extendedName)
        | None -> true

    let csharpExtensionExtendsOneOf (receiverTypes: ReceiverTypes) (extension: FSharpMemberOrFunctionOrValue) =
        match extension.CurriedParameterGroups |> Seq.tryHead |> Option.bind Seq.tryHead with
        | Some thisParameter when thisParameter.Type.IsGenericParameter ->
            fitsParameter 0 thisParameter.Type.GenericParameter receiverTypes.Receiver
        | Some thisParameter -> fitsOneOf 0 thisParameter.Type receiverTypes
        | None -> true

    let extendsOneOf (receiverTypes: ReceiverTypes voption) (extension: FSharpMemberOrFunctionOrValue) =
        match receiverTypes with
        | ValueNone -> true
        | ValueSome types when extension.IsExtensionMember -> fsharpExtensionExtendsOneOf types extension
        | ValueSome types -> csharpExtensionExtendsOneOf types extension

    // The class of a C# extension method is in scope once its namespace and the modules around it are opened,
    // and opening a namespace or a module opens the AutoOpen modules in it as well.
    let getCSharpOpenTargets (symbol: AssemblySymbol) (method: FSharpMemberOrFunctionOrValue) =
        let around = method.DeclaringEntity |> Option.bind _.DeclaringEntity

        // The names end with those of the class and the method.
        let aroundNames = symbol.CleanedIdents[.. symbol.CleanedIdents.Length - 3]

        let rec skipAutoOpen (entity: FSharpEntity option) (names: ShortIdents) =
            match entity with
            | Some enclosing when enclosing.IsFSharpModule && enclosing.HasAttribute<AutoOpenAttribute>() ->
                skipAutoOpen enclosing.DeclaringEntity names[.. names.Length - 2]
            | _ -> struct (entity, names)

        let struct (outer, outerNames) = skipAutoOpen around aroundNames

        [
            for entity, names in List.distinctBy snd [ outer, outerNames; around, aroundNames ] do
                match entity with
                | Some enclosing when
                    enclosing.IsFSharpModule
                    && enclosing.HasAttribute<RequireQualifiedAccessAttribute>()
                    ->
                    ()
                | _ when names.Length = 0 -> ()
                | _ -> names
        ]

    let moduleExtensionMembers =
        ConditionalWeakTable<FSharpEntity, FSharpMemberOrFunctionOrValue[]>()

    // Asked of every module in reach on each failed member access, so cached per module.
    let getExtensionMembers (cancellationToken: CancellationToken) (moduleEntity: FSharpEntity) =
        moduleExtensionMembers.GetValue(
            moduleEntity,
            fun moduleEntity ->
                moduleEntity.TryGetMembersFunctionsAndValues()
                |> Seq.filter (fun mfv ->
                    cancellationToken.ThrowIfCancellationRequested()

                    mfv.IsExtensionMember
                    && not mfv.IsPropertyGetterMethod
                    && not mfv.IsPropertySetterMethod)
                |> Seq.toArray
        )

    let getModuleOpenTargets (moduleSymbol: AssemblySymbol) (moduleEntity: FSharpEntity) =
        if moduleEntity.HasAttribute<RequireQualifiedAccessAttribute>() then
            []
        else
            [
                if moduleEntity.HasAttribute<AutoOpenAttribute>() then
                    let outermostAutoOpen =
                        moduleSymbol.AutoOpenParent |> Option.defaultValue moduleSymbol.CleanedIdents

                    let rec aroundAutoOpen (entity: FSharpEntity option) =
                        match entity with
                        | Some enclosing when enclosing.IsFSharpModule && enclosing.HasAttribute<AutoOpenAttribute>() ->
                            aroundAutoOpen enclosing.DeclaringEntity
                        | _ -> entity

                    // `open` cannot name a module that requires qualified access, even to reach the AutoOpen modules in it.
                    let isOpenable =
                        match aroundAutoOpen moduleEntity.DeclaringEntity with
                        | Some enclosing ->
                            not (
                                enclosing.IsFSharpModule
                                && enclosing.HasAttribute<RequireQualifiedAccessAttribute>()
                            )
                        | None -> true

                    if outermostAutoOpen.Length > 1 && isOpenable then
                        outermostAutoOpen[.. outermostAutoOpen.Length - 2]

                moduleSymbol.CleanedIdents
            ]

    let getExtensionOpenTargets
        (checkResults: FSharpCheckFileResults)
        (receiver: MemberReceiver)
        (name: string)
        (symbols: AssemblySymbol[])
        (cancellationToken: CancellationToken)
        =
        let receiverTypes =
            match receiver with
            | MemberReceiver.Value(ValueSome ty) -> ValueSome(getReceiverTypes ty)
            | MemberReceiver.Value ValueNone -> ValueNone
            | MemberReceiver.Type entity -> ValueSome(getReceiverTypes (entity.AsType()))

        let isNamed (symbol: FSharpSymbol) = symbol.DisplayNameCore = name

        let accessibilityRights = checkResults.ProjectContext.AccessibilityRights

        let appliesToReceiver (extension: FSharpMemberOrFunctionOrValue) =
            extension.IsInstanceMember = receiver.IsValue
            && extension.IsAccessible(accessibilityRights)
            && extendsOneOf receiverTypes extension

        let applies (overload: FSharpMemberOrFunctionOrValue) =
            overload.IsAccessible(accessibilityRights)
            && extendsOneOf receiverTypes overload

        let anyOverloadExtends (method: FSharpMemberOrFunctionOrValue) =
            match method.DeclaringEntity with
            | Some staticClass ->
                staticClass.TryGetMembersFunctionsAndValues()
                |> Seq.exists (fun overload ->
                    cancellationToken.ThrowIfCancellationRequested()

                    isNamed overload && isCSharpStyleExtension overload && applies overload)
            | None -> applies method

        [|
            for symbol in symbols do
                cancellationToken.ThrowIfCancellationRequested()

                match symbol.Symbol with
                | :? FSharpMemberOrFunctionOrValue as method when
                    receiver.IsValue
                    && Array.last symbol.CleanedIdents = name
                    && isCSharpStyleExtension method
                    && anyOverloadExtends method
                    ->
                    for target in getCSharpOpenTargets symbol method do
                        struct (symbol, target)
                | :? FSharpEntity as moduleEntity when
                    moduleEntity.IsFSharpModule
                    && getExtensionMembers cancellationToken moduleEntity
                       |> Array.exists (fun extension -> isNamed extension && appliesToReceiver extension)
                    ->
                    for target in getModuleOpenTargets symbol moduleEntity do
                        struct (symbol, target)
                | _ -> ()
        |]

    let getExtensionOpens
        (checkResults: FSharpCheckFileResults)
        (receiver: MemberReceiver)
        (name: string)
        (symbols: AssemblySymbol[])
        (cancellationToken: CancellationToken)
        (findEntities: EntityFinder)
        =
        [
            for struct (symbol, target) in getExtensionOpenTargets checkResults receiver name symbols cancellationToken do
                for struct (entity, ctx, _) in findEntities (None, None, symbol.Namespace, Array.append target [| name |]) do
                    match entity.Namespace with
                    | Some ns -> $"open {ns}", entity.FullDisplayName, ctx
                    | None -> ()
        ]

    let nameIdentsOf (symbol: AssemblySymbol) isAttribute =
        seq {
            yield symbol.CleanedIdents

            if isAttribute then
                let lastIdent = Array.last symbol.CleanedIdents

                if
                    lastIdent.EndsWith "Attribute"
                    && symbol.Kind LookupType.Precise = EntityKind.Attribute
                then
                    yield
                        symbol.CleanedIdents
                        |> Array.replace (symbol.CleanedIdents.Length - 1) (lastIdent.Substring(0, lastIdent.Length - 9))
        }

    let getCasesInScope
        (context: CodeFixContext)
        (parseResults: FSharpParseFileResults)
        (checkResults: FSharpCheckFileResults)
        (symbols: AssemblySymbol[])
        (unresolvedIdentRange: range)
        (line: TextLine)
        (linePos: LinePosition)
        =
        let casesInScope = HashSet<string>(StringComparer.Ordinal)
        let sourceLine = line.ToString()

        match ParsedInput.TryGetCompletionContext(unresolvedIdentRange.End, parseResults.ParseTree, sourceLine) with
        | Some(CompletionContext.Pattern _) ->
            context.CancellationToken.ThrowIfCancellationRequested()

            let cases =
                [
                    for symbol in symbols do
                        if symbol.Symbol :? FSharpActivePatternCase then
                            yield symbol
                ]

            let partialName =
                { QuickParse.GetPartialLongNameEx(sourceLine, linePos.Character - 1) with
                    QualifyingIdents = []
                    PartialIdent = ""
                    LastDotPos = None
                }

            let visible =
                checkResults.GetDeclarationListSymbols(
                    Some parseResults,
                    unresolvedIdentRange.EndLine,
                    sourceLine,
                    partialName,
                    getAllEntities = (fun () -> cases)
                )

            for group in visible do
                for symbol in group do
                    if symbol.Symbol :? FSharpActivePatternCase then
                        casesInScope.Add symbol.Symbol.FullName |> ignore
        | _ -> ()

        casesInScope

    let withPatternName (patternName: string) (symbol: AssemblySymbol) (entity: InsertionContextEntity) =
        if not (symbol.Symbol :? FSharpActivePatternCase) then
            entity
        elif entity.FullDisplayName <> "" && entity.FullDisplayName <> patternName then
            { entity with Namespace = None }
        else
            { entity with FullDisplayName = "" }

    let getNameCandidates
        (symbols: AssemblySymbol[])
        isAttribute
        (casesInScope: HashSet<string>)
        (patternName: string)
        (findEntities: EntityFinder)
        =
        symbols
        |> Seq.filter isReachedByName
        |> Seq.filter (fun symbol ->
            not (symbol.Symbol :? FSharpActivePatternCase)
            || casesInScope.Contains symbol.FullName)
        |> Seq.collect (fun symbol ->
            nameIdentsOf symbol isAttribute
            |> Seq.collect (fun idents ->
                findEntities (symbol.TopRequireQualifiedAccessParent, symbol.AutoOpenParent, symbol.Namespace, idents)
                |> Seq.map (fun (struct (entity, ctx, namespaceIdentCount)) ->
                    {
                        Entity = withPatternName patternName symbol entity
                        Context = ctx
                        Symbol = symbol
                        NamespaceIdentCount = namespaceIdentCount
                    })))
        |> Seq.toList

    let toMaybeUnresolvedIdents (unresolvedIdentRange: range) (longIdent: LongIdent) =
        longIdent
        |> List.map (fun ident ->
            {
                Ident = ident.idText
                Resolved = not (ident.idRange = unresolvedIdentRange)
            })
        |> List.toArray

    let getSuggestionsAsCodeFixes
        (parseTree: ParsedInput)
        (firstIdentSpan: TextSpan)
        (sourceText: SourceText)
        (candidates: NameCandidate list)
        (extensionOpens: (string * string * InsertionContext) list)
        =
        let nameOpens =
            candidates
            |> Seq.chooseV (fun candidate ->
                match candidate.Entity.Namespace with
                | Some ns ->
                    tryGetOpenDeclaration candidate ns
                    |> ValueOption.map (fun declaration -> declaration, candidate.Entity.FullDisplayName, candidate.Context)
                | None -> ValueNone)

        seq {
            Seq.append nameOpens extensionOpens
            |> Seq.groupBy (fun (declaration, _, _) -> declaration)
            |> Seq.map (fun (declaration, xs) ->
                declaration,
                xs
                |> Seq.map (fun (_, name, ctx) -> name, ctx)
                |> Seq.distinctBy (fun (name, _) -> name)
                |> Seq.sortBy fst
                |> Seq.toArray)
            |> Seq.sortBy (fst >> openOrder)
            |> Seq.map (fun (declaration, names) ->
                let multipleNames = names |> Array.length > 1
                names |> Seq.map (fun (name, ctx) -> declaration, name, ctx, multipleNames))
            |> Seq.concat
            |> Seq.choose (fun (declaration, name, ctx, multipleNames) ->
                tryOpenNamespaceFix firstIdentSpan.Start parseTree ctx name declaration multipleNames sourceText)
            |> Seq.truncate maxOpenSuggestions

            candidates
            |> Seq.map _.Entity
            |> Seq.filter isQualifiable
            |> Seq.map (fun entity -> entity.FullRelativeName, entity.Qualifier)
            |> Seq.distinct
            |> Seq.sortBy (fst >> qualificationOrder)
            |> Seq.truncate maxQualifySuggestions
            |> Seq.map (qualifySymbolFix firstIdentSpan)

        }
        |> Seq.concat

    override _.FixableDiagnosticIds = ImmutableArray.Create("FS0039", "FS0043")

    override this.RegisterCodeFixesAsync context = context.RegisterFsharpFixes this

    interface IFSharpMultiCodeFixProvider with
        member _.GetCodeFixesAsync context =
            cancellableTask {
                let document = context.Document

                let! sourceText = context.GetSourceTextAsync()

                let! parseResults, checkResults = document.GetFSharpParseAndCheckResultsAsync(nameof AddOpenCodeFixProvider)

                let line = sourceText.Lines.GetLineFromPosition(context.Span.End)
                let linePos = sourceText.Lines.GetLinePosition(context.Span.End)

                let! defines, langVersion = document.GetFsharpParsingOptionsAsync(nameof AddOpenCodeFixProvider)

                return
                    Tokenizer.getSymbolAtPosition (
                        document.Id,
                        sourceText,
                        context.Span.End,
                        document.FilePath,
                        defines,
                        SymbolLookupKind.Greedy,
                        false,
                        false,
                        Some langVersion,
                        context.CancellationToken
                    )
                    |> Option.filter (fun lexerSymbol ->
                        let symbolOpt =
                            checkResults.GetSymbolUseAtLocation(
                                Line.fromZ linePos.Line,
                                lexerSymbol.Ident.idRange.EndColumn,
                                line.ToString(),
                                lexerSymbol.FullIsland
                            )

                        match symbolOpt with
                        | None -> true
                        // this is for operators for FS0043
                        | Some symbol when PrettyNaming.IsLogicalOpName symbol.Symbol.DisplayName -> true
                        | _ -> false)
                    |> Option.bind (fun _ ->
                        let unresolvedIdentRange =
                            let startLinePos = sourceText.Lines.GetLinePosition context.Span.Start
                            let startPos = Position.fromZ startLinePos.Line startLinePos.Character
                            let endLinePos = sourceText.Lines.GetLinePosition context.Span.End
                            let endPos = Position.fromZ endLinePos.Line endLinePos.Character
                            Range.mkRange context.Document.FilePath startPos endPos

                        let isAttribute =
                            ParsedInput.GetEntityKind(unresolvedIdentRange.Start, parseResults.ParseTree) = Some EntityKind.Attribute

                        let symbols =
                            assemblyContentProvider.GetAllEntitiesInProjectAndReferencedAssemblies checkResults

                        ParsedInput.GetLongIdentAt parseResults.ParseTree unresolvedIdentRange.End
                        |> Option.map (fun longIdent ->
                            let insertionPoint =
                                if document.Project.IsFSharpCodeFixesAlwaysPlaceOpensAtTopLevelEnabled then
                                    OpenStatementInsertionPoint.TopLevel
                                else
                                    OpenStatementInsertionPoint.Nearest

                            let createEntity (maybeUnresolvedIdents: MaybeUnresolvedIdent[]) : EntityFinder =
                                ParsedInput.TryFindInsertionContextAt
                                    unresolvedIdentRange.Start
                                    parseResults.ParseTree
                                    maybeUnresolvedIdents
                                    insertionPoint

                            let receiver =
                                tryGetMemberReceiver parseResults checkResults sourceText longIdent unresolvedIdentRange

                            let candidates =
                                match receiver with
                                | ValueSome(MemberReceiver.Value _) -> []
                                | _ ->
                                    let casesInScope =
                                        getCasesInScope context parseResults checkResults symbols unresolvedIdentRange line linePos

                                    let patternName =
                                        longIdent
                                        |> List.map (fun ident -> PrettyNaming.NormalizeIdentifierBackticks ident.idText)
                                        |> String.concat "."

                                    createEntity (toMaybeUnresolvedIdents unresolvedIdentRange longIdent)
                                    |> getNameCandidates symbols isAttribute casesInScope patternName

                            let extensionOpens =
                                match receiver, longIdent |> List.tryFind (fun ident -> ident.idRange = unresolvedIdentRange) with
                                | ValueSome receiver, Some unresolvedIdent ->
                                    let name = unresolvedIdent.idText

                                    createEntity [| { Ident = name; Resolved = false } |]
                                    |> getExtensionOpens checkResults receiver name symbols context.CancellationToken
                                | _ -> []

                            getSuggestionsAsCodeFixes
                                parseResults.ParseTree
                                (RoslynHelpers.FSharpRangeToTextSpan(sourceText, longIdent.Head.idRange))
                                sourceText
                                candidates
                                extensionOpens))
                    |> Option.defaultValue Seq.empty
            }
