// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module FSharp.Editor.Tests.FocusedCaretTests

open Xunit
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.Utilities
open FSharp.Compiler.Text

let private caretWithRecordedChanges () =
    let caret = FocusedCaret()
    let changes = ResizeArray()
    caret.LineChanged.Add(fun () -> changes.Add caret.Position)
    caret, changes

[<Fact>]
let ``a caret that moves to another line is published as a line change`` () =
    let caret, changes = caretWithRecordedChanges ()
    let view = obj ()

    caret.Publish(view, Position.mkPos 7 0)
    caret.Publish(view, Position.mkPos 8 4)

    Assert.Equal<int list>([ 7; 8 ], [ for position in changes -> position.Value.Line ])
    Assert.Equal(8, caret.Position.Value.Line)

[<Fact>]
let ``a caret that moves along its line is published without a line change`` () =
    let caret, changes = caretWithRecordedChanges ()
    let view = obj ()

    caret.Publish(view, Position.mkPos 7 0)
    caret.Publish(view, Position.mkPos 7 12)

    Assert.Equal(1, changes.Count)
    Assert.Equal(12, caret.Position.Value.Column)

[<Fact>]
let ``editors losing focus is a line change, and the caret is gone`` () =
    let caret, changes = caretWithRecordedChanges ()
    let view = obj ()

    caret.Publish(view, Position.mkPos 7 0)
    caret.Withdraw view

    Assert.Equal(2, changes.Count)
    Assert.True(caret.Position.IsNone)

[<Fact>]
let ``no editor has focus twice over is no line change`` () =
    let caret, changes = caretWithRecordedChanges ()
    let view = obj ()

    caret.Withdraw view
    caret.Withdraw view

    Assert.Empty changes
    Assert.True(caret.Position.IsNone)

[<Fact>]
let ``a view that loses focus leaves the caret another view has published since`` () =
    let caret, changes = caretWithRecordedChanges ()
    let first, second = obj (), obj ()

    caret.Publish(first, Position.mkPos 7 0)
    caret.Publish(second, Position.mkPos 8 0)
    caret.Withdraw first

    Assert.Equal(2, changes.Count)
    Assert.Equal(8, caret.Position.Value.Line)

[<Fact>]
let ``a text no view is open on has no caret`` () =
    Assert.True((FocusedCaret.TryGetOrCreate(SourceText.From "#r \"nuget: Newtonsoft.Json\"\n")).IsNone)

[<Fact>]
let ``a caret asked for before any editor exists is the one the editor publishes to`` () =
    // The reactor can compute a script's options while its buffer has no view yet, and subscribes then.
    let bufferProperties = PropertyCollection()
    let heldByReactor = FocusedCaret.Of bufferProperties
    let changes = ResizeArray()
    heldByReactor.LineChanged.Add(fun () -> changes.Add heldByReactor.Position)

    let publishedByEditor = FocusedCaret.Of bufferProperties
    publishedByEditor.Publish(obj (), Position.mkPos 3 0)

    Assert.Same(heldByReactor, publishedByEditor)
    Assert.Equal(1, changes.Count)
