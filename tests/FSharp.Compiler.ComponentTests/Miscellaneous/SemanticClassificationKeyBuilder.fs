// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module Miscellaneous.SemanticClassificationKeyStoreBuilder

open System
open System.Reflection.Metadata
open System.Runtime.InteropServices
open Xunit
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.EditorServices
open FSharp.Compiler.Text

[<Fact>]
let ``Build empty`` () =
    let sckBuilder = SemanticClassificationKeyStoreBuilder()
    sckBuilder.WriteAll [||]

    let res = sckBuilder.TryBuildAndReset()
    Assert.Equal(None, res)

[<Theory>]
[<InlineData(10)>]
[<InlineData(10_000)>]
let ``The view of a store iterates the items written to it`` (count: int) =
    let items =
        Array.init count (fun i ->
            let at = Position.mkPos (i + 1)
            SemanticClassificationItem((Range.mkRange "test.fs" (at 0) (at 5), SemanticClassificationType.Function)))

    let builder = SemanticClassificationKeyStoreBuilder()
    builder.WriteAll items

    match builder.TryBuildAndReset() with
    | None -> failwith "expected a store"
    | Some store ->
        use _ = store :> IDisposable
        let read = ResizeArray()
        store.GetView().ForEach(fun item -> read.Add(struct (item.Range, item.Type)))

        let expected = items |> Array.map (fun item -> struct (item.Range, item.Type))
        Assert.Equal<struct (range * SemanticClassificationType) array>(expected, read.ToArray())

[<Theory>]
[<InlineData(1, false)>]
[<InlineData(79_999, false)>]
[<InlineData(80_000, true)>]
[<InlineData(200_000, true)>]
let ``Key store bytes are a section only from the large object heap limit`` (length: int, inSection: bool) =
    let content = Array.init length byte
    let builder = BlobBuilder()
    builder.WriteBytes content

    match KeyStoreBytes.TryBuildAndReset builder with
    | ValueNone -> failwith "expected bytes"
    | ValueSome data ->
        use _ = data :> IDisposable

        let isSection =
            match data with
            | KeyStoreBytes.InSection _ -> true
            | KeyStoreBytes.InArray _ -> false

        let read =
            data.Read(fun address count ->
                let copy = Array.zeroCreate<byte> count
                Marshal.Copy(address, copy, 0, count)
                copy)

        Assert.Equal(inSection, isSection)
        Assert.Equal<byte>(content, read)
        Assert.Equal(0, builder.Count)
