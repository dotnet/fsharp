// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module internal FSharp.Compiler.HotReload.BuildOutput

open System
open System.IO

open FSharp.Compiler.CodeGen

type Contents =
    {
        // Use these bytes for baseline capture. A rebuild can replace the file after this read.
        Image: byte[]
        Pdb: byte[] option
    }

[<RequireQualifiedAccess>]
type ReadError =
    /// The read did not observe a file at the output path.
    | Missing
    /// The file at the output path changed, or went away, until the read stopped waiting.
    | Unstable
    /// The read failed while the assembly appeared stable.
    | Unreadable

[<Literal>]
let private StableFileMaxTotalWaitMs = 5000

[<Literal>]
let private StableFileInitialDelayMs = 25

[<Literal>]
let private StableFileMaxBackoffMs = 200

[<Literal>]
let private StableFileRequiredStableReads = 2

let private tryObserve (path: string) =
    try
        let file = FileInfo path

        // FileInfo caches the attributes after Exists, so both values come from the same observation.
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

let private tryReadAllBytes path =
    try
        ValueSome(File.ReadAllBytes path)
    with
    | :? IOException
    | :? UnauthorizedAccessException
    | :? System.Security.SecurityException
    | :? NotSupportedException -> ValueNone

let private pdbMatchesImage (image: byte[]) (pdb: byte[]) =
    match ILBaselineReader.readCodeViewContentIdFromBytes image, ILBaselineReader.readPortablePdbMetadata pdb with
    | Some contentId, Some metadata -> metadata.ContentId.AsSpan().SequenceEqual(contentId)
    | _ -> false

// Tests use the pause to change the file between observations without a race.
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
                | ValueSome image when image.LongLength = length && tryObserve outputPath = current ->
                    // A build can replace the assembly before it replaces the PDB.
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

let read (outputPath: string) = readWithPause Async.Sleep outputPath
