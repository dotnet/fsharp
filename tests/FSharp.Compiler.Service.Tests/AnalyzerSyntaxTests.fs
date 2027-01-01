// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.AnalyzerSyntaxTests

open System
open System.IO
open FSharp.Analyzers
open FSharp.Compiler
open FSharp.Compiler.Service.Tests.Common
open FSharp.Compiler.Text
open Xunit

module Syntax = FSharp.Analyzers.Syntax

let private view fileName source =
    let input = parseSourceCode (fileName, source)
    AnalyzerGeneratedProjection.syntaxView input (AnalyzerTree.Source(input.FileName, lazy SourceText.ofString source))

let private root source = (view "Test.fs" source).Root
let private joined values = values |> Seq.map string |> String.concat " | "

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Source ordering preserves equal-position occurrences`` alreadyOrdered =
    let at line =
        let position = Position.mkPos line 0
        Range.mkRange "M.fs" position position
    let first, second, later = ("first", at 1), ("second", at 1), ("later", at 2)
    let items = ResizeArray(if alreadyOrdered then [ first; second; later ] else [ later; first; second ])
    let mutable projections = 0
    AnalyzerTree.orderBySource items (fun (_, range) ->
        projections <- projections + 1
        range)
    Assert.Equal<string list>([ "first"; "second"; "later" ], items |> Seq.map fst |> Seq.toList)
    Assert.InRange(projections, 0, 2 * items.Count)

[<Fact>]
let ``Typed syntax preserves operator names source text and infix facts`` () =
    let tree = root "let f a = a |> string"
    Assert.Equal("False | True", Syntax.descendantsOfType<ISynExprApp> tree |> Seq.map _.IsInfix |> joined)
    let op = Syntax.descendantsOfType<ISynExprLongIdent> tree |> Seq.find (fun node -> node.LongDotId.Text = "op_PipeRight")
    Assert.Equal("|>", op.SourceText)
    Assert.Equal("op_PipeRight", op.LongDotId.Text)

[<Theory>]
[<InlineData("let s = \"\"", 0)>]
[<InlineData("module M\nlet empty = \"\"\nlet f = fun a -> fun b -> fun c -> 1", 1)>]
let ``Typed syntax exposes identifier trivia literal values and keyword spans`` literalSource intConstants =
    let source = "let x = if true then 1 elif false then 2 else 3"
    let tree = root source
    let text = AnalyzerTree.Source(tree.Span.FileName, lazy SourceText.ofString source)
    let actual =
        Syntax.descendantsOfType<ISynExprIfThenElse> tree
        |> Seq.map (fun node -> text.Text(AnalyzerTree.range node.IfKeyword))
        |> joined
    Assert.Equal("if | elif", actual)
    let literals = root literalSource
    let literal = Syntax.descendantsOfType<ISynConstString> literals |> Seq.exactlyOne
    Assert.Equal("", literal.Text)
    Assert.Equal("\"\"", literal.SourceText)
    Assert.Equal(intConstants, Syntax.descendantsOfType<ISynConstInt32> literals |> Seq.length)
    for node in Syntax.descendants literals do
        Assert.True(node.Parent.IsSome)
        Assert.Contains(node, node.Parent.Value.Children)
    Assert.Equal("name", Syntax.descendantsOfType<ISynField> (root "type U = A of int | B of name: string") |> Seq.choose _.IdOpt |> Seq.exactlyOne |> _.Text)
    Assert.Equal("Obsolete", Syntax.descendantsOfType<ISynAttribute> (root "[<Obsolete>]\nlet x = 1") |> Seq.exactlyOne |> _.TypeName |> _.Text)

[<Fact>]
let ``Trivia records are flattened without losing comments or leading keywords`` () =
    let bindings = Syntax.descendantsOfType<ISynBinding> (root "let x = 1\ntype T() =\n    member _.M = 2")
    Assert.Equal("let | member", bindings |> Seq.map (fun node -> node.LeadingKeyword.SourceText) |> joined)
    let file = Syntax.descendantsOfType<IParsedImplFileInput> (root "// a\nlet x = 1 (* b *)") |> Seq.exactlyOne
    Assert.Equal("// a,(* b *)", file.CodeComments |> List.map _.SourceText |> String.concat ",")

[<Theory>]
[<InlineData("let f x = match x with _ -> null", "_", "null")>]
[<InlineData("let f = fun a -> fun b -> fun c -> 1", "", "")>]
let ``Nullary cases and lambda bodies retain owning occurrences`` (source: string, pattern: string, expression: string) =
    let tree = root source
    Assert.Equal(pattern, Syntax.descendantsOfType<ISynPatWild> tree |> Seq.map _.SourceText |> String.concat "")
    Assert.Equal(expression, Syntax.descendantsOfType<ISynExprNull> tree |> Seq.map _.SourceText |> String.concat "")
    if expression = "" then Assert.Single(Syntax.descendantsOfType<ISynConstInt32> tree) |> ignore
    Assert.Equal("open", Syntax.descendantsOfType<ISynModuleDeclOpen> (root "open") |> Seq.exactlyOne |> _.SourceText)

[<Theory>]
[<InlineData("let a = (1)\nlet b = (1 + 2) * 3", "False | True")>]
[<InlineData("[<System.Obsolete(\"old\", true)>]\nlet a = (1)", "True | False")>]
let ``Expression parentheses retain compiler context facts`` (source: string, expected: string) =
    Assert.Equal(expected, Syntax.descendantsOfType<ISynExprParen> (root source) |> Seq.map _.NeedsParentheses |> joined)

[<Fact>]
let ``Pattern parentheses retain compiler context facts`` () =
    Assert.Equal("False | True", Syntax.descendantsOfType<ISynPatParen> (root "let f (x) (y: int) = x + y") |> Seq.map _.NeedsParentheses |> joined)

[<Fact>]
let ``Owning parents are lazy and deep syntax traversal is stack safe`` () =
    let tree = root ("let f () =\n" + String.replicate 20000 "    ignore 1\n" + "    (1)\n")
    for node in Syntax.descendants tree do
        Assert.True(node.Parent.IsSome)
        Assert.Contains(node, node.Parent.Value.Children)
    Assert.Equal(20000, Syntax.descendantsOfType<ISynExprApp> tree |> Seq.length)
    Assert.False((Syntax.descendantsOfType<ISynExprParen> tree |> Seq.exactlyOne).NeedsParentheses)

[<Theory>]
[<InlineData("", 0)>]
[<InlineData("", 1)>]
[<InlineData("small specimen", 1)>]
[<InlineData("Service/TransparentCompiler.fs", 0)>]
[<InlineData("SyntaxTree/SyntaxTreeOps.fs", 1)>]
[<InlineData("SyntaxTree/SyntaxTree.fsi", 0)>]
let ``Generated pruning and full navigation reach the same syntax occurrences`` (compilerFile: string, selection: int) =
    let fileName, source =
        if compilerFile = "" then
            "Test.fs", "module M\nopen System\n[<Obsolete(\"x\")>]\nlet f (a) = fun b -> fun c -> a + \"\" + string (b, c)\nmodule N =\n    open System.IO\n    let g = function Some x -> x | None -> \"\""
        elif compilerFile = "small specimen" then
            "Test.fs", "module M\n[<Obsolete(\"x\")>]\nlet f (a) = fun b -> a + \"\" + string b"
        else
            Path.GetFileName compilerFile, File.ReadAllText(Path.Combine(__SOURCE_DIRECTORY__, "..", "..", "src", "Compiler", compilerFile))
    let view = view fileName source
    let count = (Enum.GetValues(typeof<SyntaxKind>) :?> SyntaxKind[]) |> Array.map int |> Array.max |> (+) 1
    let wanted = Array.init count (fun kind -> kind > 0 && (selection = 0 || kind = int SyntaxKind.SynConstString))
    let visited = ResizeArray<ISyntaxNode>()
    view.Visit(wanted, visited.Add)
    let expected =
        seq { yield view.Root; yield! Syntax.descendants view.Root }
        |> Seq.filter (fun node -> wanted[int node.Kind])
        |> Seq.toList
    Assert.NotEmpty expected
    Assert.Equal<ISyntaxNode list>(expected, List.ofSeq visited)
    if selection = 1 then
        Assert.Equal<ISyntaxNode list>(
            Syntax.descendantsOfType<ISynConstString> view.Root
            |> Seq.map (fun node -> node :> ISyntaxNode)
            |> Seq.toList,
            List.ofSeq visited)
