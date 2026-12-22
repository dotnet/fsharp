// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.
namespace FSharp.Compiler.Service.Tests

open Xunit
open FSharp.Test

module ByteMemoryTests =
    open System
    open System.IO.MemoryMappedFiles
    open FSharp.Compiler.IO
    open FSharp.Compiler.IO.MemoryMappedFileExtensions

    [<Fact>]
    let ``Mapped storage preserves its payload length`` () =
        for length in [0; 1; 4097] do
            let bytes = Array.init length (fun i -> byte (i % 251))
            let memory = ByteMemory.FromArray(bytes).AsReadOnly()
            let storage = ByteStorage.FromByteMemoryAndCopy(memory, useBackingMemoryMappedFile = true)
            for _ in 1..2 do
                let actual = storage.GetByteMemory()
                Assert.shouldBe length actual.Length
                Assert.shouldBe bytes (actual.ToArray())

    [<Theory>]
    [<InlineData(false, false)>]
    [<InlineData(false, true)>]
    [<InlineData(true, false)>]
    [<InlineData(true, true)>]
    let ``Copied chunks keep their payloads`` (useBackingMemoryMappedFile: bool, sourceIsMapped: bool) =
        let payloads =
            [| 0; 1; 4097; 0; 70000 |]
            |> Array.mapi (fun i length -> Array.init length (fun j -> byte ((i + j) % 251)))

        let source = Array.concat payloads

        let memory, clearSource =
            if sourceIsMapped then
                match MemoryMappedFile.TryFromMemory(ReadOnlyMemory<byte> source) with
                | ValueSome mmf ->
                    let clear () =
                        use accessor = mmf.CreateViewAccessor()
                        accessor.WriteArray(0L, Array.zeroCreate<byte> source.Length, 0, source.Length)

                    ByteMemory.FromMemoryMappedFile mmf, clear
                | ValueNone -> failwith "The source could not be mapped."
            else
                ByteMemory.FromArray source, (fun () -> Array.Clear(source, 0, source.Length))

        let offsets = Array.scan (fun offset (payload: byte[]) -> offset + payload.Length) 0 payloads

        let chunks =
            payloads
            |> Array.mapi (fun i payload -> memory.Slice(offsets[i], payload.Length).AsReadOnly())

        let storages = ByteStorage.FromByteMemoriesAndCopy(chunks, useBackingMemoryMappedFile)

        // Whatever is left in the source after the copy must not show in the copies.
        clearSource ()

        Assert.shouldBe payloads.Length storages.Length

        for _ in 1..2 do
            storages |> Seq.iteri (fun i storage -> Assert.shouldBe payloads[i] (storage.GetByteMemory().ToArray()))
