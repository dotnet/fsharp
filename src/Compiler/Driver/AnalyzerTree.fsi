// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

/// Source text and range conversion shared by the syntax and typed views.
module internal FSharp.Compiler.AnalyzerTree

open FSharp.Analyzers
open FSharp.Compiler.Text

val span: m: range -> SourceSpan

val range: span: SourceSpan -> range

/// Stable source ordering, without sorting already ordered children or allocating curried comparison closures.
val orderBySource: items: ResizeArray<'T> -> rangeOf: ('T -> range) -> unit

/// The text of one source file, addressed by the compiler's ranges.
[<Sealed>]
type Source =
    new: fileName: string * text: Lazy<ISourceText> -> Source

    member FileName: string

    member File: SourceFile
    member ContentHash: string

    /// Validated start and end offsets from one-based line positions.
    member TryOffsets: start: pos * finish: pos -> struct (int * int) voption

    /// Validated text of a range; rejects out-of-bounds positions instead of clamping them.
    member TryText: m: range -> string voption

    /// The exact source text of m; "" for ranges outside this file.
    member Text: m: range -> string

    member Token: m: range -> SyntaxToken

    /// The text of a one-based line without its line break; "" outside the file.
    member Line: line: int -> string
