// Copyright (c) G-Research. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from G-Research/fsharp-analyzers 7ab2d8906209560ed96808a27e57f41fe05000fa, src/FSharp.Analyzers/LoggingArgFuncNotFullyAppliedAnalyzer.fs.
module LoggingArgFuncNotFullyAppliedAnalyzer

open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "GRA-LOGARGFUNCFULLAPP-001" {
                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    let memberSymbol = c.Node.Member
                    let name = memberSymbol.DisplayName

                    if
                        (memberSymbol.DeclaringEntity |> Option.bind _.TryFullName) = Some "Microsoft.Extensions.Logging.LoggerExtensions"
                        && memberSymbol.Assembly.SimpleName = "Microsoft.Extensions.Logging.Abstractions"
                        && (name
                            |> fun name ->
                                List.contains
                                    name
                                    [
                                        "Log"
                                        "LogCritical"
                                        "LogDebug"
                                        "LogError"
                                        "LogInformation"
                                        "LogTrace"
                                        "LogWarning"
                                    ])
                        && c.Node.Args
                           |> List.exists (function
                               | :? IFSharpExprNewArray as array ->
                                   array.Args
                                   |> List.exists (function
                                       | :? IFSharpExprCoerce as conversion -> conversion.Expr.Type.IsFunctionType
                                       | _ -> false)
                               | _ -> false)
                    then
                        c.Report
                            "You have passed a function as one of the display arguments to ILogger.Log{Warning, Error, ...}. You have probably not applied this function fully.")
            }
        ]
