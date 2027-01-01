// Copyright (c) 2025 Patrick Stevens. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from Smaug123/WoofWare.FSharpAnalyzers bb09a06c936fd07e9ced75fdcedab7715615033d, WoofWare.FSharpAnalyzers/EarlyReturnAnalyzer.fs.
module EarlyReturnAnalyzer

open System
open System.Collections.Generic
open FSharp.Analyzers

let private builderName name =
    name = "Microsoft.FSharp.Control.TaskBuilderBase"
    || [ "TaskBuilder"; "BackgroundTaskBuilder"; "ValueTaskBuilder"; "AsyncBuilder" ]
       |> List.exists (fun suffix -> name.EndsWith(suffix, StringComparison.Ordinal))

let private nonTrivial (node: IFSharpExpr) =
    match node with
    | :? IFSharpExprCall as call when call.Object.IsSome ->
        if call.Member.CompiledName = "Zero" then
            false
        elif call.Member.CompiledName = "Delay" then
            match call.Args with
            | [ (:? IFSharpExprLambda as lambda) ] ->
                match lambda.Body with
                | :? IFSharpExprCall as body -> body.Member.CompiledName <> "Zero" || body.Object.IsNone
                | _ -> true
            | _ -> true
        else
            true
    | _ -> true

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "WOOF-EARLY-RETURN" {
                onTyped (fun (c: Context<IFSharpImplementationFileContents>) ->
                    let violations = HashSet<SourceSpan>()

                    for node in Typed.descendantsOfType<IFSharpExprCall> c.Node do
                        let body =
                            match node.Member.CompiledName, node.Args with
                            | "Combine", [ first; second ] when nonTrivial second -> Some first
                            | "TryFinally", [ body; _ ] -> Some body
                            | ("While" | "For"), [ _; body ] -> Some body
                            | _ -> None

                        let isBuilder =
                            node.Object
                            |> Option.bind _.Type.TryTypeDefinition
                            |> Option.bind _.TryFullName
                            |> Option.exists builderName

                        if isBuilder then
                            body
                            |> Option.iter (fun body ->
                                Typed.visit
                                    (fun current ->
                                        let isReturn =
                                            match current with
                                            | :? IFSharpExprCall as call ->
                                                List.contains call.Member.CompiledName [ "Return"; "ReturnFrom" ]
                                                && call.Object.IsSome
                                                && (call.Member.TryApparentEnclosingEntity
                                                    |> Option.bind _.TryFullName
                                                    |> Option.exists builderName)
                                            | _ -> false

                                        if isReturn then
                                            let span =
                                                if current.Span.StartLine = current.Span.EndLine then
                                                    current.Span
                                                else
                                                    let call = current :?> IFSharpExprCall

                                                    match call.Args with
                                                    | first :: rest ->
                                                        let last = List.tryLast rest |> Option.defaultValue first

                                                        { first.Span with
                                                            EndLine = last.Span.EndLine
                                                            EndColumn = last.Span.EndColumn
                                                        }
                                                    | [] -> current.Span

                                            violations.Add span |> ignore

                                        not isReturn)
                                    ignore
                                    body)

                    for span in violations |> Seq.sortBy (fun span -> span.StartLine, span.StartColumn) do
                        Diagnostic.create
                            span
                            ("Early return in computation expression: 'return' does not cause early exit. "
                             + "Code after this control flow will still execute. "
                             + "Consider restructuring to use if-then-else or match expressions that cover all cases.")
                        |> c.Emit)
            }
        ]
