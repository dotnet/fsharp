// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module FSharp.Editor.Tests.InteractiveBraceCompletionTests

open System

open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.FSharp.Interactive

open Xunit

let private scanners = FSharpLexicalScannerFactory()

/// The caret, where the character is typed, is at ¦.
let private isClosed (input: string) typed =
    let caret = input.IndexOf('¦')
    BraceCompletion.isWanted scanners (input.Remove(caret, 1)) caret typed

[<Theory>]
[<InlineData("¦", '(')>]
[<InlineData("¦", '[')>]
[<InlineData("¦", '{')>]
[<InlineData("¦", '"')>]
[<InlineData("List.map ¦", '(')>]
[<InlineData("let a = 1\r\nprintfn ¦", '"')>]
let ``A bracket or a quote gets its closing one`` (input, typed) = Assert.True(isClosed input typed)

[<Theory>]
[<InlineData("[¦]", '|')>]
[<InlineData("{¦}", '|')>]
[<InlineData("[¦]", '<')>]
[<InlineData("(¦)", '*')>]
let ``The second character of a bracket gets its closing one`` (input, typed) = Assert.True(isClosed input typed)

[<Theory>]
[<InlineData("¦", '|')>]
[<InlineData("xs ¦", '|')>]
[<InlineData("(¦)", '|')>]
[<InlineData("[¦", '|')>]
[<InlineData("List¦", '<')>]
[<InlineData("{¦}", '<')>]
[<InlineData("2 ¦", '*')>]
[<InlineData("[¦]", '*')>]
let ``An operator gets nothing`` (input, typed) = Assert.False(isClosed input typed)

[<Theory>]
[<InlineData("// see ¦")>]
[<InlineData("(* see ¦ *)")>]
[<InlineData("(* one\r\ntwo ¦")>]
[<InlineData("\"a ¦\"")>]
[<InlineData("\"a\r\nb ¦")>]
[<InlineData("\"\"\"a \" ¦")>]
let ``Nothing is closed in a comment or a string`` input =
    for typed in [ '('; '['; '{'; '"' ] do
        Assert.False(isClosed input typed)

[<Theory>]
[<InlineData("(* a *) ¦")>]
[<InlineData("// a\r\n¦")>]
[<InlineData("\"a\" + ¦")>]
[<InlineData("$\"{f ¦}\"")>]
let ``A comment or a string that ended does not matter`` input = Assert.True(isClosed input '(')
