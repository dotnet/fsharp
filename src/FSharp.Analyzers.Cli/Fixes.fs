// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

/// Applies analyzer fixes to source files: refuses stale and conflicting edits and keeps the file's encoding.
module internal FSharp.Analyzers.Cli.Fixes

open System
open System.IO
open System.Text
open System.Threading
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Diagnostics.ExtendedData

type Fix =
    {
        DiagnosticId: string
        Title: string
        Edits: AnalyzerTextEdit list
    }

type Refusal = { Fix: Fix; Reason: string }

let planFiles files (fixes: Fix list) =
    let accepted, refused =
        AnalyzerFixPlanner.planFiles id false files _.Edits fixes CancellationToken.None

    accepted, [ for fix, reason in refused -> { Fix = fix; Reason = reason } ]

/// The text of a file and its encoding: a byte order mark selects the encoding, otherwise strict UTF-8.
let read (path: string) =
    AnalyzerFixPlanner.decode (File.ReadAllBytes path)

let private utf8 = UTF8Encoding(false)

let private keepMode (original: byte[] option) (path: string) (pending: string) =
    if original.IsSome && not (OperatingSystem.IsWindows()) then
        File.SetUnixFileMode(pending, File.GetUnixFileMode path)

/// Writes the targets only if all still have the expected text, and restores the original bytes of written targets on failure.
let writeFiles (expected: Map<string, string option>) (changes: Map<string, string>) =
    let written = ResizeArray<string * byte[] option * byte[]>()

    try
        let originals =
            changes
            |> Map.map (fun path _ ->
                let bytes = AnalyzerFixPlanner.tryReadBytes path
                bytes, bytes |> Option.map AnalyzerFixPlanner.decode)

        if
            originals
            |> Map.exists (fun path (_, decoded) -> Option.map fst decoded <> expected[path])
        then
            false
        else
            for KeyValue(path, text) in changes do
                let original, decoded = originals[path]
                let encoding = decoded |> Option.map snd |> Option.defaultValue (utf8 :> Encoding)
                let bytes = AnalyzerFixPlanner.encode encoding text

                if not (AnalyzerFixPlanner.tryExchange path original (Some bytes) (keepMode original path)) then
                    raise (IOException "A fix target changed.")

                written.Add(path, original, bytes)

            true
    with
    | :? IOException
    | :? UnauthorizedAccessException
    | :? DecoderFallbackException ->
        for path, original, bytes in Seq.rev written do
            try
                AnalyzerFixPlanner.tryExchange path (Some bytes) original (keepMode original path)
                |> ignore
            with
            | :? IOException
            | :? UnauthorizedAccessException -> ()

        false
