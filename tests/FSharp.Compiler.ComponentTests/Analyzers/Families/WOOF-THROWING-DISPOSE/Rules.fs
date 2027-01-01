// Copyright (c) 2025 Patrick Stevens. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from Smaug123/WoofWare.FSharpAnalyzers bb09a06c936fd07e9ced75fdcedab7715615033d, WoofWare.FSharpAnalyzers/ThrowingInDisposeAnalyzer.fs.
module ThrowingInDisposeAnalyzer

open FSharp.Analyzers

let private disposeMember (symbol: IFSharpMemberOrFunctionOrValue) =
    let disposable (entity: IFSharpEntity) =
        entity.AllInterfaces
        |> List.exists (fun ty -> Types.fullName ty = Some "System.IDisposable")

    let booleanParameter =
        match symbol.CurriedParameterGroups with
        | [ [ parameter ] ] -> Types.fullName parameter.Type = Some "System.Boolean"
        | _ -> false

    (symbol.CompiledName = "Dispose"
     || symbol.CompiledName = "System.IDisposable.Dispose")
    && (booleanParameter
        || symbol.DeclaringEntity |> Option.exists disposable
        || symbol.ImplementedAbstractSignatures
           |> List.exists (fun signature -> Types.fullName signature.DeclaringType = Some "System.IDisposable"))

let private throwCalls emit body =
    let rec walk body =
        Typed.visit
            (fun node ->
                match node with
                | :? IFSharpExprTryWith as handled ->
                    walk handled.Catch
                    false
                | :? IFSharpExprCall as call ->
                    let name = call.Member.TryFullName

                    let functionName =
                        name
                        |> Option.bind (fun name ->
                            [
                                "raise"
                                "reraise"
                                "failwith"
                                "failwithf"
                                "invalidOp"
                                "invalidArg"
                                "nullArg"
                            ]
                            |> List.tryFind (fun fn ->
                                name = "Microsoft.FSharp.Core.Operators." + fn
                                || fn = "failwithf"
                                   && name = "Microsoft.FSharp.Core.ExtraTopLevelOperators.failwithf"))

                    functionName |> Option.iter (fun fn -> emit node.Span fn)

                    true
                | _ -> true)
            ignore
            body

    walk body

let private objects emit (body: IFSharpExpr) =
    for node in Typed.descendantsOfType<IFSharpObjectExprOverride> body do
        let signature = node.Signature

        if
            Types.fullName signature.DeclaringType = Some "System.IDisposable"
            && (signature.Name = "Dispose" || signature.Name = "System.IDisposable.Dispose")
        then
            throwCalls emit node.Body

[<AnalyzerExport>]
let register () =
    let inspect (c: Context<IExprNode>) =
        let emit span name =
            Diagnostic.create
                span
                ($"Throwing exception with '{name}' in Dispose method is an anti-pattern. "
                 + "Exceptions thrown from Dispose can cause issues in 'using' blocks, finalizers, and disposal chains. "
                 + "Consider catching and logging the exception instead of rethrowing it.")
            |> c.Emit

        match c.Node with
        | :? IFSharpImplementationFileDeclarationMemberOrFunctionOrValue as declaration ->
            let walk =
                if disposeMember declaration.Value then
                    throwCalls emit
                else
                    objects emit

            walk declaration.Body
        | :? IFSharpImplementationFileDeclarationInitAction as initialization -> objects emit initialization.Action
        | _ -> ()

    analyzer
        [
            rule "WOOF-THROWING-DISPOSE" {
                onTypedKinds [ ExprKind.FSharpImplementationFileDeclarationMemberOrFunctionOrValue ] inspect
                onTypedKinds [ ExprKind.FSharpImplementationFileDeclarationInitAction ] inspect
            }
        ]
