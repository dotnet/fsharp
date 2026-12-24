// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Collections.Generic
open System.Composition
open System.Threading

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CodeActions
open Microsoft.CodeAnalysis.CodeRefactorings
open Microsoft.CodeAnalysis.Text

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.EditorServices
open FSharp.Compiler.Features
open FSharp.Compiler.Symbols
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text

open CancellableTasks

[<RequireQualifiedAccess>]
module private OptionalParameterConversion =

    [<NoComparison; NoEquality>]
    type Parameter =
        {
            Ident: Ident
            OptionalValRange: range
            StructAttribute: struct (SynAttributeList * SynAttribute) voption
            MemberName: Ident
            MemberRange: range
        }

        member this.IsStruct = this.StructAttribute.IsSome

    let private spanOf (sourceText: SourceText) (m: range) =
        RoslynHelpers.FSharpRangeToTextSpan(sourceText, m)

    let private hasText (text: string) (ident: Ident) =
        String.Equals(ident.idText, text, StringComparison.Ordinal)

    let private isSame (expr: SynExpr) (other: SynExpr) = obj.ReferenceEquals(expr, other)

    let tryGetSymbolUse (checkResults: FSharpCheckFileResults) (sourceText: SourceText) (longIdent: Ident list) =
        longIdent
        |> List.tryLast
        |> Option.bind (fun ident ->
            let line = sourceText.Lines[Line.toZ ident.idRange.EndLine].ToString()

            checkResults.GetSymbolUseAtLocation(ident.idRange.EndLine, ident.idRange.EndColumn, line, longIdent |> List.map _.idText))

    let private isInFSharpCore (entityFullName: string) (symbol: FSharpSymbol) =
        let declaringEntityName =
            match symbol with
            | :? FSharpUnionCase as case -> case.DeclaringEntity.TryFullName
            | :? FSharpMemberOrFunctionOrValue as value -> value.DeclaringEntity |> Option.bind _.TryFullName
            | _ -> None

        match declaringEntityName with
        | Some name ->
            String.Equals(name, entityFullName, StringComparison.Ordinal)
            && String.Equals(symbol.Assembly.SimpleName, "FSharp.Core", StringComparison.Ordinal)
        | None -> false

    let private isFSharpCoreSymbol
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (entityFullName: string)
        (longIdent: Ident list)
        =
        tryGetSymbolUse checkResults sourceText longIdent
        |> Option.exists (fun symbolUse -> isInFSharpCore entityFullName symbolUse.Symbol)

    let private resolvesOnlyToFSharpCore
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (entityFullName: string)
        (names: string list)
        (at: pos)
        =
        match List.rev names with
        | [] -> false
        | name :: qualifier ->
            let partialName =
                {
                    QualifyingIdents = List.rev qualifier
                    PartialIdent = ""
                    EndColumn = at.Column
                    LastDotPos = None
                }

            let options =
                { FSharpCodeCompletionOptions.Default with
                    SuggestObsoleteSymbols = true
                }

            let candidatesInScope =
                checkResults.GetDeclarationListSymbols(
                    None,
                    at.Line,
                    sourceText.Lines[Line.toZ at.Line].ToString(),
                    partialName,
                    options = options
                )
                |> Seq.concat
                |> Seq.filter (fun candidate -> String.Equals(candidate.Symbol.DisplayName, name, StringComparison.Ordinal))
                |> Seq.toArray

            candidatesInScope.Length > 0
            && candidatesInScope
               |> Array.forall (fun candidate -> isInFSharpCore entityFullName candidate.Symbol)

    let private optionType (isStruct: bool) =
        if isStruct then
            "Microsoft.FSharp.Core.FSharpValueOption`1"
        else
            "Microsoft.FSharp.Core.FSharpOption`1"

    let private optionModule (isStruct: bool) =
        if isStruct then
            "Microsoft.FSharp.Core.ValueOption"
        else
            "Microsoft.FSharp.Core.OptionModule"

    let private operators (_isStruct: bool) = "Microsoft.FSharp.Core.Operators"

    let private counterpart (isStruct: bool) (ident: Ident) =
        match isStruct, ident.idText with
        | false, "defaultArg" -> "defaultValueArg"
        | true, "defaultValueArg" -> "defaultArg"
        | false, name -> "Value" + name
        | true, name -> name.Substring "Value".Length

    let private convertsInFSharpCore
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (isStruct: bool)
        (entityOf: bool -> string)
        (longIdent: Ident list)
        =
        match longIdent with
        | [] -> false
        | first :: rest ->
            let counterparts = counterpart isStruct first :: (rest |> List.map _.idText)

            isFSharpCoreSymbol checkResults sourceText (entityOf isStruct) longIdent
            && resolvesOnlyToFSharpCore checkResults sourceText (entityOf (not isStruct)) counterparts first.idRange.Start

    let private isConvertibleCase (checkResults: FSharpCheckFileResults) (sourceText: SourceText) (isStruct: bool) (ident: Ident) =
        let isCase =
            if isStruct then
                hasText "ValueSome" ident || hasText "ValueNone" ident
            else
                hasText "Some" ident || hasText "None" ident

        isCase
        && convertsInFSharpCore checkResults sourceText isStruct optionType [ ident ]

    [<return: Struct>]
    let private (|SingleIdent|_|) (expr: SynExpr) =
        match expr with
        | SynExpr.Ident ident
        | SynExpr.LongIdent(longDotId = SynLongIdent(id = [ ident ])) -> ValueSome ident
        | _ -> ValueNone

    let private arityOfOptionKindIndependentFunction =
        Map
            [
                "contains", 2
                "count", 1
                "defaultValue", 2
                "defaultWith", 2
                "exists", 2
                "forall", 2
                "get", 1
                "isNone", 1
                "isSome", 1
                "iter", 2
                "toArray", 1
                "toList", 1
                "toNullable", 1
                "toObj", 1
            ]

    let private isStructAttribute (attribute: SynAttribute) =
        match List.tryLast attribute.TypeName.LongIdent with
        | Some name -> hasText "Struct" name || hasText "StructAttribute" name
        | None -> false

    let rec private tryOptionalVal (pat: SynPat) =
        match pat with
        | SynPat.OptionalVal(ident, m) -> ValueSome(struct (ident, m))
        | SynPat.Typed(pat = inner)
        | SynPat.Attrib(pat = inner)
        | SynPat.Paren(pat = inner) -> tryOptionalVal inner
        | _ -> ValueNone

    let rec private attributesOf (pat: SynPat) =
        [
            match pat with
            | SynPat.Attrib(pat = inner; attributes = attributes) ->
                yield! attributes
                yield! attributesOf inner
            | SynPat.Typed(pat = inner)
            | SynPat.Paren(pat = inner) -> yield! attributesOf inner
            | _ -> ()
        ]

    let private tryStructAttribute (attributes: SynAttributes) =
        attributes
        |> Seq.tryPickV (fun list ->
            list.Attributes
            |> Seq.tryFindV isStructAttribute
            |> ValueOption.map (fun attribute -> struct (list, attribute)))

    let rec private tryEnclosingMember (path: SyntaxVisitorPath) =
        match path with
        | SyntaxNode.SynBinding(SynBinding(headPat = SynPat.LongIdent(longDotId = SynLongIdent(id = ids))) as binding) :: SyntaxNode.SynMemberDefn(SynMemberDefn.Member _) :: _ ->
            match List.tryLast ids with
            | Some name -> ValueSome(struct (name, binding.RangeOfBindingWithRhs))
            | None -> ValueNone
        | SyntaxNode.SynPat _ :: rest -> tryEnclosingMember rest
        | _ -> ValueNone

    let tryParameter (caret: pos) (parseTree: ParsedInput) =
        (ValueNone, parseTree)
        ||> ParsedInput.fold (fun found path node ->
            match found, node with
            | ValueNone, SyntaxNode.SynPat pat when Range.rangeContainsPos pat.Range caret ->
                match tryOptionalVal pat, tryEnclosingMember path with
                | ValueSome(struct (ident, m)), ValueSome(struct (memberName, memberRange)) ->
                    ValueSome
                        {
                            Ident = ident
                            OptionalValRange = m
                            StructAttribute = tryStructAttribute (attributesOf pat)
                            MemberName = memberName
                            MemberRange = memberRange
                        }
                | _ -> ValueNone
            | _ -> found)

    let rec private functionOf (expr: SynExpr) =
        match expr with
        | SynExpr.App(isInfix = false; funcExpr = funcExpr) -> functionOf funcExpr
        | _ -> expr

    let rec private argumentCount (expr: SynExpr) =
        match expr with
        | SynExpr.App(isInfix = false; funcExpr = funcExpr) -> argumentCount funcExpr + 1
        | _ -> 0

    let private takesOptionNext (name: Ident) (func: SynExpr) =
        match arityOfOptionKindIndependentFunction.TryGetValue name.idText with
        | true, arity -> argumentCount func + 1 = arity
        | _ -> false

    let private tryModuleQualifier (checkResults: FSharpCheckFileResults) (sourceText: SourceText) (isStruct: bool) (func: SynExpr) =
        match functionOf func with
        | SynExpr.LongIdent(longDotId = SynLongIdent(id = [ qualifier; name ])) when
            hasText (if isStruct then "ValueOption" else "Option") qualifier
            && takesOptionNext name func
            && convertsInFSharpCore checkResults sourceText isStruct optionModule [ qualifier; name ]
            ->
            ValueSome [ qualifier ]
        | _ -> ValueNone

    let private tryClauseHeads
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (isStruct: bool)
        (clauses: SynMatchClause list)
        =
        (ValueSome [], clauses)
        ||> List.fold (fun heads (SynMatchClause(pat = pat)) ->
            match heads, pat with
            | ValueSome heads, (SynPat.LongIdent(longDotId = SynLongIdent(id = [ head ])) | SynPat.Named(ident = SynIdent(head, _))) when
                isConvertibleCase checkResults sourceText isStruct head
                ->
                ValueSome(head :: heads)
            | ValueSome heads, SynPat.Wild _ -> ValueSome heads
            | _ -> ValueNone)

    let private tryRenamesOfUse
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (isStruct: bool)
        (node: SynExpr)
        (path: SyntaxVisitorPath)
        =
        match node, path with
        | SynExpr.LongIdent(longDotId = SynLongIdent(id = _ :: property :: _)), _ when
            hasText "IsSome" property
            || hasText "IsNone" property
            || hasText "Value" property
            ->
            ValueSome []
        | _, SyntaxNode.SynExpr(SynExpr.App(isInfix = false; funcExpr = SingleIdent func; argExpr = arg)) :: _ when
            isSame arg node
            && hasText (if isStruct then "defaultValueArg" else "defaultArg") func
            && convertsInFSharpCore checkResults sourceText isStruct operators [ func ]
            ->
            ValueSome [ func ]
        | _, SyntaxNode.SynExpr(SynExpr.App(isInfix = false; funcExpr = func; argExpr = arg)) :: _ when isSame arg node ->
            tryModuleQualifier checkResults sourceText isStruct func
        | _,
          SyntaxNode.SynExpr(SynExpr.App(isInfix = true; funcExpr = SingleIdent pipe; argExpr = arg)) :: SyntaxNode.SynExpr(SynExpr.App(
              isInfix = false; argExpr = func)) :: _ when
            isSame arg node
            && hasText "op_PipeRight" pipe
            && isFSharpCoreSymbol checkResults sourceText (operators isStruct) [ pipe ]
            ->
            tryModuleQualifier checkResults sourceText isStruct func
        | _, SyntaxNode.SynExpr(SynExpr.Match(expr = scrutinee; clauses = clauses)) :: _ when isSame scrutinee node ->
            tryClauseHeads checkResults sourceText isStruct clauses
        | _ -> ValueNone

    let private tryUseNode (parseTree: ParsedInput) (useRange: range) =
        (useRange.Start, parseTree)
        ||> ParsedInput.tryPickLast (fun path node ->
            match node with
            | SyntaxNode.SynExpr(SynExpr.Ident ident as expr)
            | SyntaxNode.SynExpr(SynExpr.LongIdent(longDotId = SynLongIdent(id = ident :: _)) as expr) when
                Position.posEq ident.idRange.Start useRange.Start
                && Position.posEq ident.idRange.End useRange.End
                ->
                Some(expr, path)
            | _ -> None)

    let tryRenamesOfEveryUse
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (parseTree: ParsedInput)
        (isStruct: bool)
        (uses: range seq)
        =
        (ValueSome [], uses)
        ||> Seq.fold (fun renames useRange ->
            match renames, tryUseNode parseTree useRange with
            | ValueSome renames, Some(node, path) ->
                tryRenamesOfUse checkResults sourceText isStruct node path
                |> ValueOption.map (fun more -> [ yield! more; yield! renames ])
            | _ -> ValueNone)

    let private renamed (sourceText: SourceText) (isStruct: bool) (ident: Ident) =
        TextChange(spanOf sourceText ident.idRange, counterpart isStruct ident)

    let private attributeRemoval (sourceText: SourceText) (list: SynAttributeList) (attribute: SynAttribute) =
        match list.Attributes with
        | [ _ ] ->
            let listSpan = spanOf sourceText list.Range
            let line = sourceText.Lines.GetLineFromPosition listSpan.End
            let after = sourceText.ToString(TextSpan.FromBounds(listSpan.End, line.End))
            TextSpan(listSpan.Start, listSpan.Length + after.Length - after.TrimStart().Length)
        | attributes ->
            let index =
                attributes
                |> List.findIndex (fun other -> obj.ReferenceEquals(other, attribute))

            let attributeSpan = spanOf sourceText attribute.Range

            if index + 1 < attributes.Length then
                TextSpan.FromBounds(attributeSpan.Start, (spanOf sourceText (List.item (index + 1) attributes).Range).Start)
            else
                TextSpan.FromBounds((spanOf sourceText (List.item (index - 1) attributes).Range).End, attributeSpan.End)

    let definitionChanges (sourceText: SourceText) (parameter: Parameter) (renames: Ident list) =
        [
            match parameter.StructAttribute with
            | ValueSome(struct (list, attribute)) -> TextChange(attributeRemoval sourceText list attribute, "")
            | ValueNone -> TextChange(TextSpan((spanOf sourceText parameter.OptionalValRange).Start, 0), "[<Struct>] ")

            for ident in renames do
                renamed sourceText parameter.IsStruct ident
        ]

    let private isAtomic (expr: SynExpr) =
        match expr with
        | SynExpr.Ident _
        | SynExpr.LongIdent _
        | SynExpr.Paren _
        | SynExpr.Const _ -> true
        | _ -> false

    let private optionalArgumentValues (name: string) (arguments: SynExpr) =
        let arguments =
            match arguments with
            | SynExpr.Paren(expr = SynExpr.Tuple(exprs = exprs)) -> exprs
            | SynExpr.Paren(expr = single) -> [ single ]
            | _ -> []

        arguments
        |> List.choose (function
            | SynExpr.App(
                isInfix = false
                funcExpr = SynExpr.App(
                    isInfix = true
                    funcExpr = SingleIdent equals
                    argExpr = SynExpr.LongIdent(isOptional = true; longDotId = SynLongIdent(id = [ argumentName ])))
                argExpr = value) when hasText "op_Equality" equals && hasText name argumentName -> Some value
            | _ -> None)

    let private valueChanges (checkResults: FSharpCheckFileResults) (sourceText: SourceText) (isStruct: bool) (value: SynExpr) =
        let valueSpan = spanOf sourceText value.Range
        let conversion = if isStruct then "toOption" else "ofOption"
        let inverse = if isStruct then "ofOption" else "toOption"

        match functionOf value, value with
        | SingleIdent head, _ when isConvertibleCase checkResults sourceText isStruct head -> [ renamed sourceText isStruct head ]
        | _,
          SynExpr.App(
              isInfix = false; funcExpr = SynExpr.LongIdent(longDotId = SynLongIdent(id = [ qualifier; name ])) as func; argExpr = inner) when
            hasText "ValueOption" qualifier
            && hasText inverse name
            && isFSharpCoreSymbol checkResults sourceText (optionModule true) [ qualifier; name ]
            ->
            let innerStart = (spanOf sourceText inner.Range).Start

            let trivia =
                sourceText.ToString(TextSpan.FromBounds((spanOf sourceText func.Range).End, innerStart))

            [
                TextChange(TextSpan.FromBounds(valueSpan.Start, innerStart), trivia.TrimStart())
            ]
        | _ ->
            let wrapper =
                if resolvesOnlyToFSharpCore checkResults sourceText (optionModule true) [ "ValueOption"; conversion ] value.Range.Start then
                    $"ValueOption.{conversion}"
                else
                    $"Microsoft.FSharp.Core.ValueOption.{conversion}"

            if isAtomic value then
                [ TextChange(TextSpan(valueSpan.Start, 0), $"{wrapper} ") ]
            else
                [
                    TextChange(TextSpan(valueSpan.Start, 0), $"{wrapper} (")
                    TextChange(TextSpan(valueSpan.End, 0), ")")
                ]

    let private calleeEndsAt (position: pos) (func: SynExpr) =
        Position.posEq func.Range.End position
        || match func with
           | SynExpr.TypeApp(expr = callee) -> Position.posEq callee.Range.End position
           | _ -> false

    let callSiteChanges
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (parseTree: ParsedInput)
        (isStruct: bool)
        (name: string)
        (useRange: range)
        =
        let arguments =
            (useRange.Start, parseTree)
            ||> ParsedInput.tryPickLast (fun _ node ->
                match node with
                | SyntaxNode.SynExpr(SynExpr.App(isInfix = false; funcExpr = func; argExpr = arguments)) when
                    calleeEndsAt useRange.End func
                    ->
                    Some arguments
                | _ -> None)

        match arguments with
        | Some arguments ->
            optionalArgumentValues name arguments
            |> List.collect (valueChanges checkResults sourceText isStruct)
        | None -> []

    let private isOptionType (isStruct: bool) (ty: FSharpType) =
        ty.HasTypeDefinition
        && match ty.TypeDefinition.TryFullName with
           | Some name -> String.Equals(name, optionType isStruct, StringComparison.Ordinal)
           | None -> false

    let rec private typeParametersIn (ty: FSharpType) : FSharpType seq =
        if ty.IsGenericParameter then
            Seq.singleton ty
        else
            ty.GenericArguments |> Seq.collect typeParametersIn

    // Overloads are told apart as compiled, where a unit of measure is erased: `int<m>` and `int<s>` are one type.
    let rec private isSameCompiledType (ty: FSharpType) (other: FSharpType) =
        let ty = ty.ErasedType
        let other = other.ErasedType

        if ty.IsMeasureType || other.IsMeasureType then
            ty.IsMeasureType && other.IsMeasureType
        elif ty.HasTypeDefinition && other.HasTypeDefinition then
            ty.TypeDefinition = other.TypeDefinition
            && ty.GenericArguments.Count = other.GenericArguments.Count
            && Seq.forall2 isSameCompiledType ty.GenericArguments other.GenericArguments
        else
            ty = other

    /// The generic parameters of another overload, mapped to the ones of this member so that their types compare.
    let private instantiationToOwnTypes (mfv: FSharpMemberOrFunctionOrValue) (other: FSharpMemberOrFunctionOrValue) =
        let typeParameters =
            mfv.CurriedParameterGroups
            |> Seq.concat
            |> Seq.collect (fun own -> typeParametersIn own.Type)
            |> Seq.toArray

        [
            for ownParameter, otherParameter in Seq.zip mfv.GenericParameters other.GenericParameters do
                match typeParameters |> Array.tryFindV (fun ty -> ty.GenericParameter = ownParameter) with
                | ValueSome ty -> otherParameter, ty
                | ValueNone -> ()
        ]

    let private isConverted (parameter: Parameter) (candidate: FSharpParameter) =
        candidate.Name
        |> Option.exists (fun name -> String.Equals(name, parameter.Ident.idText, StringComparison.Ordinal))

    let private hasConvertedSignature (parameter: Parameter) (mfv: FSharpMemberOrFunctionOrValue) (other: FSharpMemberOrFunctionOrValue) =
        let otherParametersToOwnTypes = instantiationToOwnTypes mfv other

        let becomes (own: FSharpParameter) (other: FSharpParameter) =
            let ownType = own.Type.ErasedType

            let otherType = other.Type.Instantiate(otherParametersToOwnTypes).ErasedType

            if isConverted parameter own then
                isOptionType (not parameter.IsStruct) otherType
                && isSameCompiledType ownType.GenericArguments[0] otherType.GenericArguments[0]
            else
                isSameCompiledType ownType otherType

        other.GenericParameters.Count = mfv.GenericParameters.Count
        && other.CurriedParameterGroups.Count = mfv.CurriedParameterGroups.Count
        && (mfv.CurriedParameterGroups, other.CurriedParameterGroups)
           ||> Seq.forall2 (fun own others -> own.Count = others.Count && Seq.forall2 becomes own others)

    // No value passes for two different ones of these, save an `int32`, which F# widens.
    let private exclusiveTypes =
        HashSet<string>(
            [
                "System.Boolean"
                "System.Char"
                "System.String"
                "System.SByte"
                "System.Byte"
                "System.Int16"
                "System.UInt16"
                "System.Int32"
                "System.UInt32"
                "System.Int64"
                "System.UInt64"
                "System.IntPtr"
                "System.UIntPtr"
                "System.Single"
                "System.Double"
            ],
            StringComparer.Ordinal
        )

    let private widenedFromInt32 =
        HashSet<string>([ "System.Int64"; "System.IntPtr"; "System.Double" ], StringComparer.Ordinal)

    let private mayShareArgument (ty: FSharpType) (other: FSharpType) =
        let tryExclusiveName (ty: FSharpType) =
            let ty = ty.ErasedType

            if not ty.HasTypeDefinition then
                ValueNone
            else
                match ty.TypeDefinition.TryFullName with
                | Some name when exclusiveTypes.Contains name -> ValueSome name
                | _ -> ValueNone

        match tryExclusiveName ty, tryExclusiveName other with
        | ValueSome name, ValueSome otherName ->
            String.Equals(name, otherName, StringComparison.Ordinal)
            || name = "System.Int32" && widenedFromInt32.Contains otherName
            || otherName = "System.Int32" && widenedFromInt32.Contains name
        | _ -> true

    // `M(?x = None)` names no type, so no overload that could take the same arguments may take `?x` of the converted kind.
    let private takesConvertedArgument (parameter: Parameter) (mfv: FSharpMemberOrFunctionOrValue) (other: FSharpMemberOrFunctionOrValue) =
        let requiredParametersOf (mfv: FSharpMemberOrFunctionOrValue) =
            mfv.CurriedParameterGroups
            |> Seq.concat
            |> Seq.filter (fun candidate -> not candidate.IsOptionalArg)
            |> Seq.toArray

        let own = requiredParametersOf mfv
        let others = requiredParametersOf other
        let otherParametersToOwnTypes = instantiationToOwnTypes mfv other

        own.Length = others.Length
        && Array.forall2
            (fun (own: FSharpParameter) (other: FSharpParameter) ->
                mayShareArgument own.Type (other.Type.Instantiate otherParametersToOwnTypes))
            own
            others
        && other.CurriedParameterGroups
           |> Seq.concat
           |> Seq.exists (fun candidate ->
               candidate.IsOptionalArg
               && isConverted parameter candidate
               && isOptionType (not parameter.IsStruct) candidate.Type.ErasedType)

    let collidesWithOverload (parameter: Parameter) (mfv: FSharpMemberOrFunctionOrValue) =
        match mfv.DeclaringEntity with
        | Some entity ->
            let overloads =
                entity.MembersFunctionsAndValues
                |> Seq.filter (fun other ->
                    String.Equals(other.LogicalName, mfv.LogicalName, StringComparison.Ordinal)
                    && other.IsInstanceMember = mfv.IsInstanceMember)
                |> Seq.toArray

            match overloads |> Array.tryFindV _.IsEffectivelySameAs(mfv) with
            | ValueSome ownAsListedByEntity ->
                overloads
                |> Array.exists (fun other ->
                    not (obj.ReferenceEquals(other, ownAsListedByEntity))
                    && (hasConvertedSignature parameter ownAsListedByEntity other
                        || takesConvertedArgument parameter ownAsListedByEntity other))
            | ValueNone -> false
        | None -> false

[<ExportCodeRefactoringProvider(FSharpConstants.FSharpLanguageName, Name = "ConvertOptionalParameterStruct"); Shared>]
type internal FSharpConvertOptionalParameterStructRefactoring [<ImportingConstructor>] () =
    inherit CodeRefactoringProvider()

    static let hasSignatureFile (document: Document) =
        let signaturePath = document.FilePath + "i"

        document.Project.Documents
        |> Seq.exists (fun d -> String.Equals(d.FilePath, signaturePath, StringComparison.OrdinalIgnoreCase))

    static let isConvertibleMember (parameter: OptionalParameterConversion.Parameter) (symbol: FSharpSymbol) =
        match symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            not (
                mfv.IsOverrideOrExplicitInterfaceImplementation
                || mfv.IsDispatchSlot
                || mfv.IsConstructor
                || mfv.IsExtensionMember
                || OptionalParameterConversion.collidesWithOverload parameter mfv
            )
        | _ -> false

    static let projectAndDependentsSupportValueOptions (project: Project) =
        cancellableTask {
            let solution = project.Solution

            let projectIds =
                [
                    project.Id
                    yield! solution.GetProjectDependencyGraph().GetProjectsThatTransitivelyDependOnThisProject project.Id
                ]

            let mutable isSupported = true

            for projectId in projectIds do
                let candidate = solution.GetProject projectId

                if isSupported && candidate.IsFSharp then
                    let! _, _, parsingOptions, _ = candidate.GetFSharpCompilationOptionsAsync()

                    isSupported <-
                        LanguageVersion(parsingOptions.LangVersionText).SupportsFeature
                            LanguageFeature.SupportValueOptionsAsOptionalParameters

            return isSupported
        }

    static let changedSolution
        (document: Document)
        (sourceText: SourceText)
        (checkResults: FSharpCheckFileResults)
        (memberUse: FSharpSymbolUse)
        (parameter: OptionalParameterConversion.Parameter)
        (definitionChanges: TextChange list)
        =
        cancellableTask {
            let! cancellationToken = CancellableTask.getCancellationToken ()
            let! memberUses = SymbolHelpers.getSymbolUses memberUse document checkResults RelatedSymbolUseKind.None

            let usesByDocument =
                memberUses
                |> Seq.groupBy (fun (useDocument: Document, _) -> useDocument.Id)
                |> Seq.toArray

            let mutable solution = document.Project.Solution

            for documentId, documentUses in usesByDocument do
                let useDocument = solution.GetDocument documentId
                let! text = useDocument.GetTextAsync cancellationToken

                let! useParseResults, useCheckResults =
                    useDocument.GetFSharpParseAndCheckResultsAsync(nameof FSharpConvertOptionalParameterStructRefactoring)

                let changes =
                    [
                        if documentId = document.Id then
                            yield! definitionChanges

                        for _, useRange in documentUses do
                            yield!
                                OptionalParameterConversion.callSiteChanges
                                    useCheckResults
                                    text
                                    useParseResults.ParseTree
                                    parameter.IsStruct
                                    parameter.Ident.idText
                                    useRange
                    ]
                    |> List.distinctBy _.Span
                    |> List.sortBy _.Span.Start

                solution <- solution.WithDocumentText(documentId, text.WithChanges changes)

            if not (usesByDocument |> Array.exists (fun (documentId, _) -> documentId = document.Id)) then
                solution <- solution.WithDocumentText(document.Id, sourceText.WithChanges definitionChanges)

            return solution
        }

    static let tryCreateAction
        (document: Document)
        (sourceText: SourceText)
        (parseTree: ParsedInput)
        (checkResults: FSharpCheckFileResults)
        (parameter: OptionalParameterConversion.Parameter)
        (cancellationToken: CancellationToken)
        =
        let isUseInMemberBody (symbolUse: FSharpSymbolUse) =
            not symbolUse.IsFromDefinition
            && Position.posGeq symbolUse.Range.Start parameter.MemberRange.Start
            && Position.posGeq parameter.MemberRange.End symbolUse.Range.End

        match
            OptionalParameterConversion.tryGetSymbolUse checkResults sourceText [ parameter.MemberName ],
            OptionalParameterConversion.tryGetSymbolUse checkResults sourceText [ parameter.Ident ]
        with
        | Some memberUse, Some parameterUse when
            isConvertibleMember parameter memberUse.Symbol
            // Calls from another language would keep passing the old kind of argument.
            && not (SymbolHelpers.hasDependentsInOtherLanguages memberUse document)
            ->
            let usesInBody =
                checkResults.GetUsesOfSymbolInFile(parameterUse.Symbol, cancellationToken = cancellationToken)
                |> Seq.filter isUseInMemberBody
                |> Seq.map _.Range

            OptionalParameterConversion.tryRenamesOfEveryUse checkResults sourceText parseTree parameter.IsStruct usesInBody
            |> ValueOption.map (fun renames ->
                let title =
                    if parameter.IsStruct then
                        SR.UseOptionForOptionalParameter()
                    else
                        SR.UseValueOptionForOptionalParameter()

                let definitionChanges =
                    OptionalParameterConversion.definitionChanges sourceText parameter renames

                // A state machine is reused by every call of one cancellable task, so preview and apply each get their own.
                CodeAction.Create(
                    title,
                    (fun ct -> changedSolution document sourceText checkResults memberUse parameter definitionChanges ct),
                    title
                ))
        | _ -> ValueNone

    override _.ComputeRefactoringsAsync context =
        cancellableTask {
            let document = context.Document

            if not (document.IsFSharpSignatureFile || hasSignatureFile document) then
                let! cancellationToken = CancellableTask.getCancellationToken ()
                let! sourceText = document.GetTextAsync cancellationToken
                let! parseResults = document.GetFSharpParseResultsAsync(nameof FSharpConvertOptionalParameterStructRefactoring)

                let caret =
                    let linePosition = sourceText.Lines.GetLinePosition context.Span.Start
                    Position.mkPos (Line.fromZ linePosition.Line) linePosition.Character

                match OptionalParameterConversion.tryParameter caret parseResults.ParseTree with
                | ValueNone -> ()
                | ValueSome parameter ->
                    let! isSupported =
                        if parameter.IsStruct then
                            CancellableTask.singleton true
                        else
                            projectAndDependentsSupportValueOptions document.Project

                    if isSupported then
                        let! _, checkResults =
                            document.GetFSharpParseAndCheckResultsAsync(nameof FSharpConvertOptionalParameterStructRefactoring)

                        match tryCreateAction document sourceText parseResults.ParseTree checkResults parameter cancellationToken with
                        | ValueSome action ->
                            let! isConstrained =
                                SymbolHelpers.isNamedByMemberConstraint parameter.MemberName.idText checkResults document.Project.Solution

                            if not isConstrained then
                                context.RegisterRefactoring action
                        | ValueNone -> ()
        }
        |> CancellableTask.startAsTask context.CancellationToken
