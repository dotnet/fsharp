// Copyright (c) G-Research. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from G-Research/fsharp-analyzers 7ab2d8906209560ed96808a27e57f41fe05000fa, src/FSharp.Analyzers/DisposedBeforeAsyncRunAnalyzer.fs.
module DisposedBeforeAsyncRunAnalyzer

open System
open FSharp.Analyzers

let rec private workflowInBody (node: ISynExpr) =
    match node with
    | :? ISynExprApp as application ->
        match application.FuncExpr with
        | :? ISynExprIdent as identifier -> identifier.Ident.Text = "async" || identifier.Ident.Text = "task"
        | _ -> false
    | :? ISynExprLetOrUse as binding -> workflowInBody binding.Item.Body
    | :? ISynExprSequential as sequential -> workflowInBody sequential.Expr2
    | :? ISynExprIfThenElse as conditional ->
        workflowInBody conditional.ThenExpr
        || (conditional.ElseExpr |> Option.exists workflowInBody)
    | :? ISynExprTryFinally as guarded -> workflowInBody guarded.TryExpr
    | :? ISynExprTryWith as guarded -> workflowInBody guarded.TryExpr
    | :? ISynExprMatch as matching -> matching.Clauses |> List.exists (fun clause -> workflowInBody clause.ResultExpr)
    | _ -> false

let private workflow (symbol: IFSharpMemberOrFunctionOrValue) =
    if not symbol.IsFunction then
        None
    else
        symbol.FullTypeSafe
        |> Option.bind (fun ty -> defaultArg ty.TryGenericArguments [] |> List.tryLast)
        |> Option.bind _.TryTypeDefinition
        |> Option.bind _.TryFullName
        |> Option.bind (fun name ->
            if name.StartsWith("Microsoft.FSharp.Control.FSharpAsync", StringComparison.Ordinal) then
                Some "async"
            elif name.StartsWith("System.Threading.Tasks.Task", StringComparison.Ordinal) then
                Some "task"
            else
                None)

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "GRA-DISPBEFOREASYNC-001" {
                onTyped (fun (c: Context<IFSharpFile>) ->
                    let usages = c.Node.SymbolUses

                    let bindingWorkflow (binding: ISynBinding) =
                        (match binding.HeadPat with
                         | :? ISynPatNamed as pattern -> Some pattern.Ident.Span
                         | :? ISynPatLongIdent as pattern -> Some pattern.LongDotId.Span
                         | _ -> None)
                        |> Option.bind (fun span ->
                            usages
                            |> List.tryPick (fun usage ->
                                if (usage.Span.EndLine, usage.Span.EndColumn) = (span.EndLine, span.EndColumn) then
                                    match usage.Symbol with
                                    | :? IFSharpMemberOrFunctionOrValue as symbol -> workflow symbol
                                    | _ -> None
                                else
                                    None))

                    let syntax = c.Node.Syntax

                    let comments =
                        match syntax with
                        | :? IParsedInputImplFile as input -> input.Item.CodeComments
                        | _ -> []

                    for node in Syntax.descendantsOfType<ISynExprLetOrUse> syntax do
                        if (Syntax.tryParent<ISynExprComputationExpr> node).IsNone then
                            let bindingGroup = node.Item

                            if workflowInBody bindingGroup.Body then
                                match bindingGroup.Bindings with
                                | [ binding ] when
                                    binding.LeadingKeyword.SourceText.StartsWith("use", StringComparison.Ordinal)
                                    && not (
                                        comments
                                        |> List.exists (fun comment ->
                                            comment.Span.StartLine = binding.Span.StartLine - 1
                                            && comment.SourceText.StartsWith("//", StringComparison.Ordinal)
                                            && comment.SourceText.Contains(
                                                "disposed before returned workflow runs",
                                                StringComparison.OrdinalIgnoreCase
                                            ))
                                    )
                                    ->
                                    Syntax.ancestors node
                                    |> Seq.tryPick (function
                                        | :? ISynBinding as parent -> bindingWorkflow parent
                                        | _ -> None)
                                    |> Option.iter (fun name ->
                                        Diagnostic.create binding.Span $"Object is disposed before returned {name} is run"
                                        |> c.Emit)
                                | _ -> ())
            }
        ]
