// Copyright (c) 2025 Patrick Stevens. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from Smaug123/WoofWare.FSharpAnalyzers bb09a06c936fd07e9ced75fdcedab7715615033d, WoofWare.FSharpAnalyzers/ReturnBangOnlyAnalyzer.fs.
module ReturnBangOnlyAnalyzer

open System
open FSharp.Analyzers

let private builderMethod (node: IFSharpExprCall) =
    node.Member.TryApparentEnclosingEntity
    |> Option.bind _.TryFullName
    |> Option.filter (fun name ->
        name = "Microsoft.FSharp.Control.TaskBuilderBase"
        || [
            "TaskBuilder"
            "BackgroundTaskBuilder"
            "ValueTaskBuilder"
            "AsyncBuilder"
            "OptionBuilder"
            "ResultBuilder"
            "ListBuilder"
            "ArrayBuilder"
           ]
           |> List.exists (fun suffix -> name.EndsWith(suffix, StringComparison.Ordinal)))
    |> Option.map (fun _ -> node.Member.DisplayName)

let private onlyReturnFrom body =
    let mutable found, other = false, false

    Typed.visit
        (fun node ->
            match node with
            | :? IFSharpExprCall as call ->
                match builderMethod call with
                | Some "ReturnFrom" when call.Object.IsSome ->
                    found <- true
                    false
                | Some("Bind" | "Combine" | "Zero" | "TryWith" | "TryFinally" | "For" | "While" | "Using" | "Return") when
                    call.Object.IsSome
                    ->
                    other <- true
                    false
                | _ -> not other
            | :? IFSharpExprLet
            | :? IFSharpExprIfThenElse
            | :? IFSharpExprDecisionTree
            | :? IFSharpExprDecisionTreeSuccess
            | :? IFSharpExprSequential ->
                other <- true
                false
            | _ -> not other)
        ignore
        body

    found && not other

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "WOOF-RETURN-BANG-ONLY" {
                severity Severity.Info

                onTyped (fun (c: Context<IFSharpImplementationFileContents>) ->
                    let nodes = Typed.descendantsOfType<IFSharpExprCall> c.Node |> Seq.toList

                    let control =
                        nodes
                        |> List.filter (fun node ->
                            builderMethod node
                            |> Option.exists (fun name ->
                                List.contains name [ "TryWith"; "TryFinally"; "For"; "While"; "Using"; "Combine"; "Bind" ]))

                    for node in nodes do
                        if builderMethod node = Some "Delay" then
                            match node.Args with
                            | [ (:? IFSharpExprLambda as lambda) ] when onlyReturnFrom lambda.Body ->
                                if
                                    control
                                    |> List.exists (fun parent ->
                                        (parent.Span.StartLine, parent.Span.StartColumn)
                                        <= (node.Span.StartLine, node.Span.StartColumn)
                                        && (parent.Span.EndLine, parent.Span.EndColumn)
                                           >= (node.Span.EndLine, node.Span.EndColumn))
                                    |> not
                                then
                                    Diagnostic.create
                                        node.Span
                                        ("Computation expression consists only of 'return!'. "
                                         + "This is likely unnecessary indirection - consider using the inner value directly. "
                                         + "While this can introduce laziness through the builder's Delay method, "
                                         + "this is usually a code smell and the computation expression can be removed.")
                                    |> Diagnostic.withSeverity Severity.Info
                                    |> c.Emit
                            | _ -> ())
            }
        ]
