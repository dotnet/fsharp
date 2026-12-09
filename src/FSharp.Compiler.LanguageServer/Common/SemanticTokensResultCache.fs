namespace FSharp.Compiler.LanguageServer.Common

open System
open System.Collections.Concurrent
open System.Globalization
open System.Threading

open FSharp.Compiler.LanguageServer

[<Struct>]
type private CachedResult = { Id: string; Data: int array }

/// Keeps the last two full semantic-token payloads per document so delta requests
/// can diff against either the latest result or the one before it.
type SemanticTokensResultCache() =
    let mutable nextId = 0L
    let entries = ConcurrentDictionary<string, CachedResult array>(pathComparer)

    member _.Store(uri: Uri, data: int array) =
        let id = Interlocked.Increment(&nextId).ToString(CultureInfo.InvariantCulture)
        let entry = { Id = id; Data = data }

        entries.AddOrUpdate(
            uri.LocalPath,
            (fun _ -> [| entry |]),
            (fun _ existing ->
                if existing.Length = 0 then
                    [| entry |]
                else
                    [| entry; existing[0] |])
        )
        |> ignore

        id

    member _.TryGet(uri: Uri, resultId: string | null) =
        match resultId with
        | null -> ValueNone
        | resultId ->
            match entries.TryGetValue uri.LocalPath with
            | true, existing ->
                let mutable found = ValueNone
                let mutable i = 0

                while i < existing.Length && found.IsNone do
                    if String.Equals(existing[i].Id, resultId, StringComparison.Ordinal) then
                        found <- ValueSome existing[i].Data

                    i <- i + 1

                found
            | _ -> ValueNone

    member _.Remove(uri: Uri) =
        entries.TryRemove uri.LocalPath |> ignore
