// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Suggestion/CopyAndUpdateRecordChangesAllFieldsAnalyzer.fs.
module CopyAndUpdateRecordChangesAllFieldsAnalyzer

open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-001" {
                severity Severity.Info

                onTyped (fun (c: Context<IFSharpExprNewRecord>) ->
                    let entity = c.Node.RecordType.TryTypeDefinition
                    let file = Typed.tryParent<IFSharpFile> c.Node

                    match entity, file with
                    | Some entity, Some file when entity.IsFSharpRecord ->
                        Syntax.descendantsOfType<ISynExprRecord> file.Syntax
                        |> Seq.tryFind (fun record -> record.Span = c.Span)
                        |> Option.iter (fun record ->
                            if entity.FSharpFields.Length = record.RecordFields.Length then
                                match record.CopyInfo with
                                | Some(source, (keyword, _)) ->
                                    let span =
                                        { source.Span with
                                            EndLine = keyword.EndLine
                                            EndColumn = keyword.EndColumn + 1
                                        }

                                    Diagnostic.create
                                        c.Span
                                        "All record fields of record are being updated. Consider creating a new instance instead."
                                    |> Diagnostic.withSeverity Severity.Info
                                    |> Diagnostic.withFix "Create a new record" [ { Span = span; NewText = "" } ]
                                    |> c.Emit
                                | _ -> ())
                    | _ -> ())
            }
        ]
