// Copyright (c) 2025 Patrick Stevens. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from Smaug123/WoofWare.FSharpAnalyzers bb09a06c936fd07e9ced75fdcedab7715615033d, WoofWare.FSharpAnalyzers/StreamReadAnalyzer.fs.
module StreamReadAnalyzer

open System
open FSharp.Analyzers

let private ignoredFunction (node: IFSharpExpr) =
    match node with
    | :? IFSharpExprValue as value -> value.Value.TryFullName = Some "Microsoft.FSharp.Core.Operators.ignore"
    | :? IFSharpExprCall as call -> call.Member.TryFullName = Some "Microsoft.FSharp.Core.Operators.ignore"
    | :? IFSharpExprLambda as lambda ->
        match lambda.Body with
        | :? IFSharpExprCall as call -> call.Member.TryFullName = Some "Microsoft.FSharp.Core.Operators.ignore"
        | _ -> false
    | _ -> false

let private unused (symbol: IFSharpMemberOrFunctionOrValue) (body: IFSharpExpr) =
    seq {
        yield body :> IExprNode
        yield! Typed.descendants body
    }
    |> Seq.exists (function
        | :? IFSharpExprValue as value -> value.Value = symbol
        | _ -> false)
    |> not

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "WOOF-STREAM-READ" {
                onTyped (fun (c: Context<IFSharpExpr>) ->
                    let read =
                        match c.Node with
                        | :? IFSharpExprCall as call ->
                            match call.Args with
                            | [ read; continuation ] when call.Member.CompiledName = "op_PipeRight" && ignoredFunction continuation ->
                                Some read
                            | [ read ] when ignoredFunction call -> Some read
                            | [ read; (:? IFSharpExprLambda as continuation) ] when
                                (call.Member.DisplayName = "Bind"
                                 || call.Member.CompiledName = "Bind"
                                 || call.Member.CompiledName.EndsWith(".Bind", StringComparison.Ordinal))
                                && unused continuation.Parameter continuation.Body
                                ->
                                Some read
                            | _ -> None
                        | :? IFSharpExprLet as binding ->
                            let variable, rhs = binding.Binding
                            if unused variable binding.Body then Some rhs else None
                        | :? IFSharpExprSequential as sequential -> Some sequential.First
                        | _ -> None

                    read
                    |> Option.iter (fun read ->
                        match read with
                        | :? IFSharpExprCall as call when
                            List.contains
                                (defaultArg call.Member.TryFullName "")
                                [ "System.IO.Stream.Read"; "System.IO.Stream.ReadAsync" ]
                            ->
                            let methodName = call.Member.DisplayName

                            Diagnostic.create
                                read.Span
                                ($"Call to '{methodName}' without checking the return value. "
                                 + $"'{methodName}' may return fewer bytes than requested. "
                                 + "Always check the return value to ensure all data was read.")
                            |> c.Emit
                        | _ -> ()))
            }
        ]
