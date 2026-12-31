// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module internal FSharp.Compiler.AnalyzerArguments

open System
open FSharp.Analyzers

let private identifier (expression: ISynExpr) =
    match expression with
    | SynExpr.Ident node -> Some node.Ident.Text
    | SynExpr.LongIdent node -> Some node.LongDotId.Text
    | _ -> None

let rec private application expression arguments =
    match expression with
    | SynExpr.App node when not node.IsInfix -> application node.FuncExpr (node.ArgExpr :: arguments)
    | _ -> expression, arguments

let private unpack tupled expression =
    let expression =
        match expression with
        | SynExpr.Paren node -> node.Expr
        | _ -> expression

    match expression with
    | SynExpr.Const node when (node.Constant :? ISynConstUnit) -> []
    | SynExpr.Tuple node when tupled -> node.Exprs
    | _ -> [ expression ]

let private named expression =
    match expression with
    | SynExpr.App outer ->
        match outer.FuncExpr with
        | SynExpr.App inner when inner.IsInfix && identifier inner.FuncExpr = Some "op_Equality" ->
            identifier inner.ArgExpr |> Option.map (fun name -> name, outer.ArgExpr)
        | _ -> None
    | _ -> None

let create (memberValue: IFSharpMemberOrFunctionOrValue) (arguments: IFSharpExpr list) (syntax: ISyntaxNode option) span instanceCall =
    let groups = memberValue.CurriedParameterGroups
    let parameters = groups |> List.concat |> List.toArray

    let assignments: struct (ISynExpr * bool) option[] =
        Array.create parameters.Length None

    let source =
        match syntax with
        | Some(:? ISynExprNew as expression) -> Some(expression :> ISynExpr, [ expression.Expr ])
        | Some(:? ISynExprObjExpr as expression) ->
            Some(
                expression :> ISynExpr,
                expression.ArgOptions
                |> Option.map (fst >> List.singleton)
                |> Option.defaultValue []
            )
        | Some(:? ISynExpr as expression) ->
            let callee, arguments = application expression []

            match callee with
            | SynExpr.App _ -> None
            | _ -> Some(callee, arguments)
        | _ -> None

    let receiver =
        not instanceCall
        && not arguments.IsEmpty
        && parameters.Length > 0
        && (source
            |> Option.exists (fun (callee, _) -> AnalyzerSyntaxLinks.contains callee.Span arguments.Head.Span))
        && (memberValue.IsExtensionMember
            || (memberValue.Attributes
                |> List.exists (fun attribute ->
                    attribute.AttributeType.TryFullName = Some "System.Runtime.CompilerServices.ExtensionAttribute")))

    if receiver then
        arguments.Head.Syntax
        |> Option.iter (fun expression ->
            match expression with
            | :? ISynExpr as expression -> assignments[0] <- Some(struct (expression, false))
            | _ -> ())

    let sourceArguments =
        match source with
        | None -> []
        | Some(_, sourceGroups) ->
            sourceGroups
            |> List.mapi (fun index expression ->
                let expected = groups |> List.tryItem index |> Option.defaultValue []

                let expected =
                    if receiver && index = 0 then
                        expected |> List.skip 1
                    else
                        expected

                unpack (expected.Length > 1 || (expected |> List.exists _.IsParamArrayArg)) expression)
            |> List.concat

    let positional = ResizeArray<ISynExpr>()

    for expression in sourceArguments do
        match named expression with
        | Some(name, value) ->
            parameters
            |> Array.tryFindIndex (fun parameter -> parameter.Name = Some name)
            |> Option.iter (fun index -> assignments[index] <- Some(struct (value, true)))
        | None -> positional.Add expression

    let mutable next = if receiver then 1 else 0

    for expression in positional do
        while next < assignments.Length && assignments[next].IsSome do
            next <- next + 1

        if next < assignments.Length then
            assignments[next] <- Some(struct (expression, false))

            if not parameters[next].IsParamArrayArg then
                next <- next + 1

    arguments
    |> List.mapi (fun index expression ->
        let struct (parameter, assigned) =
            if index < parameters.Length then
                struct (Some parameters[index], assignments[index])
            else
                struct (None, None)

        let kind =
            match parameter, assigned with
            | Some parameter, _ when parameter.IsParamArrayArg ->
                match expression with
                | :? IFSharpExprNewArray ->
                    match assigned with
                    | Some(struct (syntax, _)) when syntax.Span = expression.Span -> ArgumentKind.Explicit
                    | None ->
                        match expression.Syntax with
                        | Some(:? ISynExprArrayOrList)
                        | Some(:? ISynExprArrayOrListComputed) -> ArgumentKind.Explicit
                        | _ -> ArgumentKind.ParamArray
                    | _ -> ArgumentKind.ParamArray
                | _ -> ArgumentKind.Explicit
            | Some parameter, None when parameter.IsOptionalArg && expression.Span = span -> ArgumentKind.DefaultValue
            | _ -> ArgumentKind.Explicit

        {
            Expression = expression
            Parameter = parameter
            Kind = kind
            IsNamed = assigned |> Option.exists (fun struct (_, named) -> named)
            IsExtensionReceiver = receiver && index = 0
        })
