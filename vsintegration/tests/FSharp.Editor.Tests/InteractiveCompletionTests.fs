// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module FSharp.Editor.Tests.InteractiveCompletionTests

open System
open System.Threading

open Microsoft.VisualStudio.FSharp.Interactive
open Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion.Data
open Microsoft.VisualStudio.Text.PatternMatching

open FSharp.Editor.Tests.Helpers

open Xunit

let private matchers =
    lazy MefHelpers.createExportProvider().GetExportedValue<IPatternMatcherFactory>()

let private ioNames =
    [
        "BinaryReader"
        "BinaryWriter"
        "Compression"
        "Directory"
        "File"
        "Path"
        "PathTooLongException"
        "Pipes"
        "StringReader"
    ]

let private rankWith opened updated (typed: string) names =
    let character = if typed.Length = 0 then '\000' else typed[typed.Length - 1]

    CompletionRanking.tryRank matchers.Value typed false opened updated character names CancellationToken.None

let private rankTyped =
    rankWith CompletionTriggerReason.Insertion CompletionTriggerReason.Insertion

let private shown (list: RankedList voption) =
    match list with
    | ValueSome list -> list.Names |> Seq.map _.Name |> Seq.toList
    | ValueNone -> failwith "The list is closed."

let private selected (list: RankedList voption) =
    match list with
    | ValueSome list -> struct (list.Names[list.Selected].Name, list.IsHardSelection)
    | ValueNone -> failwith "The list is closed."

[<Fact>]
let ``The first character moves its matches to the top and keeps the other names`` () =
    let list = rankTyped "P" ioNames

    Assert.Equal<string list>([ "Path"; "PathTooLongException"; "Pipes" ], shown list |> List.truncate 3)
    Assert.Equal(ioNames.Length, (shown list).Length)
    Assert.Equal(struct ("Path", true), selected list)

[<Fact>]
let ``The second character leaves only the matches`` () =
    let list = rankTyped "Pa" ioNames

    Assert.Equal<string list>([ "Path"; "PathTooLongException" ], shown list)
    Assert.Equal(struct ("Path", true), selected list)

[<Fact>]
let ``Without typed text the order of the server stays and nothing is selected for Enter`` () =
    let list = rankTyped "" ioNames

    Assert.Equal<string list>(ioNames, shown list)
    Assert.Equal(struct ("BinaryReader", false), selected list)

[<Fact>]
let ``The case of the typed text decides between equal matches`` () =
    Assert.Equal(struct ("value", true), rankTyped "va" [ "Value"; "value" ] |> selected)
    Assert.Equal(struct ("Value", true), rankTyped "Va" [ "value"; "Value" ] |> selected)

[<Theory>]
[<InlineData("tlex", "PathTooLongException")>]
[<InlineData("SR", "StringReader")>]
[<InlineData("ress", "Compression")>]
let ``Initials and parts of words are found`` typed expected =
    Assert.Equal<string list>([ expected ], rankTyped typed ioNames |> shown |> List.truncate 1)

[<Fact>]
let ``A part of a word comes after the start of another`` () =
    Assert.Equal<string list>([ "readLine"; "spreadOut" ], rankTyped "rea" [ "spreadOut"; "readLine" ] |> shown)

[<Fact>]
let ``Uses are counted by the full name`` () =
    let entry label kind detail =
        {
            label = label
            kind = kind
            detail = detail
            insertText = null
            sortText = null
            documentation = null
            data = null
        }

    let history = InteractiveCompletionHistory()
    let max = entry "max" 3 "Microsoft.FSharp.Core.Operators.max"

    let extension =
        entry "Select" CompletionKinds.ExtensionMethod "System.Linq.Enumerable.Select"

    let keyword = entry "match" 14 null

    for inserted in [ max; max; extension; keyword ] do
        history.Add inserted

    Assert.Equal(2, history.Uses max)
    Assert.Equal(0, history.Uses(entry "max" 3 "Microsoft.FSharp.Collections.List.max"))
    Assert.Equal(0, history.Uses extension)
    Assert.Equal(0, history.Uses keyword)

[<Fact>]
let ``The list closes when nothing can be completed`` () =
    let afterBackspace =
        rankWith CompletionTriggerReason.Insertion CompletionTriggerReason.Backspace

    Assert.True((rankTyped "Pxq" ioNames).IsNone, "no name matches")
    Assert.True((rankTyped "1" ioNames).IsNone, "a number is typed")
    Assert.True((afterBackspace "" ioNames).IsNone, "the typed text is deleted")
    Assert.True((afterBackspace "P" ioNames).IsSome, "a character is left")

[<Fact>]
let ``Only one match is inserted at once on request`` () =
    let unique typed =
        rankWith CompletionTriggerReason.InvokeAndCommitIfUnique CompletionTriggerReason.InvokeAndCommitIfUnique typed ioNames
        |> ValueOption.bind (fun list -> list.Unique |> ValueOption.map (fun index -> list.Names[index].Name))

    Assert.Equal(ValueSome "Directory", unique "Dir")
    Assert.Equal(ValueNone, unique "Pa")
    Assert.Equal(ValueNone, unique "")

/// The text with the caret at |, and the text that a selected name replaces.
[<Theory>]
[<InlineData("Path.Com|", "Com")>]
[<InlineData("Path.Co|mb x", "Comb")>]
[<InlineData("Path.|", "")>]
[<InlineData("f |value", "")>]
[<InlineData("x'|", "x'")>]
[<InlineData("f ``my na|", "``my na")>]
[<InlineData("f ``my na|me`` x", "``my name``")>]
[<InlineData("f ``my name`` va|", "va")>]
[<InlineData("f ``a`` ``my na|", "``my na")>]
let ``The selected name replaces the name at the caret`` (marked: string) (expected: string) =
    let caret = marked.IndexOf("|", StringComparison.Ordinal)

    let line = marked.Remove(caret, 1)
    let struct (first, length) = CompletionNames.nameAt line caret

    Assert.Equal(expected, line.Substring(first, length))
