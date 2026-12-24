// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module Miscellaneous.XmlDoc

open System.IO
open System.Text.RegularExpressions
open Xunit
open FSharp.Compiler.Xml
open FSharp.Compiler.Symbols
open FSharp.Test.Compiler
open TestFramework


let memberDoc = "<summary>Summary</summary>"

let xmlFileContents signature = $"""<?xml version="1.0" encoding="utf-8"?>
<doc>
  <assembly>
    <name>FSharp.Core</name>
  </assembly>
  <members>
    <member name="T:Microsoft.FSharp.Collections.list`1">
      <summary>The type of immutable singly-linked lists. </summary>
  </member>
  <member name="{signature}">
    {memberDoc}
  </member>
</members>
</doc>
"""

[<Theory>]
[<InlineData("P:Microsoft.FSharp.Collections.FSharpList`1.Length")>]
[<InlineData("P:Microsoft.FSharp.Collections.FSharpList`1.Length'")>]
let ``Can extract XML docs from a file for a signature`` signature =
    let xmlFileName = getTemporaryFileName () + ".xml"

    try
        File.WriteAllText(xmlFileName, xmlFileContents signature)

        let docInfo =
            XmlDocumentationInfo.TryCreateFromFile(xmlFileName)
            |> Option.defaultWith (fun () -> failwith "Couldn't create XmlDoc from file")

        match docInfo.TryGetXmlDocBySig(signature) with
        | None -> failwith "Got no doc"
        | Some doc -> Assert.Equal(memberDoc, doc.UnprocessedLines |> String.concat "\n")

    finally
        File.Delete xmlFileName


// ============================================================================
// XmlDocSigParser Tests
// ============================================================================

module XmlDocSigParserTests =

    // Type reference parsing - parameterized
    [<Theory>]
    [<InlineData("T:System.String", "System;String")>]
    [<InlineData("T:MyNamespace.OuterClass.InnerClass", "MyNamespace;OuterClass;InnerClass")>]
    [<InlineData("T:System.Collections.Generic.List`1", "System;Collections;Generic;List`1")>]
    let ``Parse type reference`` (input: string, expectedPathStr: string) =
        let expectedPath = expectedPathStr.Split(';') |> Array.toList

        match XmlDocSigParser.parseDocCommentId input with
        | ParsedDocCommentId.Type path -> Assert.Equal<string list>(expectedPath, path)
        | other -> failwith $"Expected Type, got {other}"

    // Member reference parsing - parameterized via MemberData
    let private assertMember input expectedTypePath expectedName expectedArity (expectedKind: string) =
        match XmlDocSigParser.parseDocCommentId input with
        | ParsedDocCommentId.Member(typePath, memberName, genericArity, kind) ->
            Assert.Equal<string list>(expectedTypePath, typePath)
            Assert.Equal(expectedName, memberName)
            Assert.Equal(expectedArity, genericArity)
            Assert.Equal(expectedKind, string kind)
        | other -> failwith $"Expected Member, got {other}"

    let memberReferenceData: obj array array =
        [| [| "M:System.String.IndexOf"; [ "System"; "String" ]; "IndexOf"; 0; "Method" |]
           [| "M:System.String.IndexOf(System.String)"; [ "System"; "String" ]; "IndexOf"; 0; "Method" |]
           [| "M:System.Linq.Enumerable.Select``1"; [ "System"; "Linq"; "Enumerable" ]; "Select"; 1; "Method" |]
           [| "P:System.String.Length"; [ "System"; "String" ]; "Length"; 0; "Property" |]
           [| "E:System.Windows.Forms.Control.Click"; [ "System"; "Windows"; "Forms"; "Control" ]; "Click"; 0; "Event" |]
           [| "M:System.String.#ctor"; [ "System"; "String" ]; ".ctor"; 0; "Method" |]
           [| "M:Docs.Money.op_Explicit(Docs.Money)~System.Int32"; [ "Docs"; "Money" ]; "op_Explicit"; 0; "Method" |]
           [| "M:Docs.Money.op_Explicit(Docs.Money)~System.Collections.Generic.List{System.Int32}"; [ "Docs"; "Money" ]; "op_Explicit"; 0; "Method" |]
           [| "M:Docs.Money.op_Explicit(Docs.Money)~System.Int32[]"; [ "Docs"; "Money" ]; "op_Explicit"; 0; "Method" |]
           [| "M:Docs.Money.op_Explicit(Docs.Money)~System.Int32[0:,0:]"; [ "Docs"; "Money" ]; "op_Explicit"; 0; "Method" |]
           [| "M:Docs.Money.op_Explicit(Docs.Money)~Docs.My Type-1"; [ "Docs"; "Money" ]; "op_Explicit"; 0; "Method" |] |]

    [<Theory>]
    [<MemberData(nameof memberReferenceData)>]
    let ``Parse member reference`` (input: string, expectedTypePath: string list, expectedName: string, expectedArity: int, expectedKind: string) =
        assertMember input expectedTypePath expectedName expectedArity expectedKind

    [<Fact>]
    let ``Parse field reference`` () =
        match XmlDocSigParser.parseDocCommentId "F:MyNamespace.MyClass.myField" with
        | ParsedDocCommentId.Field(typePath, fieldName) ->
            Assert.Equal<string list>([ "MyNamespace"; "MyClass" ], typePath)
            Assert.Equal("myField", fieldName)
        | other -> failwith $"Expected Field, got {other}"

    // Invalid input parsing - parameterized
    [<Theory>]
    [<InlineData("InvalidFormat")>]
    [<InlineData("M:SinglePart")>]
    let ``Parse invalid doc comment ID returns None`` (input: string) =
        match XmlDocSigParser.parseDocCommentId input with
        | ParsedDocCommentId.None -> ()
        | other -> failwith $"Expected None, got {other}"


// ============================================================================
// Compile-time emission: <inheritdoc> is written verbatim (IDE expands it, not the compiler)
// ============================================================================

module VerbatimEmissionTests =

    [<Fact>]
    let ``inheritdoc is emitted verbatim into the generated xml doc file`` () =
        let outDir = createTemporaryDirectory ()
        let xmlPath = Path.Combine(outDir.FullName, "test.xml")

        FSharp """
module Test

/// <summary>Base summary</summary>
type Base() = class end

/// <inheritdoc cref="T:Test.Base"/>
type Derived() =
    inherit Base()
"""
        |> withOutputDirectory (Some outDir)
        |> withOptions [ $"--doc:{xmlPath}" ]
        |> compile
        |> shouldSucceed
        |> ignore

        let generated = File.ReadAllText xmlPath
        // The compiler must NOT expand <inheritdoc> at compile time (that is <include>'s job);
        // the cref tag is written verbatim and resolved later by the IDE/FCS tooling layer.
        // (Base's own <summary> is present as Base's own member entry; that is unrelated to expansion.)
        Assert.Contains("<inheritdoc cref=\"T:Test.Base\"", generated)


// https://github.com/dotnet/fsharp/issues/6310
[<Fact>]
let ``Issue 6310 - out parameters use CSharp XML doc IDs`` () =
    let outDir = createTemporaryDirectory ()
    let xmlPath = Path.Combine(outDir.FullName, "test.xml")

    FSharp """
namespace FSharpProject

open System.Runtime.InteropServices

type MyType() =
    /// This is a method with an out parameter
    static member StaticOutParam(s: string, [<Out>] result: string byref) =
        result <- s
"""
    |> asLibrary
    |> withOutputDirectory (Some outDir)
    |> withOptions [ $"--doc:{xmlPath}" ]
    |> compile
    |> shouldSucceed
    |> ignore

    let generated = File.ReadAllText xmlPath
    Assert.Contains("""<member name="M:FSharpProject.MyType.StaticOutParam(System.String,System.String@)">""", generated)


let returnTypeOverloadDocIdsData: obj array array =
    [| [| """
type Money() =
    /// To int.
    static member op_Explicit(m: Money) : int = 0
    /// To double.
    static member op_Explicit(m: Money) : float = 0.0"""
          [ "M:Docs.Money.op_Explicit(Docs.Money)~System.Int32"; "M:Docs.Money.op_Explicit(Docs.Money)~System.Double" ] |]
       [| """
type Money() =
    /// To int.
    static member op_Implicit(m: Money) : int = 0
    /// To double.
    static member op_Implicit(m: Money) : float = 0.0"""
          [ "M:Docs.Money.op_Implicit(Docs.Money)~System.Int32"; "M:Docs.Money.op_Implicit(Docs.Money)~System.Double" ] |]
       [| """
type Money() =
    /// To int, checked.
    static member op_CheckedExplicit(m: Money) : int = 0"""
          [ "M:Docs.Money.op_CheckedExplicit(Docs.Money)~System.Int32" ] |]
       [| """
type Parser =
    /// Parses an int.
    [<AllowOverloadOnReturnType>]
    static member Parse(text: string) : int = int text
    /// Parses a float.
    [<AllowOverloadOnReturnType>]
    static member Parse(text: string) : float = float text
    /// Parses a char.
    [<AllowOverloadOnReturnType>]
    static member Parse(c: char) : int = int c
    /// Only overload.
    [<AllowOverloadOnReturnType>]
    static member Single(text: string) : int = 0"""
          [ "M:Docs.Parser.Parse(System.String)~System.Int32"
            "M:Docs.Parser.Parse(System.String)~System.Double"
            "M:Docs.Parser.Parse(System.Char)"
            "M:Docs.Parser.Single(System.String)" ] |]
       [| """
type Money() =
    /// To list.
    static member op_Explicit(m: Money) : int list = []
    /// To array.
    static member op_Explicit(m: Money) : int[] = [||]"""
          [ "M:Docs.Money.op_Explicit(Docs.Money)~Microsoft.FSharp.Collections.FSharpList{System.Int32}"
            "M:Docs.Money.op_Explicit(Docs.Money)~System.Int32[]" ] |]
       [| """
type Money() =
    /// To int.
    static member op_Explicit(m: Money) : int = 0"""
          [ "M:Docs.Money.op_Explicit(Docs.Money)~System.Int32" ] |]
       [| """
type Money() = class end
module Ext =
    type Money with
        /// To int.
        static member op_Explicit(m: Money) : int = 0"""
          [ "M:Docs.Ext.Money.op_Explicit.Static(Docs.Money)~System.Int32" ] |]
       [| """
type C =
    /// Int overload.
    static member M(x: int) : int = x
    /// String overload.
    static member M(x: string) : int = 0"""
          [ "M:Docs.C.M(System.Int32)"; "M:Docs.C.M(System.String)" ] |]
       [| """
type Money() =
    /// To int.
    [<CompiledName("op_Explicit")>]
    static member Convert(m: Money) : int = 0"""
          [ "M:Docs.Money.op_Explicit(Docs.Money)~System.Int32" ] |]
       [| """
type Money() =
    /// To int.
    [<CompiledName("ToInt")>]
    static member op_Explicit(m: Money) : int = 0"""
          [ "M:Docs.Money.ToInt(Docs.Money)" ] |]
       [| """
type Money() =
    /// Instance.
    member this.op_Explicit(m: string) : int = 0
    /// Two args.
    static member op_Implicit(m: Money, n: int) : int = 0
    /// Generic.
    static member op_Explicit<'a>(m: 'a) : int = 0"""
          [ "M:Docs.Money.op_Explicit(System.String)"
            "M:Docs.Money.op_Implicit(Docs.Money,System.Int32)"
            "M:Docs.Money.op_Explicit``1(``0)" ] |]
       [| """
type T() =
    /// A.
    [<CompiledName("Conv")>]
    static member A(x: int) : string = ""
    /// B.
    [<CompiledName("Conv")>]
    static member B(x: int) : int = 0"""
          [ "M:Docs.T.Conv(System.Int32)~System.String"; "M:Docs.T.Conv(System.Int32)~System.Int32" ] |]
       [| """
module Funcs =
    /// A.
    [<CompiledName("Conv")>]
    let a (x: int) : string = ""
    /// B.
    [<CompiledName("Conv")>]
    let b (x: int) : int = 0
    /// Only one.
    let c (x: int) : int = 0"""
          [ "M:Docs.Funcs.Conv(System.Int32)~System.String"; "M:Docs.Funcs.Conv(System.Int32)~System.Int32"; "M:Docs.Funcs.c(System.Int32)" ] |]
       [| """
type Money() =
    /// To 2D.
    static member op_Explicit(m: Money) : int[,] = Array2D.zeroCreate 0 0
    /// From 3D.
    static member op_Implicit(m: int[,,]) : Money = Money()
    /// To 1D.
    static member op_Explicit(m: Money) : int[] = [||]"""
          [ "M:Docs.Money.op_Explicit(Docs.Money)~System.Int32[0:,0:]"
            "M:Docs.Money.op_Implicit(System.Int32[0:,0:,0:])~Docs.Money"
            "M:Docs.Money.op_Explicit(Docs.Money)~System.Int32[]" ] |]
       [| """
#nowarn "3535"
type IConv<'T> =
    /// Slot.
    static abstract op_Explicit: int -> 'T"""
          [ "M:Docs.IConv`1.op_Explicit(System.Int32)" ] |]
       [| """
type B() =
    /// Slot.
    abstract M: int -> int
    default _.M x = x
    /// Property.
    member val P = 0 with get, set"""
          [ "M:Docs.B.M(System.Int32)"; "P:Docs.B.P" ] |] |]

let private assertXmlDocIdsOnce (expectedIds: string list) (cu: CompilationUnit) =
    let outDir = createTemporaryDirectory ()
    let xmlPath = Path.Combine(outDir.FullName, "test.xml")

    cu
    |> asLibrary
    |> withOutputDirectory (Some outDir)
    |> withOptions [ $"--doc:{xmlPath}" ]
    |> compile
    |> shouldSucceed
    |> ignore

    let generated = File.ReadAllText xmlPath

    for id in expectedIds do
        let count = Regex.Matches(generated, Regex.Escape $"""<member name="{id}">""").Count
        Assert.True((count = 1), $"Expected '{id}' once, found {count} in:\n{generated}")

// https://github.com/dotnet/fsharp/issues/21082
[<Theory>]
[<MemberData(nameof returnTypeOverloadDocIdsData)>]
let ``Issue 21082 - return-type overloads get distinct XML doc IDs`` (decls: string, expectedIds: string list) =
    FSharp("namespace Docs\n" + decls) |> assertXmlDocIdsOnce expectedIds

[<Fact>]
let ``Issue 21082 - return-type overloads declared in a signature file get distinct XML doc IDs`` () =
    Fsi
        """
namespace Docs
[<Class>]
type Parser =
    /// Parses an int.
    static member Parse: text: string -> int
    /// Parses a float.
    static member Parse: text: string -> float"""
    |> withAdditionalSourceFile (
        FsSource
            """
namespace Docs
type Parser() =
    [<AllowOverloadOnReturnType>]
    static member Parse(text: string) : int = 0
    [<AllowOverloadOnReturnType>]
    static member Parse(text: string) : float = 0.0"""
    )
    |> assertXmlDocIdsOnce [ "M:Docs.Parser.Parse(System.String)~System.Int32"; "M:Docs.Parser.Parse(System.String)~System.Double" ]
