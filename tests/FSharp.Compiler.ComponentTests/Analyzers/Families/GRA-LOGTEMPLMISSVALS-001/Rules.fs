// Copyright (c) G-Research. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from G-Research/fsharp-analyzers 7ab2d8906209560ed96808a27e57f41fe05000fa, src/FSharp.Analyzers/LoggingTemplateMissingValuesAnalyzer.fs.
module LoggingTemplateMissingValuesAnalyzer

open System.Text.RegularExpressions
open FSharp.Analyzers

let private placeholders = Regex(@"(?<opening>{+)[^{}]*(?<closing>}+)")

let rec private stringConstant (node: IFSharpExpr) =
    let stringType =
        Types.fullName node.Type.ErasedType = Some "System.String"

    match node with
    | :? IFSharpExprConst as literal when stringType -> literal.Value.TryString
    | :? IFSharpExprApplication as application when stringType ->
        match application.Function with
        | :? IFSharpExprLet as binding ->
            let _, expression = binding.Binding
            stringFormat expression
        | _ -> None
    | _ -> stringFormat node

and private stringFormat (node: IFSharpExpr) =
    match node with
    | :? IFSharpExprCall as call ->
        match call.Args with
        | (:? IFSharpExprCoerce as first) :: _ when
            first.TargetType.BasicQualifiedName = Some "Microsoft.FSharp.Core.PrintfModule+StringFormat`1"
            ->
            match first.Expr with
            | :? IFSharpExprNewObject as constructor ->
                match constructor.Args with
                | [ arg ] -> stringConstant arg
                | _ -> None
            | _ -> None
        | args -> args |> List.tryPick stringConstant
    | _ -> None

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "GRA-LOGTEMPLMISSVALS-001" {
                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    let memberSymbol = c.Node.Member

                    let name = memberSymbol.DisplayName

                    if
                        (memberSymbol.DeclaringEntity |> Option.bind _.TryFullName) = Some "Microsoft.Extensions.Logging.LoggerExtensions"
                        && memberSymbol.Assembly.SimpleName = "Microsoft.Extensions.Logging.Abstractions"
                        && List.contains
                            name
                            [
                                "Log"
                                "LogCritical"
                                "LogDebug"
                                "LogError"
                                "LogInformation"
                                "LogTrace"
                                "LogWarning"
                            ]
                    then
                        let args = c.Node.Args

                        let provided =
                            if args.Length < 2 then
                                0
                            else
                                args
                                |> List.tryLast
                                |> Option.map (function
                                    | :? IFSharpExprNewArray as array -> array.Args.Length
                                    | _ -> 0)
                                |> Option.defaultValue 0

                        let expected =
                            args
                            |> List.tryPick stringConstant
                            |> Option.map (fun template ->
                                placeholders.Matches template
                                |> Seq.filter (fun m ->
                                    m.Groups["opening"].Length = m.Groups["closing"].Length
                                    && m.Groups["opening"].Length % 2 <> 0)
                                |> Seq.length)
                            |> Option.defaultValue 0

                        if provided <> expected then
                            c.Report $"The given values in your call to ILogger.{name} don't match the expected templated args.")
            }
        ]
