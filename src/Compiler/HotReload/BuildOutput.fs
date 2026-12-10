// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

/// Reads build output for hot reload. Once the read accepts an assembly image, every later step uses those bytes.
module internal FSharp.Compiler.HotReload.BuildOutput

open System
open System.IO

open FSharp.Compiler.CodeGen

/// The assembly image of one build, and its debug data.
type Contents =
    {
        Image: byte[]
        /// The portable PDB beside the assembly, when the same build wrote it.
        Pdb: byte[] option
    }

[<RequireQualifiedAccess>]
type ReadError =
    /// No file was at the output path while the read waited for one.
    | Missing
    /// The file at the output path changed, or went away, until the read stopped waiting.
    | Unstable
    /// An ordinary I/O failure stopped the read of a stable assembly.
    | Unreadable

[<Literal>]
let private StableFileMaxTotalWaitMs = 5000

[<Literal>]
let private StableFileInitialDelayMs = 25

[<Literal>]
let private StableFileMaxBackoffMs = 200

[<Literal>]
let private StableFileRequiredStableReads = 2

/// The write time and size of the file at a path, from one look at the file system, or ValueNone
/// when no file is there. As with File.Exists, a path that cannot be examined has no file.
let private tryObserve (path: string) =
    try
        let file = FileInfo path

        // Exists reads the attributes of the file once, and the time and size come from that read.
        if file.Exists then
            ValueSome(struct (file.LastWriteTimeUtc, file.Length))
        else
            ValueNone
    with
    | :? IOException
    | :? UnauthorizedAccessException
    | :? ArgumentException
    | :? NotSupportedException
    | :? System.Security.SecurityException -> ValueNone

/// Reads a file, or returns ValueNone for an ordinary failure to read it. Other exceptions,
/// cancellation included, propagate.
let private tryReadAllBytes path =
    try
        ValueSome(File.ReadAllBytes path)
    with
    | :? IOException
    | :? UnauthorizedAccessException
    | :? System.Security.SecurityException
    | :? NotSupportedException -> ValueNone

/// True when the portable PDB has the content ID that the image records, so the same build wrote both.
let private pdbMatchesImage (image: byte[]) (pdb: byte[]) =
    match ILBaselineReader.readCodeViewContentIdFromBytes image, ILBaselineReader.readPortablePdbMetadata pdb with
    | Some contentId, Some metadata -> metadata.ContentId.AsSpan().SequenceEqual(contentId)
    | _ -> false

/// Reads as read does, but between two looks it runs pause with the milliseconds to wait. A test can
/// change the file at each pause, so the file changes between looks without timing.
let readWithPause (pause: int -> Async<unit>) (outputPath: string) =
    let rec look totalWaited sleepMillis previous stableLooks seen =
        async {
            let current = tryObserve outputPath

            let stableLooks =
                if current.IsSome && current = previous then
                    stableLooks + 1
                else
                    0

            match current with
            | ValueSome(struct (_, length)) when stableLooks >= StableFileRequiredStableReads ->
                match tryReadAllBytes outputPath with
                | ValueNone when tryObserve outputPath = current -> return Error ReadError.Unreadable
                // Retry if the length or file metadata changed while the read was in progress.
                | ValueSome image when image.LongLength = length && tryObserve outputPath = current ->
                    let pdb =
                        tryReadAllBytes (Path.ChangeExtension(outputPath, ".pdb"))
                        |> ValueOption.filter (pdbMatchesImage image)
                        |> ValueOption.toOption

                    return Ok { Image = image; Pdb = pdb }
                | _ -> return! wait totalWaited sleepMillis ValueNone 0 true
            | _ -> return! wait totalWaited sleepMillis current stableLooks (seen || current.IsSome)
        }

    and wait totalWaited (sleepMillis: int) previous stableLooks seen =
        async {
            if totalWaited >= StableFileMaxTotalWaitMs then
                return Error(if seen then ReadError.Unstable else ReadError.Missing)
            else
                do! pause sleepMillis

                return! look (totalWaited + sleepMillis) (min StableFileMaxBackoffMs (sleepMillis * 2)) previous stableLooks seen
        }

    look 0 StableFileInitialDelayMs ValueNone 0 false

/// Reads the assembly at the output path once it has the same write time and size on consecutive
/// looks, and the PDB beside it when the same build wrote both. The read waits about five seconds at
/// most. A rebuild can replace the assembly before the PDB, so a PDB that does not match is left out.
let read (outputPath: string) = readWithPause Async.Sleep outputPath
