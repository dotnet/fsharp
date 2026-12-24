// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Composition

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CodeActions
open Microsoft.CodeAnalysis.CodeRefactorings
open Microsoft.CodeAnalysis.Formatting
open Microsoft.CodeAnalysis.Text

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Features
open FSharp.Compiler.Symbols
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text

open CancellableTasks

[<RequireQualifiedAccess>]
module private OptionalParameterDefaultValueConversion =

    [<RequireQualifiedAccess; NoComparison; NoEquality>]
    type Form =
        | FSharpOptional of optionalValRange: range
        | DotNetOptional of lists: SynAttributeList list * defaultValue: SynExpr voption

    [<NoComparison; NoEquality>]
    type Parameter =
        {
            Ident: Ident
            TypeName: SynType
            Form: Form
            MemberName: Ident
            MemberBinding: SynBinding
        }

    [<RequireQualifiedAccess; NoComparison; NoEquality>]
    type private Search =
        | Searching
        | Found of Parameter voption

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

    let private operators = "Microsoft.FSharp.Core.Operators"

    let private fsharpCoreNameAt
        (checkResults: FSharpCheckFileResults)
        (compiledContainer: string)
        (container: string)
        (name: string)
        (position: pos)
        =
        let isNamed (symbolName: string) =
            String.Equals(symbolName, name, StringComparison.Ordinal)

        let isInScope (symbol: FSharpSymbol) =
            checkResults.IsRelativeNameResolvableFromSymbol(position, [], symbol)

        let entity =
            checkResults.ProjectContext.GetReferencedAssemblies()
            |> List.tryPick (fun assembly ->
                if String.Equals(assembly.SimpleName, "FSharp.Core", StringComparison.Ordinal) then
                    assembly.Contents.FindEntityByPath [ "Microsoft"; "FSharp"; "Core"; compiledContainer ]
                else
                    None)

        let resolves =
            match entity with
            | Some entity when entity.IsFSharpUnion ->
                entity.UnionCases
                |> Seq.exists (fun case -> isNamed case.Name && isInScope case)
            | Some entity ->
                entity.MembersFunctionsAndValues
                |> Seq.exists (fun value -> isNamed value.DisplayName && isInScope value)
            | None -> false

        if resolves then
            name
        else
            $"Microsoft.FSharp.Core.{container}.{name}"

    [<return: Struct>]
    let private (|SingleIdent|_|) (expr: SynExpr) =
        match expr with
        | SynExpr.Ident ident
        | SynExpr.LongIdent(longDotId = SynLongIdent(id = [ ident ])) -> ValueSome ident
        | _ -> ValueNone

    [<return: Struct>]
    let private (|IdentsAndLast|_|) (expr: SynExpr) =
        match expr with
        | SynExpr.Ident ident -> ValueSome(struct ([ ident ], ident))
        | SynExpr.LongIdent(longDotId = SynLongIdent(id = ids)) ->
            match List.tryLast ids with
            | Some last -> ValueSome(struct (ids, last))
            | None -> ValueNone
        | _ -> ValueNone

    let private isAttribute (names: string list) (attribute: SynAttribute) =
        attribute.Target.IsNone
        && match List.tryLast attribute.TypeName.LongIdent with
           | Some name -> names |> List.exists (fun candidate -> hasText candidate name)
           | None -> false

    let private isOptional = isAttribute [ "Optional"; "OptionalAttribute" ]

    let private isDefaultParameterValue =
        isAttribute [ "DefaultParameterValue"; "DefaultParameterValueAttribute" ]

    let private isStruct = isAttribute [ "Struct"; "StructAttribute" ]

    let rec private tryAnnotatedParameter (attributes: SynAttributes) (pat: SynPat) =
        match pat with
        | SynPat.Paren(pat = inner) -> tryAnnotatedParameter attributes inner
        | SynPat.Attrib(pat = inner; attributes = more) -> tryAnnotatedParameter [ yield! attributes; yield! more ] inner
        | SynPat.Typed(pat = SynPat.OptionalVal(ident, m); targetType = typeName) ->
            ValueSome(struct (ident, typeName, attributes, ValueSome m))
        | SynPat.Typed(pat = SynPat.Named(ident = SynIdent(ident, _); isThisVal = false); targetType = typeName) ->
            ValueSome(struct (ident, typeName, attributes, ValueNone))
        | _ -> ValueNone

    let private tryDotNetOptional (attributes: SynAttributes) =
        let listed = attributes |> List.collect _.Attributes

        let hasOnlyOptionalAttributes =
            List.exists isOptional listed
            && listed
               |> List.forall (fun attribute -> isOptional attribute || isDefaultParameterValue attribute)

        match List.tryFind isDefaultParameterValue listed with
        | _ when not hasOnlyOptionalAttributes -> ValueNone
        | None -> ValueSome(Form.DotNetOptional(attributes, ValueNone))
        | Some attribute ->
            match attribute.ArgExpr with
            | SynExpr.Paren(expr = SynExpr.Const _ as constant) -> ValueSome(Form.DotNetOptional(attributes, ValueSome constant))
            | _ -> ValueNone

    let private tryForm (attributes: SynAttributes) (optionalValRange: range voption) =
        match optionalValRange with
        | ValueSome _ when attributes |> List.exists (fun list -> List.exists isStruct list.Attributes) -> ValueNone
        | ValueSome m -> ValueSome(Form.FSharpOptional m)
        | ValueNone -> tryDotNetOptional attributes

    let rec private tryEnclosingMember (path: SyntaxVisitorPath) =
        match path with
        | SyntaxNode.SynBinding(SynBinding(headPat = SynPat.LongIdent(longDotId = SynLongIdent(id = ids))) as binding) :: SyntaxNode.SynMemberDefn(SynMemberDefn.Member _) :: _ ->
            match List.tryLast ids with
            | Some name -> ValueSome(struct (name, binding))
            | None -> ValueNone
        | SyntaxNode.SynPat _ :: rest -> tryEnclosingMember rest
        | _ -> ValueNone

    let private searchResultAt (path: SyntaxVisitorPath) (pat: SynPat) =
        match tryAnnotatedParameter [] pat, tryEnclosingMember path with
        | ValueSome(struct (ident, typeName, attributes, optionalValRange)), ValueSome(struct (memberName, binding)) ->
            tryForm attributes optionalValRange
            |> ValueOption.map (fun form ->
                {
                    Ident = ident
                    TypeName = typeName
                    Form = form
                    MemberName = memberName
                    MemberBinding = binding
                })
            |> Search.Found
        | _ -> Search.Searching

    let tryParameter (caret: pos) (parseTree: ParsedInput) =
        let search =
            (Search.Searching, parseTree)
            ||> ParsedInput.fold (fun search path node ->
                match search, node with
                | Search.Searching, SyntaxNode.SynPat pat when Range.rangeContainsPos pat.Range caret -> searchResultAt path pat
                | _ -> search)

        match search with
        | Search.Found parameter -> parameter
        | Search.Searching -> ValueNone

    let isConstantOfType (typeFullName: string option) (constant: SynConst) =
        match typeFullName, constant with
        | Some "System.Int32", SynConst.Int32 _
        | Some "System.Int64", SynConst.Int64 _
        | Some "System.Int16", SynConst.Int16 _
        | Some "System.SByte", SynConst.SByte _
        | Some "System.Byte", SynConst.Byte _
        | Some "System.UInt16", SynConst.UInt16 _
        | Some "System.UInt32", SynConst.UInt32 _
        | Some "System.UInt64", SynConst.UInt64 _
        | Some "System.Double", SynConst.Double _
        | Some "System.Single", SynConst.Single _
        | Some "System.Boolean", SynConst.Bool _
        | Some "System.Char", SynConst.Char _
        | Some "System.String", SynConst.String _ -> true
        | _ -> false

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

    let private tryDefaultArgUse
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (parseTree: ParsedInput)
        (useRange: range)
        =
        match tryUseNode parseTree useRange with
        | Some(node,
               SyntaxNode.SynExpr(SynExpr.App(isInfix = false; funcExpr = IdentsAndLast(func, name); argExpr = arg) as inner) :: SyntaxNode.SynExpr(SynExpr.App(
                   isInfix = false; funcExpr = funcExpr; argExpr = (SynExpr.Const _ as defaultValue)) as application) :: rest) when
            isSame arg node
            && hasText "defaultArg" name
            && isSame funcExpr inner
            && isFSharpCoreSymbol checkResults sourceText operators func
            ->
            ValueSome(struct (application, defaultValue, rest))
        | _ -> ValueNone

    /// Whether a conditional directive splits the member: a conversion rewrites the active branch only.
    let hasConditionalDirective (sourceText: SourceText) (binding: SynBinding) =
        let (SynBinding(trivia = trivia)) = binding
        let firstLine = Line.toZ trivia.LeadingKeyword.Range.StartLine
        let rangeEndLine = Line.toZ binding.RangeOfBindingWithRhs.EndLine
        let lineAt (number: int) = sourceText.Lines[number].ToString()
        let indentOf (line: string) = line.Length - line.TrimStart().Length
        let memberIndent = indentOf (lineAt firstLine)

        let startsWith (prefix: string) (line: string) =
            line.TrimStart().StartsWith(prefix, StringComparison.Ordinal)

        let isDirective (line: string) =
            startsWith "#if" line || startsWith "#el" line || startsWith "#endif" line

        let isCode (line: string) =
            not (String.IsNullOrWhiteSpace line || startsWith "//" line || isDirective line)

        // An inactive branch is not in the parse tree: past its range the member lasts while the code stays indented.
        let endLine =
            seq { rangeEndLine + 1 .. sourceText.Lines.Count - 1 }
            |> Seq.takeWhile (fun number -> not (isCode (lineAt number)) || indentOf (lineAt number) > memberIndent)
            |> Seq.filter (lineAt >> isCode)
            |> Seq.fold (fun _ number -> number) rangeEndLine

        seq { firstLine..endLine } |> Seq.exists (lineAt >> isDirective)

    let private tryShadowingLineSpan (sourceText: SourceText) (name: string) (application: SynExpr) (path: SyntaxVisitorPath) =
        match path with
        | SyntaxNode.SynBinding(SynBinding(
            isMutable = false; headPat = SynPat.Named(ident = SynIdent(ident, _)); expr = rhs; trivia = trivia)) :: SyntaxNode.SynExpr(SynExpr.LetOrUse letOrUse) :: _ when
            isSame rhs application
            && hasText name ident
            && not letOrUse.IsRecursive
            && not letOrUse.IsBang
            && letOrUse.Bindings.Length = 1
            ->
            let keyword = trivia.LeadingKeyword.Range
            let line = sourceText.Lines[Line.toZ keyword.StartLine]
            let lineText = line.ToString()

            if
                application.Range.EndLine = keyword.StartLine
                && String.IsNullOrWhiteSpace(lineText.Substring(0, keyword.StartColumn))
                && String.IsNullOrWhiteSpace(lineText.Substring application.Range.EndColumn)
            then
                ValueSome(TextSpan.FromBounds(line.Start, line.EndIncludingLineBreak))
            else
                ValueNone
        | _ -> ValueNone

    let rec private hasOptionalValBefore (position: pos) (pat: SynPat) =
        match pat with
        | SynPat.OptionalVal(range = m) -> Position.posLt m.Start position
        | SynPat.Paren(pat = inner)
        | SynPat.Typed(pat = inner)
        | SynPat.Attrib(pat = inner) -> hasOptionalValBefore position inner
        | SynPat.Tuple(elementPats = pats)
        | SynPat.LongIdent(argPats = SynArgPats.Pats pats) -> pats |> List.exists (hasOptionalValBefore position)
        | _ -> false

    let private interopServices = [ "System"; "Runtime"; "InteropServices" ]

    let nullableTypeName = "System.Nullable`1"

    let rec private tryContainerRange (path: SyntaxVisitorPath) =
        match path with
        | SyntaxNode.SynModuleOrNamespace moduleOrNamespace :: _ -> ValueSome moduleOrNamespace.Range
        | SyntaxNode.SynModule(SynModuleDecl.NestedModule(range = m)) :: _ -> ValueSome m
        | _ :: rest -> tryContainerRange rest
        | [] -> ValueNone

    let private hasInteropServicesOpenAt (position: pos) (parseTree: ParsedInput) =
        (false, parseTree)
        ||> ParsedInput.fold (fun found path node ->
            found
            || match node with
               | SyntaxNode.SynModule(SynModuleDecl.Open(
                   target = SynOpenDeclTarget.ModuleOrNamespace(longId = SynLongIdent(id = ids)); range = m)) when
                   Position.posLt m.End position
                   && ids.Length = interopServices.Length
                   && List.forall2 hasText interopServices ids
                   ->
                   match tryContainerRange path with
                   | ValueSome container -> Range.rangeContainsPos container position
                   | ValueNone -> false
               | _ -> false)

    let private interopAttributesResolveAt (checkResults: FSharpCheckFileResults) (position: pos) =
        let resolves (name: string) =
            checkResults.ProjectContext.GetReferencedAssemblies()
            |> List.tryPick (fun assembly -> assembly.Contents.FindEntityByPath [ yield! interopServices; yield name ])
            |> Option.exists (fun attribute -> checkResults.IsRelativeNameResolvableFromSymbol(position, [], attribute))

        resolves "OptionalAttribute" && resolves "DefaultParameterValueAttribute"

    let tryToDotNetChanges
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (parseTree: ParsedInput)
        (parameter: Parameter)
        (parameterTypeName: string option)
        (optionalValRange: range)
        (uses: range list)
        =
        let (SynBinding(headPat = headPat)) = parameter.MemberBinding

        let found =
            (ValueSome [], uses)
            ||> List.fold (fun found useRange ->
                match found, tryDefaultArgUse checkResults sourceText parseTree useRange with
                | ValueSome found, ValueSome defaultArgUse -> ValueSome(defaultArgUse :: found)
                | _ -> ValueNone)

        let textOf (expr: SynExpr) =
            sourceText.ToString(spanOf sourceText expr.Range)

        let attributes =
            match found with
            | ValueSome [] -> ValueSome [ "Optional" ]
            | ValueSome(struct (_, (SynExpr.Const(constant, _) as defaultValue), _) :: others) when
                isConstantOfType parameterTypeName constant
                && others
                   |> List.forall (fun struct (_, other, _) -> String.Equals(textOf other, textOf defaultValue, StringComparison.Ordinal))
                ->
                ValueSome [ "Optional"; $"DefaultParameterValue({textOf defaultValue})" ]
            | _ -> ValueNone

        // A caller passes `?x = Some 1` as `int option` to a .NET optional `Nullable<int>`, not as `Nullable<int> option`.
        match found, attributes with
        | ValueSome found, ValueSome attributes when
            parameterTypeName <> Some nullableTypeName
            && not (hasOptionalValBefore optionalValRange.Start headPat)
            ->
            let qualifier =
                if
                    hasInteropServicesOpenAt parameter.MemberName.idRange.Start parseTree
                    && interopAttributesResolveAt checkResults parameter.MemberName.idRange.Start
                then
                    ""
                else
                    String.Join(".", interopServices) + "."

            let attributeText =
                attributes
                |> Seq.map (fun attribute -> qualifier + attribute)
                |> String.concat "; "

            let name = sourceText.ToString(spanOf sourceText parameter.Ident.idRange)

            [
                TextChange(TextSpan((spanOf sourceText optionalValRange).Start, 1), $"[<{attributeText}>] ")

                for struct (application, _, path) in found do
                    match tryShadowingLineSpan sourceText parameter.Ident.idText application path with
                    | ValueSome line -> TextChange(line, "")
                    | ValueNone -> TextChange(spanOf sourceText application.Range, name)
            ]
            |> List.sortBy _.Span.Start
            |> ValueSome
        | _ -> ValueNone

    let private lineBreakOf (sourceText: SourceText) (line: TextLine) =
        match line.EndIncludingLineBreak - line.End with
        | 0 -> Environment.NewLine
        | length -> sourceText.ToString(TextSpan(line.End, length))

    let private listRemoval (sourceText: SourceText) (list: SynAttributeList) =
        let listSpan = spanOf sourceText list.Range
        let line = sourceText.Lines.GetLineFromPosition listSpan.End
        let after = sourceText.ToString(TextSpan.FromBounds(listSpan.End, line.End))
        TextSpan(listSpan.Start, listSpan.Length + after.Length - after.TrimStart().Length)

    let rec private startOfWhiteSpaceBefore (sourceText: SourceText) (position: int) =
        if position > 0 && Char.IsWhiteSpace sourceText[position - 1] then
            startOfWhiteSpaceBefore sourceText (position - 1)
        else
            position

    let rec private isOptionalVal (pat: SynPat) =
        match pat with
        | SynPat.OptionalVal _ -> true
        | SynPat.Paren(pat = inner)
        | SynPat.Typed(pat = inner)
        | SynPat.Attrib(pat = inner) -> isOptionalVal inner
        | _ -> false

    let rec private hasRequiredAfter (position: pos) (pat: SynPat) =
        match pat with
        | SynPat.Paren(pat = inner) -> hasRequiredAfter position inner
        | SynPat.Tuple(elementPats = pats) ->
            pats
            |> List.exists (fun pat -> Position.posGt pat.Range.Start position && not (isOptionalVal pat))
        | SynPat.LongIdent(argPats = SynArgPats.Pats pats) -> pats |> List.exists (hasRequiredAfter position)
        | _ -> false

    let tryToFSharpChanges
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (indentSize: int)
        (parameter: Parameter)
        (lists: SynAttributeList list)
        (defaultValue: SynExpr voption)
        (asStruct: bool)
        =
        let name = sourceText.ToString(spanOf sourceText parameter.Ident.idRange)

        let defaultText =
            match defaultValue with
            | ValueSome value -> sourceText.ToString(spanOf sourceText value.Range)
            // In full: a user's `Unchecked` module shadows the short name.
            | ValueNone -> "Microsoft.FSharp.Core.Operators.Unchecked.defaultof<_>"

        let struct (prefix, defaultFunction) =
            if asStruct then
                struct ("[<Struct>] ?", "defaultValueArg")
            else
                struct ("?", "defaultArg")

        let (SynBinding(headPat = headPat; expr = body; returnInfo = returnInfo; trivia = trivia)) =
            parameter.MemberBinding

        let body =
            match returnInfo, body with
            | Some _, SynExpr.Typed(expr = inner) -> inner
            | _ -> body

        let defaultFunction =
            fsharpCoreNameAt checkResults "Operators" "Operators" defaultFunction body.Range.Start

        let declaration = $"let {name} = {defaultFunction} {name} {defaultText}"
        let memberLine = sourceText.Lines[Line.toZ trivia.LeadingKeyword.Range.StartLine]
        let lineBreak = lineBreakOf sourceText memberLine

        let bodyChange =
            match trivia.EqualsRange with
            | Some equals when body.Range.StartLine > equals.EndLine ->
                let line = sourceText.Lines[Line.toZ body.Range.StartLine]
                let bodyStart = (spanOf sourceText body.Range).Start
                let indent = String(' ', body.Range.StartColumn)

                if sourceText.ToString(TextSpan.FromBounds(line.Start, bodyStart)).AsSpan().TrimStart(' ').IsEmpty then
                    ValueSome(TextChange(TextSpan(line.Start, 0), $"{indent}{declaration}{lineBreak}"))
                else
                    ValueSome(TextChange(TextSpan(bodyStart, 0), $"{declaration}{lineBreak}{indent}"))
            | Some _ when body.Range.StartLine = body.Range.EndLine ->
                // The offside line starts at the keyword, which attributes can push right of the start of its line.
                let indent = String(' ', trivia.LeadingKeyword.Range.StartColumn + indentSize)
                let bodyStart = (spanOf sourceText body.Range).Start

                let whiteSpaceBeforeBody =
                    TextSpan.FromBounds(startOfWhiteSpaceBefore sourceText bodyStart, bodyStart)

                ValueSome(TextChange(whiteSpaceBeforeBody, $"{lineBreak}{indent}{declaration}{lineBreak}{indent}"))
            | _ -> ValueNone

        match bodyChange with
        | ValueSome bodyChange when not (hasRequiredAfter parameter.Ident.idRange.End headPat) ->
            [
                for list in lists do
                    TextChange(listRemoval sourceText list, "")

                TextChange(TextSpan((spanOf sourceText parameter.Ident.idRange).Start, 0), prefix)
                bodyChange
            ]
            |> List.sortBy _.Span.Start
            |> ValueSome
        | _ -> ValueNone

    let rec private functionOf (expr: SynExpr) =
        match expr with
        | SynExpr.App(isInfix = false; funcExpr = funcExpr) -> functionOf funcExpr
        | _ -> expr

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

    let private valueOptionChanges (checkResults: FSharpCheckFileResults) (sourceText: SourceText) (value: SynExpr) =
        let valueSpan = spanOf sourceText value.Range

        match functionOf value with
        | SingleIdent head when
            (hasText "Some" head || hasText "None" head)
            && isFSharpCoreSymbol checkResults sourceText "Microsoft.FSharp.Core.FSharpOption`1" [ head ]
            ->
            let case = if hasText "Some" head then "ValueSome" else "ValueNone"

            [
                TextChange(
                    spanOf sourceText head.idRange,
                    fsharpCoreNameAt checkResults "FSharpValueOption`1" "ValueOption" case head.idRange.Start
                )
            ]
        | _ when isAtomic value -> [ TextChange(TextSpan(valueSpan.Start, 0), "ValueOption.ofOption ") ]
        | _ ->
            [
                TextChange(TextSpan(valueSpan.Start, 0), "ValueOption.ofOption (")
                TextChange(TextSpan(valueSpan.End, 0), ")")
            ]

    let callSiteChanges
        (checkResults: FSharpCheckFileResults)
        (sourceText: SourceText)
        (parseTree: ParsedInput)
        (name: string)
        (useRange: range)
        =
        let endsAtUse (func: SynExpr) =
            Position.posEq func.Range.End useRange.End
            || match func with
               | SynExpr.TypeApp(expr = inner) -> Position.posEq inner.Range.End useRange.End
               | _ -> false

        let arguments =
            (useRange.Start, parseTree)
            ||> ParsedInput.tryPickLast (fun _ node ->
                match node with
                | SyntaxNode.SynExpr(SynExpr.App(isInfix = false; funcExpr = func; argExpr = arguments)) when endsAtUse func ->
                    Some arguments
                | _ -> None)

        match arguments with
        | Some arguments ->
            optionalArgumentValues name arguments
            |> List.collect (valueOptionChanges checkResults sourceText)
        | None -> []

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

    /// Whether `?x`, of the type `own`, turns into a parameter of the type `other`.
    let isUnwrapped (own: FSharpType) (other: FSharpType) =
        isSameCompiledType own.ErasedType.GenericArguments[0] other

    /// Whether `x`, of the type `own`, turns into a parameter of the type `other` as an optional one.
    let isWrappedIn (optionTypeName: string) (own: FSharpType) (other: FSharpType) =
        let other = other.ErasedType

        other.HasTypeDefinition
        && (match other.TypeDefinition.TryFullName with
            | Some name -> String.Equals(name, optionTypeName, StringComparison.Ordinal)
            | None -> false)
        && isSameCompiledType own other.GenericArguments[0]

    /// Whether an overload already has the signature that the conversion gives the member, which is FS0438.
    let duplicatesOverload (parameterName: string) (becomes: FSharpType -> FSharpType -> bool) (mfv: FSharpMemberOrFunctionOrValue) =
        let hasConvertedSignature (own: FSharpMemberOrFunctionOrValue) (other: FSharpMemberOrFunctionOrValue) =
            let typeParameters =
                own.CurriedParameterGroups
                |> Seq.concat
                |> Seq.collect (fun parameter -> typeParametersIn parameter.Type)
                |> Seq.toArray

            // The generic parameters of the other overload, mapped to the ones of this member so that their types compare.
            let instantiation =
                [
                    for ownParameter, otherParameter in Seq.zip own.GenericParameters other.GenericParameters do
                        match typeParameters |> Array.tryFindV (fun ty -> ty.GenericParameter = ownParameter) with
                        | ValueSome ty -> otherParameter, ty
                        | ValueNone -> ()
                ]

            let matches (ownParameter: FSharpParameter) (otherParameter: FSharpParameter) =
                let otherType = otherParameter.Type.Instantiate instantiation

                match ownParameter.Name with
                | Some name when String.Equals(name, parameterName, StringComparison.Ordinal) -> becomes ownParameter.Type otherType
                | _ -> isSameCompiledType ownParameter.Type otherType

            other.GenericParameters.Count = own.GenericParameters.Count
            && other.CurriedParameterGroups.Count = own.CurriedParameterGroups.Count
            && (own.CurriedParameterGroups, other.CurriedParameterGroups)
               ||> Seq.forall2 (fun owns others -> owns.Count = others.Count && Seq.forall2 matches owns others)

        match mfv.DeclaringEntity with
        | Some entity ->
            let overloads =
                entity.MembersFunctionsAndValues
                |> Seq.filter (fun other -> String.Equals(other.LogicalName, mfv.LogicalName, StringComparison.Ordinal))
                |> Seq.toArray

            overloads
            |> Array.tryFindV _.IsEffectivelySameAs(mfv)
            |> ValueOption.exists (fun own ->
                overloads
                |> Array.exists (fun other -> not (obj.ReferenceEquals(other, own)) && hasConvertedSignature own other))
        | None -> false

[<ExportCodeRefactoringProvider(FSharpConstants.FSharpLanguageName, Name = "ConvertOptionalParameterDefaultValue"); Shared>]
type internal FSharpConvertOptionalParameterDefaultValueRefactoring [<ImportingConstructor>] () =
    inherit CodeRefactoringProvider()

    static let hasSignatureFile (document: Document) =
        let signaturePath = document.FilePath + "i"

        document.Project.Documents
        |> Seq.exists (fun d -> String.Equals(d.FilePath, signaturePath, StringComparison.OrdinalIgnoreCase))

    static let isConvertibleMember (symbol: FSharpSymbol) =
        match symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            not (
                mfv.IsOverrideOrExplicitInterfaceImplementation
                || mfv.IsDispatchSlot
                || mfv.IsConstructor
                || mfv.IsExtensionMember
            )
        | _ -> false

    static let hasFullName (fullName: string) (entity: FSharpEntity) =
        match entity.TryFullName with
        | Some name -> String.Equals(name, fullName, StringComparison.Ordinal)
        | None -> false

    static let isAttribute (fullName: string) (attribute: FSharpAttribute) =
        hasFullName fullName attribute.AttributeType

    static let isInteropOptional =
        isAttribute "System.Runtime.InteropServices.OptionalAttribute"

    static let isInteropDefaultParameterValue =
        isAttribute "System.Runtime.InteropServices.DefaultParameterValueAttribute"

    static let isByRefLike (definition: FSharpEntity) =
        definition.IsByRef
        || definition.Attributes
           |> Seq.exists (isAttribute "System.Runtime.CompilerServices.IsByRefLikeAttribute")

    static let tryTypeDefinition (fsharpType: FSharpType) =
        let stripped = fsharpType.StripAbbreviations()

        if stripped.HasTypeDefinition then
            ValueSome stripped.TypeDefinition
        else
            ValueNone

    static let tryOptionalValueTypeName (symbol: FSharpSymbol) =
        match symbol with
        | :? FSharpMemberOrFunctionOrValue as parameter ->
            let arguments = parameter.FullType.StripAbbreviations().GenericArguments

            match arguments |> Seq.tryHeadV |> ValueOption.bind tryTypeDefinition with
            | ValueSome definition -> definition.TryFullName
            | ValueNone -> None
        | _ -> None

    static let tryParameterSymbol (memberSymbol: FSharpSymbol) (name: string) =
        match memberSymbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            mfv.CurriedParameterGroups
            |> Seq.concat
            |> Seq.tryFindV (fun candidate ->
                match candidate.Name with
                | Some candidateName -> String.Equals(candidateName, name, StringComparison.Ordinal)
                | None -> false)
        | _ -> ValueNone

    static let canBeFSharpOptional (defaultValue: SynExpr voption) (parameter: FSharpParameter) =
        let attributes = parameter.Attributes

        let passesMissingValueWhenOmitted (definition: FSharpEntity) = hasFullName "System.Object" definition

        attributes |> Seq.exists isInteropOptional
        && attributes
           |> Seq.forall (fun attribute -> isInteropOptional attribute || isInteropDefaultParameterValue attribute)
        && match tryTypeDefinition parameter.Type, defaultValue with
           | ValueSome definition, _ when isByRefLike definition -> false
           // As in the other direction, `?x = Some 1` would need a `Nullable<int> option` after the conversion.
           | ValueSome definition, _ when hasFullName OptionalParameterDefaultValueConversion.nullableTypeName definition -> false
           | ValueSome definition, ValueNone -> not (passesMissingValueWhenOmitted definition)
           | ValueSome definition, ValueSome(SynExpr.Const(constant, _)) ->
               OptionalParameterDefaultValueConversion.isConstantOfType definition.TryFullName constant
           | ValueNone, ValueNone -> true
           | _ -> false

    static let isConvertibleDotNetOptional
        (memberSymbol: FSharpSymbol)
        (parameter: OptionalParameterDefaultValueConversion.Parameter)
        (defaultValue: SynExpr voption)
        =
        tryParameterSymbol memberSymbol parameter.Ident.idText
        |> ValueOption.exists (canBeFSharpOptional defaultValue)

    static let projectAndDependentsSupportStructOptionals (project: Project) =
        cancellableTask {
            let solution = project.Solution

            let projects =
                [
                    project

                    for id in solution.GetProjectDependencyGraph().GetProjectsThatTransitivelyDependOnThisProject project.Id do
                        let dependent = solution.GetProject id

                        if dependent.IsFSharp then
                            dependent
                ]

            let mutable isSupported = true

            for candidate in projects do
                if isSupported then
                    let! _, _, parsingOptions, _ = candidate.GetFSharpCompilationOptionsAsync()

                    isSupported <-
                        LanguageVersion(parsingOptions.LangVersionText).SupportsFeature
                            LanguageFeature.SupportValueOptionsAsOptionalParameters

            return isSupported
        }

    static let duplicatesOverload
        (memberUse: FSharpSymbolUse)
        (parameter: OptionalParameterDefaultValueConversion.Parameter)
        (becomes: FSharpType -> FSharpType -> bool)
        =
        match memberUse.Symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            OptionalParameterDefaultValueConversion.duplicatesOverload parameter.Ident.idText becomes mfv
        | _ -> false

    static let documentAction (document: Document) (sourceText: SourceText) (title: string) (changes: TextChange list) =
        CodeAction.Create(title, cancellableTask { return document.WithText(sourceText.WithChanges changes) }, title)

    static let changedSolution
        (document: Document)
        (sourceText: SourceText)
        (checkResults: FSharpCheckFileResults)
        (memberUse: FSharpSymbolUse)
        (parameter: OptionalParameterDefaultValueConversion.Parameter)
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
                    useDocument.GetFSharpParseAndCheckResultsAsync(nameof FSharpConvertOptionalParameterDefaultValueRefactoring)

                let changes =
                    [
                        if documentId = document.Id then
                            yield! definitionChanges

                        for _, useRange in documentUses do
                            yield!
                                OptionalParameterDefaultValueConversion.callSiteChanges
                                    useCheckResults
                                    text
                                    useParseResults.ParseTree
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

    static let actionsFor
        (document: Document)
        (sourceText: SourceText)
        (parseTree: ParsedInput)
        (checkResults: FSharpCheckFileResults)
        (memberUse: FSharpSymbolUse)
        (parameter: OptionalParameterDefaultValueConversion.Parameter)
        =
        cancellableTask {
            let! cancellationToken = CancellableTask.getCancellationToken ()

            match parameter.Form with
            | OptionalParameterDefaultValueConversion.Form.FSharpOptional _ when
                duplicatesOverload memberUse parameter OptionalParameterDefaultValueConversion.isUnwrapped
                ->
                return []
            | OptionalParameterDefaultValueConversion.Form.FSharpOptional optionalValRange ->
                match OptionalParameterDefaultValueConversion.tryGetSymbolUse checkResults sourceText [ parameter.Ident ] with
                | Some parameterUse ->
                    let memberRange = parameter.MemberBinding.RangeOfBindingWithRhs

                    let isUseInMemberBody (symbolUse: FSharpSymbolUse) =
                        not symbolUse.IsFromDefinition
                        && Position.posGeq symbolUse.Range.Start memberRange.Start
                        && Position.posGeq memberRange.End symbolUse.Range.End

                    let usesInBody =
                        checkResults.GetUsesOfSymbolInFile(parameterUse.Symbol, cancellationToken = cancellationToken)
                        |> Seq.filter isUseInMemberBody
                        |> Seq.map _.Range
                        |> List.ofSeq

                    return
                        OptionalParameterDefaultValueConversion.tryToDotNetChanges
                            checkResults
                            sourceText
                            parseTree
                            parameter
                            (tryOptionalValueTypeName parameterUse.Symbol)
                            optionalValRange
                            usesInBody
                        |> ValueOption.map (documentAction document sourceText (SR.UseDotNetOptionalParameter()))
                        |> ValueOption.toList
                | None -> return []
            | OptionalParameterDefaultValueConversion.Form.DotNetOptional(lists, defaultValue) when
                isConvertibleDotNetOptional memberUse.Symbol parameter defaultValue
                ->
                let! options = document.GetOptionsAsync cancellationToken
                let! isStructSupported = projectAndDependentsSupportStructOptionals document.Project

                let indentSize =
                    options.GetOption(FormattingOptions.IndentationSize, FSharpConstants.FSharpLanguageName)

                let tryChanges (asStruct: bool) =
                    OptionalParameterDefaultValueConversion.tryToFSharpChanges
                        checkResults
                        sourceText
                        indentSize
                        parameter
                        lists
                        defaultValue
                        asStruct

                let isTaken (optionTypeName: string) =
                    duplicatesOverload memberUse parameter (OptionalParameterDefaultValueConversion.isWrappedIn optionTypeName)

                return
                    [
                        match tryChanges false with
                        | ValueSome changes when not (isTaken "Microsoft.FSharp.Core.FSharpOption`1") ->
                            yield documentAction document sourceText (SR.UseFSharpOptionalParameter()) changes
                        | _ -> ()

                        match tryChanges true with
                        | ValueSome definitionChanges when isStructSupported && not (isTaken "Microsoft.FSharp.Core.FSharpValueOption`1") ->
                            let title = SR.UseFSharpStructOptionalParameter()

                            // A state machine is reused by every call of one cancellable task, so preview and apply each get their own.
                            yield
                                CodeAction.Create(
                                    title,
                                    (fun ct -> changedSolution document sourceText checkResults memberUse parameter definitionChanges ct),
                                    title
                                )
                        | _ -> ()
                    ]
            | OptionalParameterDefaultValueConversion.Form.DotNetOptional _ -> return []
        }

    override _.ComputeRefactoringsAsync context =
        cancellableTask {
            let document = context.Document

            if not (document.IsFSharpSignatureFile || hasSignatureFile document) then
                let! cancellationToken = CancellableTask.getCancellationToken ()
                let! sourceText = document.GetTextAsync cancellationToken
                let! parseResults = document.GetFSharpParseResultsAsync(nameof FSharpConvertOptionalParameterDefaultValueRefactoring)

                let caret =
                    let linePosition = sourceText.Lines.GetLinePosition context.Span.Start
                    Position.mkPos (Line.fromZ linePosition.Line) linePosition.Character

                match OptionalParameterDefaultValueConversion.tryParameter caret parseResults.ParseTree with
                | ValueSome parameter when
                    not (OptionalParameterDefaultValueConversion.hasConditionalDirective sourceText parameter.MemberBinding)
                    ->
                    let! _, checkResults =
                        document.GetFSharpParseAndCheckResultsAsync(nameof FSharpConvertOptionalParameterDefaultValueRefactoring)

                    match OptionalParameterDefaultValueConversion.tryGetSymbolUse checkResults sourceText [ parameter.MemberName ] with
                    | Some memberUse when isConvertibleMember memberUse.Symbol ->
                        let! actions = actionsFor document sourceText parseResults.ParseTree checkResults memberUse parameter

                        // Callers that no search of symbol uses reaches: other languages, and member constraints.
                        if
                            not actions.IsEmpty
                            && not (SymbolHelpers.hasDependentsInOtherLanguages memberUse document)
                        then
                            let! isConstrained =
                                SymbolHelpers.isNamedByMemberConstraint parameter.MemberName.idText checkResults document.Project.Solution

                            if not isConstrained then
                                List.iter context.RegisterRefactoring actions
                    | _ -> ()
                | _ -> ()
        }
        |> CancellableTask.startAsTask context.CancellationToken
