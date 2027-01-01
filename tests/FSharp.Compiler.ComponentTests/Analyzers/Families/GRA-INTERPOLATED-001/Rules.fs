// Copyright (c) G-Research. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from G-Research/fsharp-analyzers 7ab2d8906209560ed96808a27e57f41fe05000fa, src/FSharp.Analyzers/TypedInterpolatedStringsAnalyzer.fs.
module TypedInterpolatedStringsAnalyzer

open System.Text.RegularExpressions
open FSharp.Analyzers

let private specifier =
    Regex(@"\%(\+|\-)?\d*\.?\d*(b|s|c|d|i|u|x|X|o|B|e|E|f|F|g|G|M|O|A)$")

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "GRA-INTERPOLATED-001" {
                onTyped (fun (c: Context<IFSharpFile>) ->
                    let formattable =
                        Typed.descendantsOfType<IFSharpExprCall> c.Node
                        |> Seq.choose (fun node ->
                            if node.Member.TryFullName = Some "System.Runtime.CompilerServices.FormattableStringFactory.Create" then
                                match node.Args with
                                | [ format; _ ] -> Some format.Span
                                | _ -> None
                            else
                                None)
                        |> Set.ofSeq

                    for node in Syntax.descendantsOfType<ISynExprInterpolatedString> c.Node.Syntax do
                        if not (formattable.Contains node.Span) then
                            for first, second in node.Contents |> List.pairwise do
                                match first, second with
                                | (:? ISynInterpolatedStringPartString as text), (:? ISynInterpolatedStringPartFillExpr as hole) when
                                    not (specifier.IsMatch text.Value)
                                    && not (hole.Formatting :? ISynInterpolationFormattingPrintf)
                                    ->
                                    Diagnostic.create
                                        hole.FillExpr.Span
                                        "Interpolated hole expression without format detected. Use prefix with the correct % to enforce type safety."
                                    |> c.Emit
                                | _ -> ())
            }
        ]
