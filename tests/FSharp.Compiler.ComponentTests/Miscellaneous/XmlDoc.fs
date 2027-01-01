// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module Miscellaneous.XmlDoc

open System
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

// https://github.com/dotnet/fsharp/issues/21082
[<Fact>]
let ``Issue 21082 - XML files without the return-type suffix still resolve suffixed IDs`` () =
    let xmlFileName = getTemporaryFileName () + ".xml"

    try
        File.WriteAllText(xmlFileName, xmlFileContents "M:Docs.Money.op_Explicit(Docs.Money)")

        let docInfo = XmlDocumentationInfo.TryCreateFromFile(xmlFileName) |> Option.get

        Assert.True(docInfo.TryGetXmlDocBySig("M:Docs.Money.op_Explicit(Docs.Money)~System.Int32").IsSome)
        Assert.True(docInfo.TryGetXmlDocBySig("M:Docs.Money.op_Implicit(Docs.Money)~System.Int32").IsNone)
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
           [| "M:Docs.Money.op_Explicit(Docs.Money)~System.Collections.Generic.List{System.Int32}"; [ "Docs"; "Money" ]; "op_Explicit"; 0; "Method" |]
           [| "M:Docs.Money.op_Explicit(Docs.Money)~System.Int32[0:, 0:]"; [ "Docs"; "Money" ]; "op_Explicit"; 0; "Method" |] |]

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


let private generatedMethodDocIds (lib: CompilationUnit) =
    let outDir = createTemporaryDirectory ()
    let xmlPath = Path.Combine(outDir.FullName, "test.xml")

    lib
    |> asLibrary
    |> withOutputDirectory (Some outDir)
    |> withOptions [ $"--doc:{xmlPath}" ]
    |> compile
    |> shouldSucceed
    |> ignore

    Regex.Matches(File.ReadAllText xmlPath, "<member name=\"(M:[^\"]+)\">")
    |> Seq.cast<Match>
    |> Seq.map _.Groups[1].Value
    |> Seq.sort
    |> Seq.toList

let private fcsMethodDocIds (lib: CompilationUnit) =
    let rec entities (e: FSharpEntity) =
        seq {
            yield e

            for n in e.NestedEntities do
                yield! entities n
        }

    let results =
        FSharp "module Consumer"
        |> withReferences [ lib |> asLibrary |> withName "DocsLib" ]
        |> typecheckResults

    results.ProjectContext.GetReferencedAssemblies()
    |> List.find (fun a -> a.SimpleName = "DocsLib")
    |> _.Contents.Entities
    |> Seq.collect entities
    |> Seq.collect _.MembersFunctionsAndValues
    |> Seq.filter (fun m -> not m.IsConstructor)
    |> Seq.map _.XmlDocSig
    |> Seq.filter (fun s -> s.StartsWith("M:", StringComparison.Ordinal))
    |> Seq.sort
    |> Seq.toList

// Rows whose last value is true contain only conversion operators, which IL lookup (--nointerfacedata) recognizes too.
let returnTypeOverloadDocIdsData: obj array array =
    [| [| """
type Money() =
    /// To int.
    static member op_Explicit(m: Money) : int = 0
    /// To double.
    static member op_Explicit(m: Money) : float = 0.0
    /// Implicit to int.
    static member op_Implicit(m: Money) : int = 0
    /// Checked to int.
    static member op_CheckedExplicit(m: Money) : int = 0"""
          [ "M:Docs.Money.op_CheckedExplicit(Docs.Money)~System.Int32"
            "M:Docs.Money.op_Explicit(Docs.Money)~System.Double"
            "M:Docs.Money.op_Explicit(Docs.Money)~System.Int32"
            "M:Docs.Money.op_Implicit(Docs.Money)~System.Int32" ]
          true |]
       [| """
type Shapes() =
    /// Instance.
    member this.op_Explicit(m: string) : int = 0
    /// Two args.
    static member op_Implicit(m: Shapes, n: int) : int = 0
    /// Generic.
    static member op_Explicit<'T>(m: 'T) : int = 0
type Renamed() =
    /// Renamed conversion.
    [<CompiledName("op_Explicit")>]
    static member Convert(m: Renamed) : int = 0"""
          [ "M:Docs.Renamed.op_Explicit(Docs.Renamed)~System.Int32"
            "M:Docs.Shapes.op_Explicit(System.String)"
            "M:Docs.Shapes.op_Explicit``1(``0)"
            "M:Docs.Shapes.op_Implicit(Docs.Shapes,System.Int32)" ]
          true |]
       [| """
type Parser =
    /// Parses an int.
    [<AllowOverloadOnReturnType>]
    static member Parse(text: string) : int = int text
    /// Parses a float.
    [<AllowOverloadOnReturnType>]
    static member Parse(text: string) : float = float text
    /// Not overloaded.
    [<AllowOverloadOnReturnType>]
    static member Single(text: string) : int = 0
    /// Renamed to int.
    [<CompiledName("Read")>]
    static member ReadInt(text: string) : int = 0
    /// Renamed to float.
    [<CompiledName("Read")>]
    static member ReadFloat(text: string) : float = 0.0"""
          [ "M:Docs.Parser.Parse(System.String)~System.Double"
            "M:Docs.Parser.Parse(System.String)~System.Int32"
            "M:Docs.Parser.Read(System.String)~System.Double"
            "M:Docs.Parser.Read(System.String)~System.Int32"
            "M:Docs.Parser.Single(System.String)" ]
          false |]
       [| """
type Meters = { V: int }
module Ext =
    type Meters with
        /// Of int.
        [<AllowOverloadOnReturnType>]
        static member Of(x: int) : int = x
        /// Of float.
        [<AllowOverloadOnReturnType>]
        static member Of(x: int) : float = 0.0
    /// Conv to string.
    [<CompiledName("Conv")>]
    let a (x: int) : string = ""
    /// Conv to int.
    [<CompiledName("Conv")>]
    let b (x: int) : int = 0"""
          [ "M:Docs.Ext.Conv(System.Int32)~System.Int32"
            "M:Docs.Ext.Conv(System.Int32)~System.String"
            "M:Docs.Ext.Meters.Of.Static(System.Int32)~System.Double"
            "M:Docs.Ext.Meters.Of.Static(System.Int32)~System.Int32" ]
          false |] |]

// https://github.com/dotnet/fsharp/issues/21082
[<Theory>]
[<MemberData(nameof returnTypeOverloadDocIdsData)>]
let ``Issue 21082 - return-type overloads get distinct XML doc IDs that FCS agrees with``
    (decls: string, expectedIds: string list, ilLookupAgrees: bool)
    =
    let lib () = FSharp("namespace Docs\n" + decls)

    Assert.Equal<string list>(expectedIds, generatedMethodDocIds (lib ()))
    Assert.Equal<string list>(expectedIds, fcsMethodDocIds (lib ()))

    if ilLookupAgrees then
        Assert.Equal<string list>(expectedIds, fcsMethodDocIds (lib () |> withOptions [ "--nointerfacedata" ]))

// https://github.com/dotnet/fsharp/issues/21082
[<Fact>]
let ``Issue 21082 - return-type overloads get distinct XML doc IDs when the attribute is only in the implementation`` () =
    Fsi
        """
namespace Docs
[<Sealed>]
type Parser =
    /// Parses an int.
    static member Parse: text: string -> int
    /// Parses a float.
    static member Parse: text: string -> float"""
    |> withAdditionalSourceFile (
        FsSource
            """
namespace Docs
[<Sealed>]
type Parser =
    [<AllowOverloadOnReturnType>]
    static member Parse(text: string) : int = int text
    [<AllowOverloadOnReturnType>]
    static member Parse(text: string) : float = float text"""
    )
    |> generatedMethodDocIds
    |> fun ids ->
        Assert.Equal<string list>(
            [ "M:Docs.Parser.Parse(System.String)~System.Double"
              "M:Docs.Parser.Parse(System.String)~System.Int32" ],
            ids
        )

// https://github.com/dotnet/fsharp/issues/21082
[<Fact>]
let ``Issue 21082 - XmlDocSig of IL conversion operators includes the return type`` () =
    let decimal =
        (FSharp "module Consumer" |> typecheckResults).ProjectContext.GetReferencedAssemblies()
        |> List.pick (fun a -> a.Contents.FindEntityByPath [ "System"; "Decimal" ])

    let sigs = decimal.MembersFunctionsAndValues |> Seq.map _.XmlDocSig |> Set.ofSeq
    Assert.Contains("M:System.Decimal.op_Explicit(System.Decimal)~System.Int32", sigs)
    Assert.Contains("M:System.Decimal.Parse(System.String)", sigs)