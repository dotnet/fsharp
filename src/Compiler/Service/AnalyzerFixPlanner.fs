// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal FSharp.Compiler.Diagnostics.AnalyzerFixPlanner

open System
open System.Collections.Generic
open System.IO
open System.Text
open System.Threading

open FSharp.Compiler
open FSharp.Compiler.Diagnostics.ExtendedData
open FSharp.Compiler.Text

type PlannedEdit =
    {
        Start: int
        Finish: int
        NewText: string
        MergeLines: bool
    }

let decode (bytes: byte[]) =
    use reader =
        new StreamReader(new MemoryStream(bytes), UTF8Encoding(false, true), detectEncodingFromByteOrderMarks = true)

    let text = reader.ReadToEnd()
    text, reader.CurrentEncoding

let encode (encoding: Encoding) (text: string) =
    Array.append (encoding.GetPreamble()) (encoding.GetBytes text)

let tryReadBytes path =
    try
        Some(File.ReadAllBytes path)
    with
    | :? FileNotFoundException
    | :? DirectoryNotFoundException -> None

/// Publishes a sibling staging file only if the destination still contains the expected bytes.
let tryExchange path (expected: byte[] option) (replacement: byte[] option) prepare =
    let path = Path.GetFullPath path
    let unchanged () = tryReadBytes path = expected

    if not (unchanged ()) then
        false
    else
        match replacement with
        | None ->
            File.Delete path
            true
        | Some bytes ->
            let directory = Directory.CreateDirectory(nonNull (Path.GetDirectoryName path))
            let pending = Path.Combine(directory.FullName, $".{Guid.NewGuid():N}.tmp")

            try
                do
                    use stream =
                        new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None)

                    stream.Write(bytes, 0, bytes.Length)
                    stream.Flush true

                prepare pending

                if unchanged () then
                    if expected.IsSome then
                        File.Replace(pending, path, null)
                    else
                        File.Move(pending, path)

                    true
                else
                    false
            finally
                File.Delete pending

let private spans (source: AnalyzerTree.Source) (edits: AnalyzerTextEdit list) =
    let trySpan (edit: AnalyzerTextEdit) =
        match source.TryOffsets(edit.Range.Start, edit.Range.End) with
        | ValueSome(struct (start, finish)) when
            edit.ContentHash = source.ContentHash
            && finish - start = edit.OldText.Length
            && String.CompareOrdinal(source.File.SourceText, start, edit.OldText, 0, finish - start) = 0
            ->
            Some
                {
                    Start = start
                    Finish = finish
                    NewText = edit.NewText
                    MergeLines = edit.MergeLines
                }
        | _ -> None

    List.foldBack (fun edit rest -> Option.map2 (fun edit rest -> edit :: rest) (trySpan edit) rest) edits (Some [])

let private overlaps a b =
    let merge =
        a.MergeLines
        && b.MergeLines
        && a.Start = a.Finish
        && b.Start = b.Finish
        && a.Start = b.Start

    not merge
    && (a.Start < b.Finish && b.Start < a.Finish
        || a.Start = b.Start && a.Finish = b.Finish)

[<Literal>]
let Overlap = "it overlaps another fix"

/// Plans each fix as a unit across its files; a stale or conflicting edit refuses the whole fix.
let planFiles pathKey coalesce (files: Map<string, string option>) getEdits fixes (ct: CancellationToken) =
    let inputs =
        files
        |> Map.map (fun path original -> AnalyzerTree.Source(path, lazy SourceText.ofString (defaultArg original "")), original.IsNone)

    let previous = Dictionary<string, PlannedEdit list>(StringComparer.Ordinal)
    let accepted = ResizeArray<_>()
    let refused = ResizeArray<_>()

    for fix in fixes do
        ct.ThrowIfCancellationRequested()

        let targets =
            getEdits fix
            |> List.groupBy (fun (edit: AnalyzerTextEdit) -> pathKey edit.Range.FileName)
            |> List.map (fun (path, edits) ->
                match Map.tryFind path inputs with
                | Some(source, isNewFile) when List.forall (fun (edit: AnalyzerTextEdit) -> edit.IsNewFile = isNewFile) edits ->
                    spans source edits |> Option.map (fun edits -> path, edits)
                | _ -> None)

        if List.exists Option.isNone targets then
            refused.Add(fix, "the source changed since it was checked")
        else
            let targets = targets |> List.choose id |> Map.ofList

            let conflicts path edits =
                match previous.TryGetValue path with
                | true, prior ->
                    edits
                    |> List.exists (fun edit ->
                        prior
                        |> List.exists (fun other -> (not coalesce || edit <> other) && overlaps edit other))
                | _ -> false

            if Map.exists conflicts targets then
                refused.Add(fix, Overlap)
            else
                for KeyValue(path, edits) in targets do
                    previous[path] <-
                        match previous.TryGetValue path with
                        | true, prior -> edits @ prior
                        | _ -> edits

                accepted.Add(fix, targets)

    List.ofSeq accepted, List.ofSeq refused

let changes (accepted: ('Fix * Map<string, PlannedEdit list>) list) =
    accepted
    |> Seq.collect (snd >> Map.toSeq)
    |> Seq.groupBy fst
    |> Seq.map (fun (path, entries) ->
        let edits =
            entries
            |> Seq.collect snd
            |> Seq.groupBy (fun edit -> edit.Start, edit.Finish)
            |> Seq.map (fun (_, edits) ->
                let first = Seq.head edits

                if first.MergeLines then
                    let newline =
                        if first.NewText.IndexOf("\r\n", StringComparison.Ordinal) >= 0 then
                            "\r\n"
                        else
                            "\n"

                    let lines =
                        edits
                        |> Seq.collect (fun edit -> edit.NewText.Split '\n')
                        |> Seq.map _.TrimEnd('\r')
                        |> Seq.filter (String.IsNullOrEmpty >> not)
                        |> Seq.distinct
                        |> Seq.sortWith (fun a b ->
                            let result = StringComparer.OrdinalIgnoreCase.Compare(a, b)

                            if result = 0 then
                                StringComparer.Ordinal.Compare(a, b)
                            else
                                result)
                        |> Seq.toList

                    let needsSeparator =
                        edits
                        |> Seq.exists (fun edit -> edit.NewText.Length > 0 && (edit.NewText[0] = '\n' || edit.NewText[0] = '\r'))

                    { first with
                        NewText =
                            if lines.IsEmpty then
                                ""
                            else
                                (if needsSeparator then newline else "") + String.concat newline lines + newline
                    }
                else
                    first)
            |> Seq.sortBy (fun edit -> edit.Start, edit.Finish)
            |> Seq.toList

        path, edits)
    |> Map.ofSeq

let apply (files: Map<string, string option>) accepted =
    changes accepted
    |> Map.map (fun path edits ->
        let builder = StringBuilder(defaultArg files[path] "")

        for edit in List.rev edits do
            builder.Remove(edit.Start, edit.Finish - edit.Start).Insert(edit.Start, edit.NewText)
            |> ignore

        builder.ToString())
