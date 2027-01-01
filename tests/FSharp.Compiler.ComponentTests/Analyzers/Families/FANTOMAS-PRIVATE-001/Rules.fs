// Copyright (c) 2013 Anh-Dung Phan and Fantomas contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/fantomas 6e286d12a12f023face10866c9b205cb92f4ed01, analyzers/Fantomas.Analyzers/PrivateAccessAnalyzer.fs.
module PrivateAccessAnalyzer

open System
open System.IO
open System.Collections.Generic
open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FANTOMAS-PRIVATE-001" {
                severity Severity.Error

                onProject (fun (c: Context<IFSharpProject>) ->
                    let sources =
                        HashSet<string>(c.Node.SourceFiles |> Seq.map Path.GetFullPath, StringComparer.OrdinalIgnoreCase)

                    for file in c.Node.Files do
                        let syntax = file.Syntax

                        if
                            syntax.Span.FileName.EndsWith(".fs", StringComparison.OrdinalIgnoreCase)
                            && sources.Contains(Path.GetFullPath(syntax.Span.FileName + "i"))
                        then
                            for binding in Syntax.descendantsOfType<ISynBinding> syntax do
                                if
                                    List.contains
                                        binding.LeadingKeyword.SourceText
                                        [ "let"; "let rec"; "and"; "static let"; "static let rec" ]
                                then
                                    (match binding.HeadPat with
                                     | :? ISynPatNamed as pattern -> pattern.Accessibility
                                     | :? ISynPatLongIdent as pattern -> pattern.Accessibility
                                     | _ -> None)
                                    |> Option.filter (fun access -> access.Kind = SyntaxAccessKind.Private)
                                    |> Option.iter (fun access ->
                                        Diagnostic.create
                                            access.Span
                                            "Remove `private`. The signature file is the visibility boundary, so anything it does not list is already hidden."
                                        |> Diagnostic.withSeverity Severity.Error
                                        |> c.Emit))
            }
        ]
