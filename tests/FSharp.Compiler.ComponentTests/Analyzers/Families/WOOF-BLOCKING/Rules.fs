// Copyright (c) 2025 Patrick Stevens. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from Smaug123/WoofWare.FSharpAnalyzers bb09a06c936fd07e9ced75fdcedab7715615033d, WoofWare.FSharpAnalyzers/BlockingCallsAnalyzer.fs.
module BlockingCallsAnalyzer

open FSharp.Analyzers

let private problematicMethods =
    set
        [
            "Microsoft.FSharp.Control.RunSynchronously"
            "System.Threading.Tasks.Task.Wait"
            "System.Threading.Tasks.Task.WaitAll"
            "System.Threading.Tasks.Task.WaitAny"
            "System.Runtime.CompilerServices.TaskAwaiter.GetResult"
            "System.Runtime.CompilerServices.TaskAwaiter`1.GetResult"
            "System.Runtime.CompilerServices.ValueTaskAwaiter.GetResult"
            "System.Runtime.CompilerServices.ValueTaskAwaiter`1.GetResult"
            "System.Runtime.CompilerServices.ConfiguredTaskAwaitable.ConfiguredTaskAwaiter.GetResult"
            "System.Runtime.CompilerServices.ConfiguredTaskAwaitable`1.ConfiguredTaskAwaiter.GetResult"
            "System.Runtime.CompilerServices.ConfiguredValueTaskAwaitable.ConfiguredValueTaskAwaiter.GetResult"
            "System.Runtime.CompilerServices.ConfiguredValueTaskAwaitable`1.ConfiguredValueTaskAwaiter.GetResult"
        ]

let private problematicProperties =
    set
        [
            "System.Threading.Tasks.Task.get_Result"
            "System.Threading.Tasks.ValueTask.get_Result"
        ]

let private methodName (fullName: string) (displayName: string) =
    if displayName.Contains '.' then
        displayName
    elif fullName = "Microsoft.FSharp.Control.RunSynchronously" then
        "Async.RunSynchronously"
    else
        match fullName.Split '.' with
        | parts when parts.Length >= 2 -> $"{parts[parts.Length - 2]}.{parts[parts.Length - 1]}"
        | _ -> displayName

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "WOOF-BLOCKING" {
                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    let callee = c.Node.Member
                    let fullName = defaultArg callee.TryFullName ""

                    let name =
                        if problematicMethods.Contains fullName then
                            Some(methodName fullName callee.DisplayName)
                        elif problematicProperties.Contains fullName then
                            Some "Result"
                        else
                            None

                    name
                    |> Option.iter (fun name ->
                        c.Report(
                            $"Synchronous blocking call '{name}' should be avoided. "
                            + "This can cause deadlocks and thread pool starvation. "
                            + "Consider using `let!` in a `task` or `async` computation expression."
                        )))
            }
        ]
