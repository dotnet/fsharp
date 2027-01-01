// Copyright (c) immersus-machina. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from immersus-machina/string-thing 32b5ede1026e299057a9d105d7036a03141fe399, fsharp/src/StringThing.FSharp.Analyzers.Core/AnalyzerCore.fs and fsharp/src/StringThing.FSharp.Sqlite.Analyzers/SupportedParameterTypeAnalyzer.fs.
module SupportedParameterTypeAnalyzer

open System
open System.Collections.Generic
open FSharp.Analyzers

let private wrappers =
    set [ "StringThing.FSharp.SqlStatement`1"; "StringThing.FSharp.SqlFragment`1" ]

let private scalars =
    set
        [
            "System.Boolean"
            "System.Int32"
            "System.Int64"
            "System.Double"
            "System.String"
            "System.Guid"
            "System.DateTime"
            "System.Object"
        ]

let private targets =
    set
        [
            "QueryStringSingle"
            "QueryStringSingleOrDefault"
            "QueryString"
            "ExecuteString"
            "ExecuteStringScalar"
        ]

let rec private strip (ty: IFSharpType) =
    if ty.IsAbbreviation then
        ty.TryAbbreviatedType |> Option.map strip |> Option.defaultValue ty
    else
        ty

let rec private supported ty =
    let ty = strip ty
    let arguments = defaultArg ty.TryGenericArguments []

    let byteArray =
        (ty.TryTypeDefinition |> Option.exists _.IsArrayType)
        && (match arguments with
            | [ element ] -> Types.fullName element = Some "System.Byte"
            | _ -> false)

    if byteArray then
        true
    elif Types.fullName ty = Some "Microsoft.FSharp.Core.FSharpOption`1" then
        match arguments with
        | [ element ] -> supported element
        | _ -> false
    else
        Types.fullName ty
        |> Option.exists (fun name -> scalars.Contains name || wrappers.Contains name)

let private memberName (node: IFSharpExpr) =
    match node with
    | :? IFSharpExprCall as call ->
        call.Member.DeclaringEntity
        |> Option.bind _.TryFullName
        |> Option.map (fun entity -> entity, call.Member.LogicalName)
    | _ -> None

let rec private functionReference (node: ISynExpr) =
    match node with
    | :? ISynExprApp as application -> functionReference application.FuncExpr
    | :? ISynExprTypeApp as application -> functionReference application.Expr
    | _ -> node

let private chain node =
    match functionReference node with
    | :? ISynExprIdent as identifier -> Some(identifier.Ident.Text.Split '.' |> Array.toList)
    | :? ISynExprDotGet as identifier -> Some(identifier.LongDotId.Text.Split '.' |> Array.toList)
    | :? ISynExprLongIdent as identifier -> Some(identifier.LongDotId.Text.Split '.' |> Array.toList)
    | _ -> None

let rec private finalType ty =
    let ty = strip ty

    if ty.IsFunctionType then
        defaultArg ty.TryGenericArguments [] |> List.last |> finalType
    else
        ty

let private provenance (c: Context<IFSharpFile>) =
    let nodes = Syntax.descendants c.Node.Syntax |> Seq.toList

    let lookup (node: ISyntaxNode) =
        c.Node.SymbolUses
        |> List.tryPick (fun usage ->
            if usage.Span.FileName = node.Span.FileName && (usage.Span.EndLine, usage.Span.EndColumn) = (node.Span.EndLine, node.Span.EndColumn) then
                match usage.Symbol with
                | :? IFSharpMemberOrFunctionOrValue as symbol -> symbol.TryFullType
                | _ -> None
            else
                None)
        |> Option.exists (fun ty -> Types.fullName (finalType ty) |> Option.exists wrappers.Contains)

    let rec patternName (node: ISynPat) =
        match node with
        | :? ISynPatNamed as pattern -> Some pattern.Ident.Text
        | :? ISynPatTyped as pattern -> patternName pattern.Pat
        | :? ISynPatParen as pattern -> patternName pattern.Pat
        | :? ISynPatLongIdent as pattern -> Some pattern.LongDotId.Text
        | _ -> None

    let bindings =
        nodes
        |> List.choose (function
            | :? ISynBinding as binding -> patternName binding.HeadPat |> Option.map (fun name -> name, binding.Expr)
            | _ -> None)
        |> List.groupBy (fun (name, node) -> Syntax.tryParent<ISynModuleDeclNestedModule> node |> Option.map _.Span, name)
        |> List.map (fun (name, values) -> name, List.map snd values)
        |> Map.ofList

    let rec blessed (visited: HashSet<string>) (node: ISynExpr) =
        let scope = Syntax.tryParent<ISynModuleDeclNestedModule> node |> Option.map _.Span
        let reference name =
            match Map.tryFind (scope, name) bindings with
            | Some values when visited.Add name -> values |> List.exists (blessed visited)
            | Some _ -> false
            | None -> lookup node

        match node with
        | :? ISynExprInterpolatedString -> true
        | :? ISynExprParen as parenthesized -> blessed visited parenthesized.Expr
        | :? ISynExprTyped as annotated -> blessed visited annotated.Expr
        | :? ISynExprIfThenElse as conditional ->
            blessed visited conditional.ThenExpr
            && (conditional.ElseExpr |> Option.exists (blessed visited))
        | :? ISynExprMatch as matching ->
            matching.Clauses
            |> List.forall (fun clause -> blessed visited clause.ResultExpr)
        | :? ISynExprSequential as sequential -> blessed visited sequential.Expr2
        | :? ISynExprLetOrUse as binding -> blessed visited binding.Item.Body
        | :? ISynExprApp as application ->
            match chain node with
            | Some [ "Sqlite"; method ] when method = "statement" || method = "fragment" -> blessed visited application.ArgExpr
            | Some [ method ] when method = "statement" || method = "fragment" -> blessed visited application.ArgExpr
            | Some _ -> lookup (functionReference node)
            | None -> false
        | :? ISynExprIdent as identifier -> reference identifier.Ident.Text
        | :? ISynExprLongIdent ->
            match chain node with
            | Some [ name ] when bindings.ContainsKey(scope, name) -> reference name
            | _ -> lookup node
        | :? ISynExprDotGet -> lookup node
        | _ -> false

    for node in nodes do
        match node with
        | :? ISynExprApp as application when
            (chain application |> Option.bind List.tryLast |> Option.exists targets.Contains)
            && not (
                node.Parent
                |> Option.exists (function
                    | :? ISynExprApp as parent -> System.Object.Equals(parent.FuncExpr, node)
                    | _ -> false)
            )
            ->
            let argument = application.ArgExpr

            if not (blessed (HashSet(StringComparer.Ordinal)) argument) then
                Diagnostic.create
                    argument.Span
                    "This argument's provenance can't be verified. The analyzer can only check `$\"...\"` it can see. Use an inline `$\"...\"`, a local binding whose right-hand side traces to one, or a value typed as SqlStatement / SqlFragment (built via Sqlite.statement / Sqlite.fragment)."
                |> Diagnostic.withSeverity Severity.Error
                |> c.Emit
        | _ -> ()

[<AnalyzerExport>]
let register () =
    analyzer
        [
            for id in [ "ST-FS-001"; "ST-FS-002" ] do
                rule id {
                    severity Severity.Error

                    onTyped (fun (c: Context<IFSharpExprCall>) ->
                        if memberName c.Node = Some("System.Runtime.CompilerServices.FormattableStringFactory", "Create") then
                            match c.Node.Args with
                            | _ :: (:? IFSharpExprNewArray as array) :: _ ->
                                for boxed in array.Args do
                                    let inner =
                                        match boxed with
                                        | :? IFSharpExprCoerce as conversion -> conversion.Expr
                                        | :? IFSharpExprCall as call when memberName call = Some("Microsoft.FSharp.Core.Operators", "box") ->
                                            List.tryHead call.Args |> Option.defaultValue boxed
                                        | _ -> boxed

                                    let ty = inner.Type

                                    if not (supported ty) then
                                        let formattable = Types.fullName ty = Some "System.FormattableString"

                                        let inlineFormattable =
                                            memberName inner
                                            |> Option.exists (fun (entity, method) ->
                                                entity = "System.Runtime.CompilerServices.FormattableStringFactory"
                                                && method = "Create"
                                                || wrappers.Contains entity && method = "op_Implicit")

                                        if formattable && not inlineFormattable && id = "ST-FS-002" then
                                            Diagnostic.create
                                                inner.Span
                                                "A FormattableString hole must be either an inline `$\"...\"` or a value of type SqlFragment (built via Sqlite.fragment). Raw FormattableString values cannot be spliced."
                                            |> Diagnostic.withSeverity Severity.Error
                                            |> c.Emit
                                        elif not formattable && id = "ST-FS-001" then
                                            let name = Types.fullName ty |> Option.defaultValue (strip ty).DisplayName

                                            Diagnostic.create
                                                inner.Span
                                                $"Unsupported StringThing parameter type: '{name}'. Use Sqlite.unsafe for raw SQL, Sqlite.inList for IN clauses, or Sqlite.fragment to compose another SQL fragment."
                                            |> Diagnostic.withSeverity Severity.Error
                                            |> c.Emit
                            | _ -> ())
                }
            rule "ST-FS-003" {
                severity Severity.Error
                onTyped provenance
            }
        ]
