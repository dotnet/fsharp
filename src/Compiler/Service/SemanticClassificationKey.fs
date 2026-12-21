// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Compiler.EditorServices

open System
open System.Reflection.Metadata
open System.Runtime.InteropServices
open FSharp.NativeInterop
open FSharp.Compiler.CodeAnalysis

#nowarn "9"

[<Sealed>]
type SemanticClassificationView internal (data: KeyStoreBytes) =

    member _.ForEach(f: SemanticClassificationItem -> unit) =
        data.Read(fun address length ->
            let buffer = Array.zeroCreate<byte> sizeof<SemanticClassificationItem>
            let mutable reader = BlobReader(NativePtr.ofNativeInt address, length)

            while reader.Offset < reader.Length do
                reader.ReadBytes(sizeof<SemanticClassificationItem>, buffer, 0)
                let item = MemoryMarshal.Cast<byte, SemanticClassificationItem>(Span(buffer)).[0]
                f item)

[<Sealed>]
type internal SemanticClassificationKeyStore(data: KeyStoreBytes) =
    let mutable isDisposed = false

    let checkDispose () =
        if isDisposed then
            raise (ObjectDisposedException("SemanticClassificationKeyStore"))

    member _.GetView() =
        checkDispose ()
        SemanticClassificationView(data)

    interface IDisposable with

        member _.Dispose() =
            isDisposed <- true
            (data :> IDisposable).Dispose()

[<Sealed>]
type SemanticClassificationKeyStoreBuilder() =

    let b = BlobBuilder()

    member _.WriteAll(semanticClassification: SemanticClassificationItem[]) =
        if semanticClassification.Length > 0 then
            use ptr = fixed semanticClassification

            b.WriteBytes(
                NativePtr.ofNativeInt (NativePtr.toNativeInt ptr),
                semanticClassification.Length * sizeof<SemanticClassificationItem>
            )

    member _.TryBuildAndReset() =
        match KeyStoreBytes.TryBuildAndReset b with
        | ValueSome data -> Some(new SemanticClassificationKeyStore(data))
        | ValueNone -> None
