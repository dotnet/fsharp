// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Compiler.CodeAnalysis

open System
open System.IO.MemoryMappedFiles
open System.Reflection.Metadata
open FSharp.Compiler.NameResolution
open FSharp.Compiler.Text
open FSharp.Compiler.TcGlobals

/// The bytes of a key store. A memory mapped section costs a kernel handle and at least a page,
/// so a store shorter than LOH_SIZE_THRESHOLD_BYTES, which keeps its array off the large object heap, is a byte array.
[<RequireQualifiedAccess; NoEquality; NoComparison>]
type internal KeyStoreBytes =
    | InArray of bytes: byte[]
    | InSection of section: MemoryMappedFile * length: int

    interface IDisposable

    /// Takes what has been written to the builder and clears it. ValueNone when nothing was written.
    static member TryBuildAndReset: builder: BlobBuilder -> KeyStoreBytes voption

    /// Calls f with the address and the length of the bytes. The address is valid until f returns.
    member Read: f: (nativeint -> int -> 'T) -> 'T

    /// Closes the section, if the bytes are in one.
    member Dispose: unit -> unit

/// Stores a list of item key strings and their ranges.
[<Sealed>]
type internal ItemKeyStore =
    interface IDisposable

    member FindAll: Item -> seq<range>

/// A builder that will build an item key store based on the written Item and its associated range.
[<Sealed>]
type internal ItemKeyStoreBuilder =

    new: TcGlobals -> ItemKeyStoreBuilder

    member Write: range * Item -> unit

    member TryBuildAndReset: unit -> ItemKeyStore option
