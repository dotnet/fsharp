// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module internal Microsoft.VisualStudio.FSharp.Editor.StructPropagation

open System
open System.Collections.Generic
open System.Threading
open System.Threading.Tasks

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CodeActions
open Microsoft.CodeAnalysis.CodeRefactorings
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.Shell
open Microsoft.VisualStudio.Shell.Interop

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Symbols
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text

open CancellableTasks
open StructConversion

[<NoComparison; NoEquality>]
type private Source =
    {
        Document: Document
        Text: SourceText
        Tree: ParsedInput
        Check: FSharpCheckFileResults
    }

[<RequireQualifiedAccess; NoComparison; NoEquality>]
type private Slot =
    | Value of symbolUse: FSharpSymbolUse * source: Source
    | Field of symbolUse: FSharpSymbolUse * source: Source
    | Holder of symbolUse: FSharpSymbolUse * source: Source
    | Result of functionUse: FSharpSymbolUse * source: Source
    | Parameter of functionUse: FSharpSymbolUse * source: Source * group: int * index: int voption

let private symbolUseAt (source: Source) (ident: Ident) =
    symbolUseAtIdent source.Text source.Check ident

let private startsAt (position: pos) (ident: Ident) =
    Position.posEq ident.idRange.Start position

let private endsAt (position: pos) (ident: Ident) =
    Position.posEq ident.idRange.End position

let rec private skipArrows (groups: int) (ty: FSharpType) =
    if groups > 0 && ty.IsFunctionType then
        skipArrows (groups - 1) ty.GenericArguments[1]
    else
        ty

let private isGenericParameter (mfv: FSharpMemberOrFunctionOrValue) (group: int) (index: int voption) =
    if group < mfv.CurriedParameterGroups.Count then
        let parameters = mfv.CurriedParameterGroups[group]

        match index with
        | ValueSome index when index < parameters.Count -> parameters[index].Type.IsGenericParameter
        | ValueSome _ -> false
        | ValueNone -> parameters.Count = 1 && parameters[0].Type.IsGenericParameter
    else
        match mfv.FullTypeSafe |> Option.map (skipArrows group) with
        | Some ty when ty.IsFunctionType ->
            let domain = ty.GenericArguments[0]

            match index with
            | ValueSome index when domain.IsTupleType && index < domain.GenericArguments.Count ->
                domain.GenericArguments[index].IsGenericParameter
            | ValueSome _ -> false
            | ValueNone -> domain.IsGenericParameter
        | _ -> false

let rec private tryPatternIdent (pat: SynPat) =
    match pat with
    | SynPat.Named(ident = SynIdent(ident, _))
    | SynPat.OptionalVal(ident, _) -> ValueSome ident
    | SynPat.Paren(pat = inner)
    | SynPat.Typed(pat = inner)
    | SynPat.Attrib(pat = inner) -> tryPatternIdent inner
    | _ -> ValueNone

let rec private stripParenPats (pat: SynPat) =
    match pat with
    | SynPat.Paren(pat = inner) -> stripParenPats inner
    | _ -> pat

[<return: Struct>]
let private (|NameEqualsValue|_|) (expr: SynExpr) =
    match expr with
    | SynExpr.App(
        isInfix = false
        funcExpr = SynExpr.App(
            isInfix = true; funcExpr = SynExpr.LongIdent(longDotId = SynLongIdent(id = [ operator ])); argExpr = SynExpr.Ident name)
        argExpr = value) when String.Equals(operator.idText, "op_Equality", StringComparison.Ordinal) -> ValueSome(struct (name, value))
    | _ -> ValueNone

[<return: Struct>]
let private (|FunctionHead|_|) (pat: SynPat) =
    match pat with
    | SynPat.LongIdent(longDotId = SynLongIdent(id = ids); argPats = SynArgPats.Pats(_ :: _)) ->
        match List.tryLast ids with
        | Some name -> ValueSome name
        | None -> ValueNone
    | _ -> ValueNone

let rec private tryForwardedFunction (body: SynExpr) =
    match body with
    | SynExpr.Typed(expr = inner) -> tryForwardedFunction inner
    | _ -> tryCallee body 0

let rec private tryFullApplication (node: SynExpr) (path: SyntaxVisitorPath) (remaining: int) =
    if remaining = 0 then
        ValueSome(struct (node, path))
    else
        match path with
        | SyntaxNode.SynExpr(SynExpr.TypeApp(expr = inner) | SynExpr.Paren(expr = inner) as wrapper) :: rest when isSame inner node ->
            tryFullApplication wrapper rest remaining
        | SyntaxNode.SynExpr(SynExpr.App(isInfix = false; funcExpr = funcExpr) as app) :: rest when isSame funcExpr node ->
            tryFullApplication app rest (remaining - 1)
        | _ -> ValueNone

let rec private tryArgumentInGroup (node: SynExpr) (path: SyntaxVisitorPath) (group: int) =
    match path with
    | SyntaxNode.SynExpr(SynExpr.TypeApp(expr = inner) | SynExpr.Paren(expr = inner) as wrapper) :: rest when isSame inner node ->
        tryArgumentInGroup wrapper rest group
    | SyntaxNode.SynExpr(SynExpr.App(isInfix = false; funcExpr = funcExpr; argExpr = argument) as app) :: rest when isSame funcExpr node ->
        if group = 0 then
            ValueSome(struct (argument, SyntaxNode.SynExpr app :: rest))
        else
            tryArgumentInGroup app rest (group - 1)
    | _ -> ValueNone

let rec private tryForwardingBinding (node: SynExpr) (path: SyntaxVisitorPath) (applied: int) =
    match path with
    | SyntaxNode.SynExpr(SynExpr.TypeApp(expr = inner) | SynExpr.Paren(expr = inner) | SynExpr.Typed(expr = inner) as wrapper) :: rest when
        isSame inner node
        ->
        tryForwardingBinding wrapper rest applied
    | SyntaxNode.SynExpr(SynExpr.App(isInfix = false; funcExpr = funcExpr) as app) :: rest when isSame funcExpr node ->
        tryForwardingBinding app rest (applied + 1)
    | SyntaxNode.SynBinding(SynBinding(headPat = headPat; expr = body)) :: _ when isSame body node ->
        tryPatternIdent headPat |> ValueOption.map (fun name -> struct (name, applied))
    | _ -> ValueNone

let rec private tryLambda (expr: SynExpr) (path: SyntaxVisitorPath) =
    match expr with
    | SynExpr.Paren(expr = inner)
    | SynExpr.Typed(expr = inner) -> tryLambda inner (SyntaxNode.SynExpr expr :: path)
    | SynExpr.Lambda(parsedData = Some(args, body)) -> ValueSome(struct (args, body, SyntaxNode.SynExpr expr :: path))
    | _ -> ValueNone

let rec private tryLambdaOwner (lambda: SynExpr) (path: SyntaxVisitorPath) =
    match path with
    | SyntaxNode.SynExpr(SynExpr.Paren(expr = inner) | SynExpr.Typed(expr = inner) as wrapper) :: rest when isSame inner lambda ->
        tryLambdaOwner wrapper rest
    | SyntaxNode.SynBinding(SynBinding(headPat = headPat; expr = body)) :: _ when isSame body lambda -> tryPatternIdent headPat
    | _ -> ValueNone

let rec private tryMatchedExpression (pat: SynPat) (path: SyntaxVisitorPath) =
    match path with
    | SyntaxNode.SynPat(SynPat.Paren _ | SynPat.Typed _ | SynPat.As _ as wrapper) :: rest -> tryMatchedExpression wrapper rest
    | SyntaxNode.SynBinding(SynBinding(headPat = headPat; expr = body)) :: _ when isSame headPat pat -> ValueSome(struct (body, path))
    | SyntaxNode.SynMatchClause(SynMatchClause(pat = clausePat)) :: SyntaxNode.SynExpr(SynExpr.Match(expr = scrutinee) as matchExpr) :: rest when
        isSame clausePat pat
        ->
        ValueSome(struct (scrutinee, SyntaxNode.SynExpr matchExpr :: rest))
    | _ -> ValueNone

let rec private annotationsOn (pat: SynPat) (path: SyntaxVisitorPath) =
    match path with
    | SyntaxNode.SynPat(SynPat.Paren(pat = inner) as paren) :: rest when isSame inner pat -> annotationsOn paren rest
    | SyntaxNode.SynPat(SynPat.Typed(pat = inner; targetType = annotation) as typed) :: rest when isSame inner pat ->
        annotation :: annotationsOn typed rest
    | _ -> []

/// The parameter that the pattern is: an argument of a function or a lambda, or an element of a tupled argument.
let private tryParameterOf (pat: SynPat) (path: SyntaxVisitorPath) =
    let rec outermost (pat: SynPat) (path: SyntaxVisitorPath) =
        match path with
        | SyntaxNode.SynPat(SynPat.Paren(pat = inner) | SynPat.Typed(pat = inner) as wrapper) :: rest when isSame inner pat ->
            outermost wrapper rest
        | SyntaxNode.SynPat(SynPat.As _ as wrapper) :: rest -> outermost wrapper rest
        | _ -> struct (pat, path)

    let tryArgument (argument: SynPat) (headPath: SyntaxVisitorPath) =
        match headPath with
        | SyntaxNode.SynPat(SynPat.LongIdent(longDotId = SynLongIdent(id = ids); argPats = SynArgPats.Pats args)) :: SyntaxNode.SynBinding _ :: _ ->
            match List.tryFindIndex (isSame argument) args, List.tryLast ids with
            | Some group, Some name -> ValueSome(struct (name, group))
            | _ -> ValueNone
        | SyntaxNode.SynExpr(SynExpr.Lambda(parsedData = Some(args, _)) as lambda) :: rest ->
            match List.tryFindIndex (isSame argument) args, tryLambdaOwner lambda rest with
            | Some group, ValueSome name -> ValueSome(struct (name, group))
            | _ -> ValueNone
        | _ -> ValueNone

    let struct (argument, headPath) = outermost pat path

    match headPath with
    | SyntaxNode.SynPat(SynPat.Tuple(elementPats = elements) as tuple) :: rest ->
        let struct (whole, wholeHeadPath) = outermost tuple rest

        match tryArgument whole wholeHeadPath, List.tryFindIndex (isSame argument) elements with
        | ValueSome(struct (name, group)), Some index -> ValueSome(struct (name, group, ValueSome index))
        | _ -> ValueNone
    | _ ->
        tryArgument argument headPath
        |> ValueOption.map (fun struct (name, group) -> struct (name, group, ValueNone))

let private tryUseNode (tree: ParsedInput) (useRange: range) =
    let isUse (ident: Ident) =
        startsAt useRange.Start ident && endsAt useRange.End ident

    let endsWithUse (ids: Ident list) =
        List.tryLast ids |> Option.exists (endsAt useRange.End)

    (useRange.Start, tree)
    ||> ParsedInput.tryPickLast (fun path node ->
        match node with
        | SyntaxNode.SynExpr(SynExpr.Ident ident as expr) when isUse ident -> Some(expr, path)
        | SyntaxNode.SynExpr(SynExpr.LongIdent(longDotId = SynLongIdent(id = ids)) as expr)
        | SyntaxNode.SynExpr(SynExpr.DotGet(longDotId = SynLongIdent(id = ids)) as expr) when endsWithUse ids -> Some(expr, path)
        | _ -> None)

let private tryRecordFieldValue (tree: ParsedInput) (useRange: range) =
    let tryFieldValue (path: SyntaxVisitorPath) (record: SynExpr) (fields: SynExprRecordFieldOrSpread list) =
        fields
        |> List.tryPick (function
            | SynExprRecordFieldOrSpread.Field(field = SynExprRecordField(fieldName = (SynLongIdent(id = ids), _); expr = Some value)) when
                List.tryLast ids |> Option.exists (startsAt useRange.Start)
                ->
                Some(value, SyntaxNode.SynExpr record :: path)
            | _ -> None)

    (useRange.Start, tree)
    ||> ParsedInput.tryPickLast (fun path node ->
        match node with
        | SyntaxNode.SynExpr(SynExpr.Record(recordFields = fields) as record) -> tryFieldValue path record fields
        | _ -> None)

let private tryAssignedValue (tree: ParsedInput) (useRange: range) =
    (useRange.Start, tree)
    ||> ParsedInput.tryPickLast (fun path node ->
        match node with
        | SyntaxNode.SynExpr(SynExpr.LongIdentSet(longDotId = SynLongIdent(id = ids); expr = value) as assignment) when
            List.tryLast ids |> Option.exists (endsAt useRange.End)
            ->
            Some(value, SyntaxNode.SynExpr assignment :: path)
        | _ -> None)

let private tryAnonRecordFieldValue (tree: ParsedInput) (useRange: range) =
    (useRange.Start, tree)
    ||> ParsedInput.tryPickLast (fun path node ->
        match node with
        | SyntaxNode.SynExpr(SynExpr.AnonRecd(recordFields = fields) as record) ->
            fields
            |> List.tryPick (function
                | SynExprAnonRecordFieldOrSpread.Field(field = SynExprAnonRecordField(fieldName = SynLongIdent(id = ids); expr = value)) when
                    List.tryLast ids |> Option.exists (startsAt useRange.Start)
                    ->
                    Some(struct (value, record, path))
                | _ -> None)
        | _ -> None)

/// The types written at the node, including those that the walker does not visit as types.
let private typesAt (node: SyntaxNode) =
    match node with
    | SyntaxNode.SynType ty -> [ ty ]
    | SyntaxNode.SynBinding(SynBinding(returnInfo = Some(SynBindingReturnInfo(typeName = ty)))) -> [ ty ]
    | SyntaxNode.SynExpr(SynExpr.TypeApp(typeArgs = types)) -> types
    | SyntaxNode.SynTypeDefn(SynTypeDefn(typeRepr = SynTypeDefnRepr.Simple(SynTypeDefnSimpleRepr.Record(recordFieldsAndSpreads = fields), _))) ->
        [
            for field in fields do
                match field with
                | SynFieldOrSpread.Field(SynField(fieldType = ty)) -> ty
                | SynFieldOrSpread.Spread _ -> ()
        ]
    | SyntaxNode.SynTypeDefn(SynTypeDefn(typeRepr = SynTypeDefnRepr.Simple(SynTypeDefnSimpleRepr.Union(unionCases = cases), _))) ->
        [
            for SynUnionCase(caseType = caseType) in cases do
                match caseType with
                | SynUnionCaseKind.Fields fields ->
                    for SynField(fieldType = ty) in fields do
                        ty
                | SynUnionCaseKind.FullType _ -> ()
        ]
    | _ -> []

let private tryAnonRecordFieldType (tree: ParsedInput) (useRange: range) =
    let isAnonRecord (ty: SynType) =
        match ty with
        | SynType.AnonRecd _ -> true
        | _ -> false

    let tryFieldType (annotation: SynType) =
        match tryTypeAt isAnonRecord useRange.Start annotation with
        | ValueSome(SynType.AnonRecd(fields = fields)) ->
            fields
            |> List.tryPick (fun (name, fieldType) ->
                if startsAt useRange.Start name then
                    Some fieldType
                else
                    None)
        | _ -> None

    (useRange.Start, tree)
    ||> ParsedInput.tryPickLast (fun _ node -> typesAt node |> List.tryPick tryFieldType)

/// Whether only a member of the value is read at the use.
let private isMemberRead (tree: ParsedInput) (useRange: range) =
    (useRange.Start, tree)
    ||> ParsedInput.exists (fun _ node ->
        match node with
        | SyntaxNode.SynExpr(SynExpr.LongIdent(longDotId = SynLongIdent(id = ids))) ->
            ids |> List.exists (endsAt useRange.End)
            && not (List.tryLast ids |> Option.exists (endsAt useRange.End))
        | _ -> false)

// An anonymous record field is declared nowhere: the labels of the record and the types of its fields tell which it is.
let private anonFieldKey (field: FSharpField) =
    let record, fieldTypes, index = field.AnonRecordFieldDetails
    let labels = String.concat ";" record.SortedFieldNames
    let types = fieldTypes |> Seq.map string |> String.concat ";"
    $"F|{labels}|{types}|{index}"

let private tryNamedBinding (tree: ParsedInput) (declaration: range) =
    (ValueNone, tree)
    ||> ParsedInput.fold (fun found path node ->
        match found, node with
        | ValueNone, SyntaxNode.SynBinding(SynBinding(headPat = headPat; expr = body)) when
            tryPatternIdent headPat |> ValueOption.exists (startsAt declaration.Start)
            ->
            ValueSome(struct (body, node :: path))
        | _ -> found)

let private tryParameterPattern (tree: ParsedInput) (declaration: range) (group: int) (index: int voption) =
    let pathTo (pat: SynPat) (parentPath: SyntaxVisitorPath) =
        match pat with
        | SynPat.Paren _ -> SyntaxNode.SynPat pat :: parentPath
        | _ -> parentPath

    let parameterIn (args: SynPat list) (argsPath: SyntaxVisitorPath) =
        if group >= args.Length then
            ValueNone
        else
            let argument = List.item group args
            let argumentPath = pathTo argument argsPath

            match stripParenPats argument, index with
            | SynPat.Tuple(elementPats = elements) as tuple, ValueSome index when index < elements.Length ->
                let element = List.item index elements
                ValueSome(struct (stripParenPats element, pathTo element (SyntaxNode.SynPat tuple :: argumentPath)))
            | _, ValueSome _ -> ValueNone
            | parameter, ValueNone -> ValueSome(struct (parameter, argumentPath))

    (ValueNone, tree)
    ||> ParsedInput.fold (fun found path node ->
        match found, node with
        | ValueNone,
          SyntaxNode.SynBinding(SynBinding(
              headPat = SynPat.LongIdent(longDotId = SynLongIdent(id = ids); argPats = SynArgPats.Pats args) as headPat)) when
            List.tryLast ids |> Option.exists (startsAt declaration.Start)
            ->
            parameterIn args (SyntaxNode.SynPat headPat :: node :: path)
        | _ -> found)
    |> ValueOption.orElseWith (fun () ->
        tryNamedBinding tree declaration
        |> ValueOption.bind (fun struct (body, bodyPath) -> tryLambda body bodyPath)
        |> ValueOption.bind (fun struct (args, _, argsPath) -> parameterIn args argsPath))

let rec private isStructCandidateAbbreviation (source: Source) (annotation: SynType) =
    match stripParenTypes annotation with
    | SynType.App(typeName = typeName) -> isStructCandidateAbbreviation source typeName
    | SynType.LongIdent(SynLongIdent(id = ids)) ->
        match List.tryLast ids |> Option.bind (symbolUseAt source) |> Option.map _.Symbol with
        | Some(:? FSharpEntity as entity) when entity.IsFSharpAbbreviation ->
            let abbreviated = entity.AbbreviatedType.StripAbbreviations()
            abbreviated.IsTupleType || abbreviated.IsAnonRecordType
        | _ -> false
    | _ -> false

let private hasName (name: string) (parameter: FSharpParameter) =
    parameter.Name
    |> Option.exists (fun parameterName -> String.Equals(parameterName, name, StringComparison.Ordinal))

let private tryParameterName (symbol: FSharpSymbol) (group: int) (index: int voption) =
    match symbol with
    | :? FSharpMemberOrFunctionOrValue as mfv when mfv.IsMember && group < mfv.CurriedParameterGroups.Count ->
        let parameters = mfv.CurriedParameterGroups[group]

        match index with
        | ValueSome index when index < parameters.Count -> parameters[index].Name
        | ValueNone when parameters.Count = 1 -> parameters[0].Name
        | _ -> None
    | _ -> None

let private tryArgumentValue (parameterName: string option) (index: int voption) (argument: SynExpr) (argumentPath: SyntaxVisitorPath) =
    let struct (elements, elementsPath) =
        match argument with
        | SynExpr.Paren(expr = SynExpr.Tuple(exprs = exprs) as tuple) ->
            struct (exprs, SyntaxNode.SynExpr tuple :: SyntaxNode.SynExpr argument :: argumentPath)
        | SynExpr.Paren(expr = inner) -> struct ([ inner ], SyntaxNode.SynExpr argument :: argumentPath)
        | _ -> struct ([], argumentPath)

    let named =
        match parameterName with
        | Some parameterName ->
            elements
            |> Seq.tryPickV (fun element ->
                match element with
                | NameEqualsValue(struct (name, value)) when String.Equals(name.idText, parameterName, StringComparison.Ordinal) ->
                    ValueSome(struct (value, SyntaxNode.SynExpr element :: elementsPath))
                | _ -> ValueNone)
        | None -> ValueNone

    match named, index, argument with
    | ValueSome _, _, _ -> named
    | ValueNone, ValueSome index, SynExpr.Paren(expr = SynExpr.Tuple(exprs = exprs)) when index < exprs.Length ->
        ValueSome(struct (List.item index exprs, elementsPath))
    | ValueNone, ValueSome _, _ -> ValueNone
    | ValueNone, ValueNone, _ -> ValueSome(struct (argument, argumentPath))

let private groupCount (mfv: FSharpMemberOrFunctionOrValue) =
    let rec arrows (ty: FSharpType) =
        if ty.IsFunctionType then
            1 + arrows ty.GenericArguments[1]
        else
            0

    if mfv.CurriedParameterGroups.Count > 0 then
        mfv.CurriedParameterGroups.Count
    else
        match mfv.FullTypeSafe with
        | Some ty -> max 1 (arrows ty)
        | None -> 1

let private isValueSymbol (symbol: FSharpSymbol) =
    match symbol with
    | :? FSharpField as field -> not field.FieldType.IsGenericParameter
    | :? FSharpMemberOrFunctionOrValue as mfv ->
        not mfv.IsFunction
        && not mfv.IsMember
        && not (mfv.FullTypeSafe |> Option.exists _.IsGenericParameter)
    | _ -> false

let private tryPartiallyAppliedFunction (source: Source) (body: SynExpr) =
    let isPartiallyApplied struct (callee: Ident, applied: int) =
        match symbolUseAt source callee |> Option.map _.Symbol with
        | Some(:? FSharpMemberOrFunctionOrValue as mfv) -> (mfv.IsFunction || mfv.IsMember) && applied < groupCount mfv
        | _ -> false

    tryForwardedFunction body |> ValueOption.filter isPartiallyApplied

let private hasTypeArguments (source: Source) (name: Ident) =
    source.Text.Lines[name.idRange.EndLine - 1].ToString().AsSpan(name.idRange.EndColumn).StartsWith("<".AsSpan(), StringComparison.Ordinal)

/// Whether no argument gives the function's result its type, so every call takes it at a type of its own.
let private hasFreeResultType (mfv: FSharpMemberOrFunctionOrValue) =
    let rec mentions (typar: FSharpGenericParameter) (ty: FSharpType) =
        // A type parameter has no generic arguments to look into, and asking for them throws.
        if ty.IsGenericParameter then
            ty.GenericParameter = typar
        else
            ty.GenericArguments |> Seq.exists (mentions typar)

    let result = mfv.ReturnParameter.Type

    // A member may also take the type from the object it is called on.
    not mfv.IsMember
    && result.IsGenericParameter
    && mfv.CurriedParameterGroups
       |> Seq.concat
       |> Seq.forall (fun parameter -> not (mentions result.GenericParameter parameter.Type))

/// Whether the use only throws, so it takes either tuple kind unless a type argument pins one.
let private onlyThrows (source: Source) (name: Ident) (mfv: FSharpMemberOrFunctionOrValue) =
    String.Equals(mfv.Assembly.SimpleName, "FSharp.Core", StringComparison.Ordinal)
    && not (hasTypeArguments source name)
    && match mfv.DisplayName with
       | "raise"
       | "reraise"
       | "failwith"
       | "failwithf"
       | "invalidArg"
       | "invalidOp"
       | "nullArg" -> true
       | _ -> false

let private tryFunctionBody (source: Source) (declaration: range) =
    (ValueNone, source.Tree)
    ||> ParsedInput.fold (fun found _ node ->
        match node with
        | SyntaxNode.SynBinding(SynBinding(headPat = SynPat.LongIdent(longDotId = SynLongIdent(id = ids)); expr = body)) when
            List.tryLast ids |> Option.exists (startsAt declaration.Start)
            ->
            ValueSome body
        | _ -> found)

/// Whether the function only throws whatever the type of its result, as `failwith` does. It follows the functions of
/// its own file that it ends in.
let private isGenericThrower (source: Source) (declaration: range) (mfv: FSharpMemberOrFunctionOrValue) =
    let seen = HashSet<int * int>()

    let rec functionThrows (declaration: range) (mfv: FSharpMemberOrFunctionOrValue) =
        hasFreeResultType mfv
        && seen.Add((declaration.StartLine, declaration.StartColumn))
        && tryFunctionBody source declaration |> ValueOption.exists throws

    and headThrows (name: Ident) =
        match symbolUseAt source name |> Option.map _.Symbol with
        | Some(:? FSharpMemberOrFunctionOrValue as mfv) when not (hasTypeArguments source name) ->
            let declaration = mfv.DeclarationLocation

            onlyThrows source name mfv
            || String.Equals(declaration.FileName, source.Document.FilePath, StringComparison.OrdinalIgnoreCase)
               && functionThrows declaration mfv
        | _ -> false

    and throws (expr: SynExpr) =
        match expr with
        | SynExpr.Paren(expr = inner)
        | SynExpr.Typed(expr = inner) -> throws inner
        | SynExpr.Sequential(expr2 = last) -> throws last
        | SynExpr.LetOrUse letOrUse -> throws letOrUse.Body
        | SynExpr.IfThenElse(thenExpr = thenExpr; elseExpr = Some elseExpr) -> throws thenExpr && throws elseExpr
        | SynExpr.Match(clauses = clauses) ->
            clauses
            |> List.forall (fun (SynMatchClause(resultExpr = result)) -> throws result)
        | SynExpr.App(isInfix = false; funcExpr = func) -> throws func
        | SynExpr.Ident name -> headThrows name
        | SynExpr.LongIdent(longDotId = SynLongIdent(id = ids)) -> List.tryLast ids |> Option.exists headThrows
        | _ -> false

    functionThrows declaration mfv

let private hasErrors (checkResults: FSharpCheckFileResults) =
    checkResults.Diagnostics
    |> Array.exists (fun d -> d.Severity = FSharpDiagnosticSeverity.Error)

/// Whether the conversion leaves what other files see of the document as it was.
let private keepsSignature (original: FSharpCheckFileResults) (converted: FSharpCheckFileResults) =
    match original.GenerateSignature(), converted.GenerateSignature() with
    | Some before, Some after -> String.Equals(before.ToString(), after.ToString(), StringComparison.Ordinal)
    | _ -> false

/// Whether no other file sees the declarations of the document: it compiles last, and no project depends on its project.
let private isSeenByNoOtherFile (document: Document) =
    cancellableTask {
        let project = document.Project
        let! _, _, _, options = project.GetFSharpCompilationOptionsAsync()

        return
            Array.tryLast options.SourceFiles
            |> Option.exists (fun last -> String.Equals(last, document.FilePath, StringComparison.OrdinalIgnoreCase))
            && project.Solution.GetProjectDependencyGraph().GetProjectsThatDirectlyDependOnThisProject(project.Id).Count = 0
    }

type private Engine(solution: Solution, kind: StructKind, toStruct: bool, userOpName: string) =
    let sources = Dictionary<DocumentId, Source>()
    let changes = Dictionary<DocumentId, ResizeArray<TextChange>>()
    let visited = HashSet<string>(StringComparer.Ordinal)
    let pending = Queue<Slot>()
    let useDocuments = HashSet<DocumentId>()
    let mutable failed = false
    // A converted value went where the propagation does not follow it.
    let mutable unfollowed = false

    let annotationChanges (sourceText: SourceText) (annotation: SynType) =
        kind.TypeChanges sourceText toStruct true (stripParenTypes annotation)

    let isDeclaration (useRange: range) (declaration: range) =
        String.Equals(useRange.FileName, declaration.FileName, StringComparison.OrdinalIgnoreCase)
        && Position.posEq useRange.Start declaration.Start

    let tryDeclarationDocument (symbol: FSharpSymbol) =
        match symbol.DeclarationLocation with
        | Some declaration ->
            solution.TryGetDocumentFromPath declaration.FileName
            |> ValueOption.map (fun document -> struct (declaration, document))
        | None -> ValueNone

    let keyOf (slotKind: string) (symbol: FSharpSymbol) =
        symbol.DeclarationLocation
        |> Option.map (fun m -> $"{slotKind}|{m.FileName}|{m.StartLine}|{m.StartColumn}")

    let tryFunctionUse (source: Source) (name: Ident) =
        match symbolUseAt source name with
        | Some functionUse when (tryDeclarationDocument functionUse.Symbol).IsSome ->
            match functionUse.Symbol with
            | :? FSharpMemberOrFunctionOrValue as mfv when mfv.IsFunction || mfv.IsMember -> ValueSome(struct (functionUse, mfv))
            | _ -> ValueNone
        | _ -> ValueNone

    member _.Load(document: Document) =
        cancellableTask {
            match sources.TryGetValue document.Id with
            | true, source -> return source
            | _ ->
                let! cancellationToken = CancellableTask.getCancellationToken ()
                let! text = document.GetTextAsync cancellationToken
                let! parseResults, checkResults = document.GetFSharpParseAndCheckResultsAsync userOpName

                let source =
                    {
                        Document = document
                        Text = text
                        Tree = parseResults.ParseTree
                        Check = checkResults
                    }

                sources[document.Id] <- source
                return source
        }

    member _.Add (source: Source) (newChanges: TextChange list) =
        let documentChanges =
            match changes.TryGetValue source.Document.Id with
            | true, documentChanges -> documentChanges
            | _ ->
                let documentChanges = ResizeArray()
                changes[source.Document.Id] <- documentChanges
                documentChanges

        for change in newChanges do
            let isKnown =
                documentChanges
                |> Seq.exists (fun known ->
                    known.Span = change.Span
                    && String.Equals(known.NewText, change.NewText, StringComparison.Ordinal))

            if not isKnown then
                documentChanges.Add change

    member this.AddOrFail (source: Source) (result: TextChange list voption) =
        match result with
        | ValueSome newChanges -> this.Add source newChanges
        | ValueNone -> failed <- true

    member this.AddAnnotation (source: Source) (annotation: SynType) =
        if isStructCandidateAbbreviation source annotation then
            failed <- true
        else
            this.Add source (annotationChanges source.Text annotation)

    member _.LoseTrack() = unfollowed <- true

    member _.Enqueue (key: string option) (slot: Slot) =
        match key with
        | Some key when visited.Add key -> pending.Enqueue slot
        | _ -> ()

    member this.EnqueueValue (source: Source) (ident: Ident) =
        match symbolUseAt source ident with
        | Some symbolUse when
            (tryDeclarationDocument symbolUse.Symbol).IsSome
            && isValueSymbol symbolUse.Symbol
            ->
            match symbolUse.Symbol with
            | :? FSharpField as field when field.IsAnonRecordField ->
                this.Enqueue (Some(anonFieldKey field)) (Slot.Field(symbolUse, source))
            | symbol -> this.Enqueue (keyOf "S" symbol) (Slot.Value(symbolUse, source))
        | _ -> this.LoseTrack()

    member this.EnqueueResult (source: Source) (name: Ident) =
        match symbolUseAt source name |> Option.map _.Symbol with
        | Some(:? FSharpMemberOrFunctionOrValue as mfv) when onlyThrows source name mfv -> ()
        // A type argument pins the tuple kind where the conversion does not go.
        | Some(:? FSharpMemberOrFunctionOrValue as mfv) when hasFreeResultType mfv && hasTypeArguments source name -> this.LoseTrack()
        | _ ->
            match tryFunctionUse source name with
            | ValueSome(struct (functionUse, _)) -> this.Enqueue (keyOf "R" functionUse.Symbol) (Slot.Result(functionUse, source))
            | ValueNone -> this.LoseTrack()

    member this.EnqueueParameter (source: Source) (functionName: Ident) (group: int) (index: int voption) =
        match tryFunctionUse source functionName with
        | ValueSome(struct (functionUse, mfv)) when not (isGenericParameter mfv group index) ->
            let position =
                match index with
                | ValueSome index -> $"{group}|{index}"
                | ValueNone -> $"{group}"

            this.Enqueue
                (keyOf "P" functionUse.Symbol |> Option.map (fun key -> $"{key}|{position}"))
                (Slot.Parameter(functionUse, source, group, index))
        | _ -> this.LoseTrack()

    member this.EnqueueNamedParameter (source: Source) (methodName: Ident) (group: int) (parameterName: Ident) =
        match symbolUseAt source methodName |> Option.map _.Symbol with
        | Some(:? FSharpMemberOrFunctionOrValue as mfv) when mfv.IsMember && group < mfv.CurriedParameterGroups.Count ->
            let parameters = mfv.CurriedParameterGroups[group]

            match parameters |> Seq.tryFindIndexV (hasName parameterName.idText) with
            | ValueSome _ when parameters.Count = 1 -> this.EnqueueParameter source methodName group ValueNone
            | ValueSome index -> this.EnqueueParameter source methodName group (ValueSome index)
            | ValueNone -> this.LoseTrack()
        | _ -> this.LoseTrack()

    member this.IntoPattern (source: Source) (pat: SynPat) (path: SyntaxVisitorPath) =
        match pat with
        | SynPat.Paren(pat = inner) -> this.IntoPattern source inner (SyntaxNode.SynPat pat :: path)
        | SynPat.Typed(pat = inner; targetType = annotation) ->
            this.AddAnnotation source annotation
            this.IntoPattern source inner (SyntaxNode.SynPat pat :: path)
        | SynPat.Named(ident = SynIdent(ident, _))
        | SynPat.LongIdent(longDotId = SynLongIdent(id = [ ident ]); argPats = SynArgPats.Pats []) -> this.EnqueueValue source ident
        | _ when kind.IsPat pat path -> this.AddOrFail source (kind.PatChanges source.Text toStruct pat path)
        | SynPat.As(lhsPat = lhs; rhsPat = rhs) ->
            this.IntoPattern source lhs (SyntaxNode.SynPat pat :: path)
            this.IntoPattern source rhs (SyntaxNode.SynPat pat :: path)
        | SynPat.Wild _ -> ()
        | _ -> this.LoseTrack()

    member this.FlowOut (source: Source) (node: SynExpr) (path: SyntaxVisitorPath) =
        match path with
        | SyntaxNode.SynExpr(SynExpr.Paren(expr = inner) as paren) :: rest when isSame inner node -> this.FlowOut source paren rest
        | SyntaxNode.SynExpr(SynExpr.Typed(expr = inner; targetType = annotation) as typed) :: rest when isSame inner node ->
            this.AddAnnotation source annotation
            this.FlowOut source typed rest
        | SyntaxNode.SynBinding(SynBinding(headPat = headPat; expr = body)) :: _ when isSame body node ->
            match headPat with
            | FunctionHead name -> this.EnqueueResult source name
            | _ -> this.IntoPattern source headPat path
        | SyntaxNode.SynExpr(SynExpr.Sequential(expr2 = last) as container) :: rest when isSame last node ->
            this.FlowOut source container rest
        | SyntaxNode.SynExpr(SynExpr.LetOrUse letOrUse as container) :: rest when isSame letOrUse.Body node ->
            this.FlowOut source container rest
        | SyntaxNode.SynExpr(SynExpr.IfThenElse(thenExpr = thenExpr; elseExpr = Some elseExpr) as container) :: rest when
            isSame thenExpr node || isSame elseExpr node
            ->
            this.FlowOutOfBranch source container rest
        | SyntaxNode.SynExpr(SynExpr.TryFinally(tryExpr = body) as container) :: rest when isSame body node ->
            this.FlowOut source container rest
        | SyntaxNode.SynExpr(SynExpr.TryWith(tryExpr = body) as container) :: rest when isSame body node ->
            this.FlowOutOfBranch source container rest
        | SyntaxNode.SynMatchClause(SynMatchClause(resultExpr = result)) :: SyntaxNode.SynExpr(SynExpr.Match _ | SynExpr.TryWith _ as container) :: rest when
            isSame result node
            ->
            this.FlowOutOfBranch source container rest
        | SyntaxNode.SynExpr(SynExpr.Lambda(parsedData = Some(_, body)) as lambda) :: rest when isSame body node ->
            match tryLambdaOwner lambda rest with
            | ValueSome name -> this.EnqueueResult source name
            | ValueNone -> this.LoseTrack()
        | SyntaxNode.SynExpr(NameEqualsValue(struct (parameterName, value))) :: rest when isSame value node ->
            this.FlowOutOfNamedArgument source parameterName rest
        | SyntaxNode.SynExpr(SynExpr.App(isInfix = false; funcExpr = funcExpr; argExpr = argument)) :: _ when isSame argument node ->
            match tryCallee funcExpr 0 with
            | ValueSome(struct (name, group)) -> this.EnqueueParameter source name group ValueNone
            | ValueNone -> this.LoseTrack()
        | SyntaxNode.SynExpr(SynExpr.Tuple(exprs = exprs)) :: SyntaxNode.SynExpr(SynExpr.Paren _ as paren) :: SyntaxNode.SynExpr(SynExpr.App(
            isInfix = false; funcExpr = funcExpr; argExpr = argument)) :: _ when isSame argument paren ->
            match tryCallee funcExpr 0, List.tryFindIndex (isSame node) exprs with
            | ValueSome(struct (name, group)), Some index -> this.EnqueueParameter source name group (ValueSome index)
            | _ -> this.LoseTrack()
        | SyntaxNode.SynExpr(SynExpr.Record(recordFields = fields)) :: _ -> this.FlowOutOfRecordField source node fields
        | SyntaxNode.SynExpr(SynExpr.AnonRecd(recordFields = fields) as record) :: rest ->
            this.FlowOutOfAnonRecordField source node fields record rest
        | SyntaxNode.SynExpr(SynExpr.DotGet(expr = target)) :: _ when isSame target node -> ()
        | SyntaxNode.SynExpr(SynExpr.LongIdentSet(longDotId = SynLongIdent(id = ids); expr = value)) :: _ when isSame value node ->
            List.tryLast ids |> Option.iter (this.EnqueueValue source)
        | SyntaxNode.SynExpr(SynExpr.Match(expr = scrutinee; clauses = clauses) as matchExpr) :: rest when isSame scrutinee node ->
            for SynMatchClause(pat = pat) as clause in clauses do
                this.IntoPattern source pat (SyntaxNode.SynMatchClause clause :: SyntaxNode.SynExpr matchExpr :: rest)
        | _ -> this.LoseTrack()

    member this.FlowOutOfBranch (source: Source) (container: SynExpr) (path: SyntaxVisitorPath) =
        this.Retarget source container path
        this.FlowOut source container path

    member this.FlowOutOfNamedArgument (source: Source) (parameterName: Ident) (path: SyntaxVisitorPath) =
        match path with
        | SyntaxNode.SynExpr(SynExpr.Tuple _) :: SyntaxNode.SynExpr(SynExpr.Paren _ as paren) :: SyntaxNode.SynExpr(SynExpr.App(
            isInfix = false; funcExpr = funcExpr; argExpr = argument)) :: _
        | SyntaxNode.SynExpr(SynExpr.Paren _ as paren) :: SyntaxNode.SynExpr(SynExpr.App(
            isInfix = false; funcExpr = funcExpr; argExpr = argument)) :: _ when isSame argument paren ->
            match tryCallee funcExpr 0 with
            | ValueSome(struct (methodName, group)) -> this.EnqueueNamedParameter source methodName group parameterName
            | ValueNone -> this.LoseTrack()
        | _ -> this.LoseTrack()

    member this.FlowOutOfRecordField (source: Source) (node: SynExpr) (fields: SynExprRecordFieldOrSpread list) =
        let field =
            fields
            |> List.tryPick (function
                | SynExprRecordFieldOrSpread.Field(field = SynExprRecordField(fieldName = (SynLongIdent(id = ids), _); expr = Some value)) when
                    isSame value node
                    ->
                    List.tryLast ids
                | _ -> None)

        match field with
        | Some field -> this.EnqueueValue source field
        | None -> this.LoseTrack()

    member this.FlowOutOfAnonRecordField
        (source: Source)
        (node: SynExpr)
        (fields: SynExprAnonRecordFieldOrSpread list)
        (record: SynExpr)
        (path: SyntaxVisitorPath)
        =
        // A value that is not a field's is copied from, and the copy is a record of its own.
        fields
        |> List.tryPick (function
            | SynExprAnonRecordFieldOrSpread.Field(field = SynExprAnonRecordField(fieldName = SynLongIdent(id = ids); expr = value)) when
                isSame value node
                ->
                List.tryLast ids
            | _ -> None)
        |> Option.iter (fun field ->
            this.EnqueueValue source field
            this.CheckHolder source record path)

    // The record holding a converted value is not followed, so all that is safe is reading members of the names bound to it.
    member this.CheckHolder (source: Source) (record: SynExpr) (path: SyntaxVisitorPath) =
        match path with
        | SyntaxNode.SynExpr(SynExpr.Paren(expr = inner) | SynExpr.Typed(expr = inner) as wrapper) :: rest when isSame inner record ->
            this.CheckHolder source wrapper rest
        | SyntaxNode.SynBinding(SynBinding(headPat = headPat; expr = body)) :: _ when isSame body record ->
            match
                tryPatternIdent headPat
                |> ValueOption.bind (symbolUseAt source >> ValueOption.ofOption)
            with
            | ValueSome symbolUse when isValueSymbol symbolUse.Symbol ->
                this.Enqueue (keyOf "H" symbolUse.Symbol) (Slot.Holder(symbolUse, source))
            | _ -> this.LoseTrack()
        | _ -> this.LoseTrack()

    member this.Retarget (source: Source) (expr: SynExpr) (path: SyntaxVisitorPath) =
        let childPath = SyntaxNode.SynExpr expr :: path

        match expr with
        | SynExpr.Paren(expr = inner) -> this.Retarget source inner childPath
        | SynExpr.Typed(expr = inner; targetType = annotation) ->
            this.AddAnnotation source annotation
            this.Retarget source inner childPath
        | _ when kind.IsExpr (callsMethod source.Text source.Check) expr path ->
            this.AddOrFail source (kind.ExprChanges source.Text toStruct expr path)
        | SynExpr.Ident ident -> this.EnqueueValue source ident
        | SynExpr.LongIdent(longDotId = SynLongIdent(id = ids))
        | SynExpr.DotGet(longDotId = SynLongIdent(id = ids)) -> List.tryLast ids |> Option.iter (this.EnqueueValue source)
        | SynExpr.App(isInfix = false) ->
            match tryCallee expr 0 with
            | ValueSome(struct (name, _)) -> this.EnqueueResult source name
            | ValueNone -> this.LoseTrack()
        | SynExpr.IfThenElse(thenExpr = thenExpr; elseExpr = Some elseExpr) ->
            this.Retarget source thenExpr childPath
            this.Retarget source elseExpr childPath
        | SynExpr.Match(clauses = clauses) -> this.RetargetResults source clauses childPath
        | SynExpr.TryFinally(tryExpr = body) -> this.Retarget source body childPath
        | SynExpr.TryWith(tryExpr = body; withCases = handlers) ->
            this.Retarget source body childPath
            this.RetargetResults source handlers childPath
        | SynExpr.Sequential(expr2 = last) -> this.Retarget source last childPath
        | SynExpr.LetOrUse letOrUse -> this.Retarget source letOrUse.Body childPath
        // A tuple that this has already converted, or one that is an argument list, produces no other value.
        | SynExpr.Tuple _ -> ()
        | _ -> this.LoseTrack()

    member this.RetargetValue (source: Source) (struct (value, path): struct (SynExpr * SyntaxVisitorPath)) =
        this.Retarget source value path

    member this.FromMatched (source: Source) (struct (matched, matchedPath): struct (SynExpr * SyntaxVisitorPath)) =
        this.Retarget source matched matchedPath
        this.FlowOut source matched matchedPath

    member this.RetargetResults (source: Source) (clauses: SynMatchClause list) (path: SyntaxVisitorPath) =
        for SynMatchClause(resultExpr = result) as clause in clauses do
            this.Retarget source result (SyntaxNode.SynMatchClause clause :: path)

    member this.Define (source: Source) (declaration: range) =
        let isDeclared = startsAt declaration.Start

        let isDefined =
            (false, source.Tree)
            ||> ParsedInput.fold (fun isDefined path node -> this.DefineAt source isDeclared path node || isDefined)

        if not isDefined then
            this.LoseTrack()

    /// Converts what gives the declared name its value, and tells whether the node is what does.
    member this.DefineAt (source: Source) (isDeclared: Ident -> bool) (path: SyntaxVisitorPath) (node: SyntaxNode) : bool =
        match node with
        | SyntaxNode.SynBinding(SynBinding(headPat = headPat; expr = body)) when tryPatternIdent headPat |> ValueOption.exists isDeclared ->
            this.Retarget source body (node :: path)
            true
        | SyntaxNode.SynExpr(SynExpr.Match(expr = scrutinee; clauses = clauses)) when
            clauses
            |> List.exists (fun (SynMatchClause(pat = pat)) -> tryPatternIdent pat |> ValueOption.exists isDeclared)
            ->
            this.Retarget source scrutinee (node :: path)
            true
        | SyntaxNode.SynPat(SynPat.As(lhsPat = lhs; rhsPat = rhs) as pat) when
            tryPatternIdent lhs |> ValueOption.exists isDeclared
            || tryPatternIdent rhs |> ValueOption.exists isDeclared
            ->
            match tryMatchedExpression pat path with
            | ValueSome matched ->
                this.FromMatched source matched
                true
            | ValueNone ->
                // `((a, b) as p)` is a parameter: its pattern and the arguments of every call follow `p`.
                match tryParameterOf pat path with
                | ValueSome(struct (name, group, index)) ->
                    this.IntoPattern source pat path
                    this.EnqueueParameter source name group index
                    true
                | ValueNone -> false
        | SyntaxNode.SynPat(SynPat.Typed(pat = inner; targetType = annotation)) when tryPatternIdent inner |> ValueOption.exists isDeclared ->
            this.AddAnnotation source annotation
            false
        // A parameter gets its value from the calls of the function.
        | SyntaxNode.SynPat((SynPat.Named(ident = SynIdent(ident, _)) | SynPat.OptionalVal(ident, _)) as pat) when isDeclared ident ->
            match tryParameterOf pat path with
            | ValueSome(struct (name, group, index)) ->
                this.EnqueueParameter source name group index
                true
            | ValueNone -> false
        // A field gets its value where the record is built, which the uses of the field include.
        | SyntaxNode.SynTypeDefn(SynTypeDefn(
            typeRepr = SynTypeDefnRepr.Simple(SynTypeDefnSimpleRepr.Record(recordFieldsAndSpreads = fields), _))) ->
            let mutable isField = false

            for field in fields do
                match field with
                | SynFieldOrSpread.Field(SynField(idOpt = Some ident; fieldType = annotation)) when isDeclared ident ->
                    this.AddAnnotation source annotation
                    isField <- true
                | _ -> ()

            isField
        | _ -> false

    member this.DefineResult (source: Source) (declaration: range) =
        let isDefined =
            (false, source.Tree)
            ||> ParsedInput.fold (fun isDefined path node ->
                match node with
                | SyntaxNode.SynBinding(SynBinding(headPat = SynPat.LongIdent(longDotId = SynLongIdent(id = ids)); expr = body)) when
                    List.tryLast ids |> Option.exists (startsAt declaration.Start)
                    ->
                    this.Retarget source body (node :: path)
                    true
                | _ -> isDefined)

        match tryNamedBinding source.Tree declaration with
        | ValueSome(struct (body, bodyPath)) -> this.DefineNamedResult source body bodyPath
        | ValueNone ->
            if not isDefined then
                this.LoseTrack()

    member this.DefineNamedResult (source: Source) (body: SynExpr) (bodyPath: SyntaxVisitorPath) =
        match tryLambda body bodyPath with
        | ValueSome(struct (_, result, resultPath)) -> this.Retarget source result resultPath
        | ValueNone ->
            match tryPartiallyAppliedFunction source body with
            | ValueSome(struct (callee, _)) -> this.EnqueueResult source callee
            | ValueNone -> this.LoseTrack()

    member this.ForEachUse (symbolUse: FSharpSymbolUse) (source: Source) (declaration: range) (visit: Source -> range -> unit) =
        cancellableTask {
            let! uses = SymbolHelpers.getSymbolUses symbolUse source.Document source.Check RelatedSymbolUseKind.None

            for useDocument, useRange in uses do
                if not (isDeclaration useRange declaration) then
                    useDocuments.Add useDocument.Id |> ignore
                    let! useSource = this.Load useDocument
                    visit useSource useRange
        }

    member this.ProcessValue (symbolUse: FSharpSymbolUse) (source: Source) =
        cancellableTask {
            match tryDeclarationDocument symbolUse.Symbol with
            | ValueSome(struct (declaration, document)) ->
                let! definition = this.Load document
                this.Define definition declaration
                do! this.ForEachUse symbolUse source declaration this.FlowOutOfValueUse
            | ValueNone -> ()
        }

    member this.FlowOutOfValueUse (useSource: Source) (useRange: range) =
        match
            tryRecordFieldValue useSource.Tree useRange
            |> Option.orElseWith (fun () -> tryAssignedValue useSource.Tree useRange)
        with
        | Some(value, path) -> this.Retarget useSource value path
        | None ->
            match tryUseNode useSource.Tree useRange with
            | Some(node, path) -> this.FlowOut useSource node path
            | None ->
                if not (isMemberRead useSource.Tree useRange) then
                    this.LoseTrack()

    member this.ProcessField (symbolUse: FSharpSymbolUse) (source: Source) =
        cancellableTask {
            match symbolUse.Symbol.DeclarationLocation with
            | Some declaration -> do! this.ForEachUse symbolUse source declaration this.FlowOutOfFieldUse
            | None -> this.LoseTrack()
        }

    /// A use of an anonymous record field builds a record, annotates one or reads from one.
    member this.FlowOutOfFieldUse (useSource: Source) (useRange: range) =
        match tryAnonRecordFieldValue useSource.Tree useRange with
        | Some(struct (value, record, path)) ->
            this.Retarget useSource value (SyntaxNode.SynExpr record :: path)
            this.CheckHolder useSource record path
        | None ->
            match tryAnonRecordFieldType useSource.Tree useRange with
            | Some annotation -> this.AddAnnotation useSource annotation
            | None -> this.FlowOutOfValueUse useSource useRange

    member this.ProcessHolder (symbolUse: FSharpSymbolUse) (source: Source) =
        cancellableTask {
            match symbolUse.Symbol.DeclarationLocation with
            | Some declaration ->
                do!
                    this.ForEachUse symbolUse source declaration (fun useSource useRange ->
                        if not (isMemberRead useSource.Tree useRange) then
                            this.LoseTrack())
            | None -> this.LoseTrack()
        }

    member this.ProcessResult (functionUse: FSharpSymbolUse) (source: Source) =
        cancellableTask {
            match tryDeclarationDocument functionUse.Symbol, functionUse.Symbol with
            | ValueSome(struct (declaration, document)), (:? FSharpMemberOrFunctionOrValue as mfv) ->
                let! definition = this.Load document

                // Every call of a function that only throws keeps its own tuple kind, so none of them is linked.
                if not (isGenericThrower definition declaration mfv) then
                    this.DefineResult definition declaration
                    let groups = groupCount mfv
                    do! this.ForEachUse functionUse source declaration (this.FlowOutOfResultUse groups)
            | _ -> ()
        }

    member this.FlowOutOfResultUse (groups: int) (useSource: Source) (useRange: range) =
        match tryUseNode useSource.Tree useRange with
        | Some(node, path) ->
            match tryFullApplication node path groups with
            | ValueSome(struct (application, rest)) -> this.FlowOut useSource application rest
            | ValueNone ->
                match tryForwardingBinding node path 0 with
                | ValueSome(struct (name, applied)) when applied < groups -> this.EnqueueResult useSource name
                | _ -> this.LoseTrack()
        | None -> this.LoseTrack()

    member this.ProcessParameter (functionUse: FSharpSymbolUse) (source: Source) (group: int) (index: int voption) =
        cancellableTask {
            match tryDeclarationDocument functionUse.Symbol with
            | ValueSome(struct (declaration, document)) ->
                let! definition = this.Load document

                if this.DefineParameter definition declaration group index then
                    let parameterName = tryParameterName functionUse.Symbol group index
                    do! this.ForEachUse functionUse source declaration (this.FlowOutOfParameterUse parameterName group index)
            | ValueNone -> ()
        }

    member this.DefineParameter (definition: Source) (declaration: range) (group: int) (index: int voption) =
        match tryParameterPattern definition.Tree declaration group index with
        | ValueSome(struct (SynPat.Tuple _ as parameter, parameterPath)) when not (kind.IsPat parameter parameterPath) ->
            this.LoseTrack()
            false
        | ValueSome(struct (parameter, parameterPath)) ->
            match parameter with
            | SynPat.Typed _
            | SynPat.As _ -> this.IntoPattern definition parameter parameterPath
            | _ when kind.IsPat parameter parameterPath ->
                this.AddOrFail definition (kind.PatChanges definition.Text toStruct parameter parameterPath)
            | SynPat.Named _
            | SynPat.OptionalVal _
            | SynPat.Attrib _
            | SynPat.Wild _ -> ()
            | _ -> this.LoseTrack()

            tryPatternIdent parameter |> ValueOption.iter (this.EnqueueValue definition)
            true
        | ValueNone -> this.ForwardParameter definition declaration group index

    member this.ForwardParameter (definition: Source) (declaration: range) (group: int) (index: int voption) =
        let forwarded =
            tryNamedBinding definition.Tree declaration
            |> ValueOption.bind (fun struct (body, _) -> tryPartiallyAppliedFunction definition body)

        match forwarded with
        | ValueSome(struct (callee, applied)) ->
            this.EnqueueParameter definition callee (group + applied) index
            true
        | ValueNone ->
            this.LoseTrack()
            false

    member this.FlowOutOfParameterUse
        (parameterName: string option)
        (group: int)
        (index: int voption)
        (useSource: Source)
        (useRange: range)
        =
        match tryUseNode useSource.Tree useRange with
        | Some(node, path) ->
            match tryArgumentInGroup node path group with
            | ValueSome(struct (argument, argumentPath)) ->
                match tryArgumentValue parameterName index argument argumentPath with
                | ValueSome value -> this.RetargetValue useSource value
                | ValueNone -> this.LoseTrack()
            | ValueNone ->
                match tryForwardingBinding node path 0 with
                | ValueSome(struct (name, applied)) when applied <= group -> this.EnqueueParameter useSource name (group - applied) index
                | _ -> this.LoseTrack()
        | None -> this.LoseTrack()

    member this.Seed (source: Source) (caretNode: CaretNode) =
        match caretNode with
        | CaretNode.Expr(node, path) ->
            this.AddOrFail source (kind.ExprChanges source.Text toStruct node path)
            this.FlowOut source node path
        | CaretNode.Pat(node, path) ->
            this.AddOrFail source (kind.PatChanges source.Text toStruct node path)

            for annotation in annotationsOn node path do
                this.AddAnnotation source annotation

            match tryMatchedExpression node path, tryParameterOf node path with
            | ValueSome matched, _ -> this.FromMatched source matched
            | ValueNone, ValueSome(struct (name, group, index)) -> this.EnqueueParameter source name group index
            | ValueNone, ValueNone -> this.LoseTrack()
        | CaretNode.Type(node, annotated, isWholeAnnotation) ->
            this.Add source (kind.TypeChanges source.Text toStruct isWholeAnnotation node)

            if isWholeAnnotation then
                this.SeedAnnotated source annotated
            else
                this.LoseTrack()

    member this.SeedAnnotated (source: Source) (annotated: Annotated) =
        match annotated with
        | Annotated.Pattern(SynPat.Typed(pat = inner) as pat, path) -> this.SeedTypedPattern source pat inner path
        | Annotated.Pattern _ -> this.LoseTrack()
        | Annotated.Expression(expr, path) ->
            this.Retarget source expr path
            this.FlowOut source expr path
        | Annotated.Return(SynBinding(headPat = FunctionHead name)) -> this.EnqueueResult source name
        | Annotated.Return(SynBinding(headPat = headPat)) ->
            match tryPatternIdent headPat with
            | ValueSome ident -> this.EnqueueValue source ident
            | ValueNone -> this.LoseTrack()
        | Annotated.Field(SynField(idOpt = Some ident)) -> this.EnqueueValue source ident
        | Annotated.Field _ -> this.LoseTrack()

    member this.SeedTypedPattern (source: Source) (pat: SynPat) (inner: SynPat) (path: SyntaxVisitorPath) =
        let parameter = tryParameterOf pat path

        match tryPatternIdent inner with
        | ValueSome ident -> this.EnqueueValue source ident
        | ValueNone ->
            this.IntoPattern source inner (SyntaxNode.SynPat pat :: path)

            match tryMatchedExpression pat path with
            | ValueSome matched -> this.RetargetValue source matched
            | ValueNone ->
                if parameter.IsNone then
                    this.LoseTrack()

        parameter
        |> ValueOption.iter (fun struct (name, group, index) -> this.EnqueueParameter source name group index)

    // A use the propagation cannot follow shows up as an error in the converted file. Another file is read from disk,
    // so what was lost must not be visible there.
    member _.IsSafe(converted: Solution) =
        cancellableTask {
            let changed =
                [
                    for KeyValue(documentId, documentChanges) in changes do
                        if documentChanges.Count > 0 then
                            documentId
                ]

            match changed with
            | [ documentId ] ->
                let! _, checkResults = converted.GetDocument(documentId).GetFSharpParseAndCheckResultsAsync userOpName

                if hasErrors checkResults then
                    return false
                elif not unfollowed then
                    return true
                elif useDocuments |> Seq.exists (fun useDocument -> useDocument <> documentId) then
                    return false
                elif keepsSignature sources[documentId].Check checkResults then
                    return true
                else
                    return! isSeenByNoOtherFile sources[documentId].Document
            | _ -> return not unfollowed
        }

    // Looks at the caret's file only, so it is cheap enough to decide what to offer.
    member this.CanStart(document: Document, caretNode: CaretNode) =
        cancellableTask {
            let! source = this.Load document
            this.Seed source caretNode
            return not failed
        }

    member this.Run(document: Document, caretNode: CaretNode) =
        cancellableTask {
            let! source = this.Load document
            this.Seed source caretNode

            while pending.Count > 0 && not failed do
                match pending.Dequeue() with
                | Slot.Value(symbolUse, slotSource) -> do! this.ProcessValue symbolUse slotSource
                | Slot.Field(symbolUse, slotSource) -> do! this.ProcessField symbolUse slotSource
                | Slot.Holder(symbolUse, slotSource) -> do! this.ProcessHolder symbolUse slotSource
                | Slot.Result(functionUse, slotSource) -> do! this.ProcessResult functionUse slotSource
                | Slot.Parameter(functionUse, slotSource, group, index) -> do! this.ProcessParameter functionUse slotSource group index

            let mutable result = ValueSome solution

            for KeyValue(documentId, documentChanges) in changes do
                let ordered = documentChanges |> Seq.sortBy _.Span.Start |> Seq.toArray

                let collides =
                    ordered
                    |> Array.pairwise
                    |> Array.exists (fun (first, second) -> first.Span.End > second.Span.Start)

                match result with
                | ValueSome current when not collides && not failed ->
                    result <- ValueSome(current.WithDocumentText(documentId, sources[documentId].Text.WithChanges ordered))
                | _ -> result <- ValueNone

            match result with
            | ValueSome converted when not failed ->
                let! isSafe = this.IsSafe converted
                return if isSafe then result else ValueNone
            | _ -> return ValueNone
        }

let private hasSignatureFile (document: Document) =
    let signaturePath = document.FilePath + "i"

    document.Project.Documents
    |> Seq.exists (fun d -> String.Equals(d.FilePath, signaturePath, StringComparison.OrdinalIgnoreCase))

let private isInQuotation (caretNode: CaretNode) =
    let path =
        match caretNode with
        | CaretNode.Expr(path = path)
        | CaretNode.Pat(path = path)
        | CaretNode.Type(annotated = Annotated.Pattern(path = path))
        | CaretNode.Type(annotated = Annotated.Expression(path = path)) -> path
        | CaretNode.Type _ -> []

    path
    |> List.exists (function
        | SyntaxNode.SynExpr(SynExpr.Quote _) -> true
        | _ -> false)

type private ReportFailureOperation(message: string) =
    inherit CodeActionOperation()

    override _.Title = message

    override _.Apply(_: Workspace, _: CancellationToken) =
        VsShellUtilities.ShowMessageBox(
            ServiceProvider.GlobalProvider,
            message,
            null,
            OLEMSGICON.OLEMSGICON_WARNING,
            OLEMSGBUTTON.OLEMSGBUTTON_OK,
            OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST
        )
        |> ignore

/// Searches the solution only when the action is previewed or applied.
type private ConversionAction(title: string, convert: unit -> CancellableTask<Solution voption>) =
    inherit CodeAction()

    override _.Title = title

    override _.EquivalenceKey = title

    override _.ComputeOperationsAsync(cancellationToken: CancellationToken) : Task<IEnumerable<CodeActionOperation>> =
        cancellableTask {
            let! converted = convert ()

            let operation: CodeActionOperation =
                match converted with
                | ValueSome solution -> ApplyChangesOperation solution
                | ValueNone -> ReportFailureOperation(SR.ConversionNotApplied())

            return Seq.singleton operation
        }
        |> CancellableTask.start cancellationToken

let registerConversion
    (context: CodeRefactoringContext)
    (kind: StructKind)
    (toStructTitle: unit -> string)
    (toReferenceTitle: unit -> string)
    (userOpName: string)
    =
    cancellableTask {
        let document = context.Document

        if not (document.IsFSharpSignatureFile || hasSignatureFile document) then
            let! cancellationToken = CancellableTask.getCancellationToken ()
            let! sourceText = document.GetTextAsync cancellationToken
            let! parseResults = document.GetFSharpParseResultsAsync userOpName

            let caret =
                let linePosition = sourceText.Lines.GetLinePosition context.Span.Start
                Position.mkPos (Line.fromZ linePosition.Line) linePosition.Character

            let hasCandidate =
                (tryCaretNode kind (fun _ -> false) caret parseResults.ParseTree).IsSome

            let! found =
                if hasCandidate then
                    cancellableTask {
                        let! _, checkResults = document.GetFSharpParseAndCheckResultsAsync userOpName
                        return tryCaretNode kind (callsMethod sourceText checkResults) caret parseResults.ParseTree
                    }
                else
                    CancellableTask.singleton ValueNone

            match found with
            | ValueSome caretNode when not (isInQuotation caretNode) && canChange kind sourceText caretNode ->
                let isStruct = kind.IsStruct caretNode
                // An engine collects changes, so every run takes its own.
                let newEngine () =
                    Engine(document.Project.Solution, kind, not isStruct, userOpName)

                let! canStart = newEngine().CanStart(document, caretNode)

                if canStart then
                    let title = if isStruct then toReferenceTitle () else toStructTitle ()
                    context.RegisterRefactoring(ConversionAction(title, fun () -> newEngine().Run(document, caretNode)))
            | _ -> ()
    }
