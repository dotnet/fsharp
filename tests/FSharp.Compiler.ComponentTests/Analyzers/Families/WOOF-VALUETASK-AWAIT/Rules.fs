// Copyright (c) 2025 Patrick Stevens. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from Smaug123/WoofWare.FSharpAnalyzers bb09a06c936fd07e9ced75fdcedab7715615033d, WoofWare.FSharpAnalyzers/ValueTaskAwaitAnalyzer.fs.
module ValueTaskAwaitAnalyzer

open System
open System.Collections.Generic
open FSharp.Analyzers

let private valueTask (ty: IFSharpType) =
    ty.TryTypeDefinition
    |> Option.bind _.TryFullName
    |> Option.exists (fun name ->
        name = "System.Threading.Tasks.ValueTask"
        || name = "System.Threading.Tasks.ValueTask`1")

let private builderMethod (node: IFSharpExprCall) =
    node.Member.TryApparentEnclosingEntity
    |> Option.bind _.TryFullName
    |> Option.filter (fun name ->
        name = "Microsoft.FSharp.Control.TaskBuilderBase"
        || [ "TaskBuilder"; "BackgroundTaskBuilder"; "ValueTaskBuilder"; "AsyncBuilder" ]
           |> List.exists (fun suffix -> name.EndsWith(suffix, StringComparison.Ordinal)))
    |> Option.map (fun _ -> node.Member.DisplayName)

let rec private awaitedVariable (node: IFSharpExpr) =
    match node with
    | :? IFSharpExprCoerce as conversion -> awaitedVariable conversion.Expr
    | :? IFSharpExprValue as value when value.Value.TryFullType |> Option.exists valueTask -> Some value.Value
    | _ -> None

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "WOOF-VALUETASK-AWAIT" {
                onTyped (fun (c: Context<IFSharpImplementationFileContents>) ->
                    let nodes = Typed.descendantsOfType<IFSharpExprCall> c.Node |> Seq.toList
                    let loops = Dictionary<IExprNode, HashSet<IFSharpMemberOrFunctionOrValue>>()

                    for node in nodes do
                        if builderMethod node |> Option.exists (fun name -> name = "For" || name = "While") then
                            let bindings = HashSet<IFSharpMemberOrFunctionOrValue>()

                            for arg in node.Args do
                                for child in
                                    seq {
                                        yield arg :> IExprNode
                                        yield! Typed.descendants arg
                                    } do
                                    match child with
                                    | :? IFSharpExprLet as binding ->
                                        let symbol, _ = binding.Binding

                                        if symbol.TryFullType |> Option.exists valueTask then
                                            bindings.Add symbol |> ignore
                                    | _ -> ()

                            loops.Add(node, bindings)

                    let awaits =
                        Dictionary<IFSharpMemberOrFunctionOrValue, ResizeArray<SourceSpan * bool>>()

                    for node in nodes do
                        if
                            builderMethod node
                            |> Option.exists (fun name -> name = "Bind" || name = "ReturnFrom")
                        then
                            node.Args
                            |> List.tryHead
                            |> Option.bind awaitedVariable
                            |> Option.iter (fun symbol ->
                                let loop = Typed.ancestors node |> Seq.tryFind loops.ContainsKey
                                let inLoop = loop |> Option.exists (fun loop -> not (loops[loop].Contains symbol))

                                if not (awaits.ContainsKey symbol) then
                                    awaits.Add(symbol, ResizeArray())

                                awaits[symbol].Add(node.Span, inLoop))

                    for KeyValue(symbol, sites) in awaits do
                        let loopSites = sites |> Seq.filter snd |> Seq.map fst |> Seq.toList

                        if not loopSites.IsEmpty || sites.Count > 1 then
                            let span, detail =
                                if loopSites.IsEmpty then
                                    let span = fst sites[sites.Count - 1]
                                    span, $"multiple times at line {span.StartLine}"
                                else
                                    let lines =
                                        loopSites |> Seq.map _.StartLine |> Seq.distinct |> Seq.sort |> Seq.toList

                                    let label = if lines.Length = 1 then "line" else "lines"
                                    let text = lines |> List.map string |> String.concat ", "
                                    fst sites[0], $"inside a loop at {label} {text}"

                            let name = symbol.DisplayName

                            Diagnostic.create
                                span
                                ($"ValueTask '{name}' is awaited {detail}. "
                                 + "ValueTask should only be awaited once as subsequent awaits produce undefined behavior. "
                                 + "Consider using Task instead or restructure to await only once.")
                            |> c.Emit)
            }
        ]
