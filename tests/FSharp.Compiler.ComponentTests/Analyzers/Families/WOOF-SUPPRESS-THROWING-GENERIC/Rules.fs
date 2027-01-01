// Copyright (c) 2025 Patrick Stevens. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from Smaug123/WoofWare.FSharpAnalyzers bb09a06c936fd07e9ced75fdcedab7715615033d, WoofWare.FSharpAnalyzers/SuppressThrowingGenericAnalyzer.fs.
module SuppressThrowingGenericAnalyzer

open System.Collections.Generic
open FSharp.Analyzers

let private typeName (node: IFSharpExpr) = Types.fullName node.Type.ErasedType

let private containsSuppress (node: IFSharpExpr) =
    seq {
        yield node :> IExprNode
        yield! Typed.descendants node
    }
    |> Seq.exists (function
        | :? IFSharpExprConst as literal ->
            typeName literal = Some "System.Threading.Tasks.ConfigureAwaitOptions"
            && literal.Value.TryInt32 |> Option.exists (fun value -> value &&& 2 <> 0)
        | _ -> false)

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "WOOF-SUPPRESS-THROWING-GENERIC" {
                onTyped (fun (c: Context<IFSharpImplementationFileContents>) ->
                    let bindings = HashSet<IFSharpMemberOrFunctionOrValue>()

                    for node in Typed.descendants c.Node do
                        match node with
                        | :? IFSharpExprLet as binding ->
                            let symbol, rhs = binding.Binding

                            if containsSuppress rhs then
                                bindings.Add symbol |> ignore
                        | :? IFSharpExprLetRec as recursive ->
                            for symbol, rhs in recursive.Bindings do
                                if containsSuppress rhs then
                                    bindings.Add symbol |> ignore
                        | :? IFSharpExprCall as call when
                            call.Member.DisplayName = "ConfigureAwait"
                            && (call.Object |> Option.bind typeName) = Some "System.Threading.Tasks.Task`1"
                            && (call.Args
                                |> List.exists (fun arg ->
                                    containsSuppress arg
                                    || (match arg with
                                        | :? IFSharpExprValue as value -> bindings.Contains value.Value
                                        | _ -> false)))
                            ->
                            Diagnostic.create
                                node.Span
                                ("ConfigureAwaitOptions.SuppressThrowing is not supported with Task<TResult> as it may lead to "
                                 + "returning an invalid TResult. Cast to non-generic Task before calling ConfigureAwait: "
                                 + "(t :> Task).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing)")
                            |> c.Emit
                        | _ -> ())
            }
        ]
