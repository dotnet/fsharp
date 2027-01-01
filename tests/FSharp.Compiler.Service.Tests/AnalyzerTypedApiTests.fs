// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.AnalyzerTypedApiTests

open System
open System.IO
open System.Threading
open FSharp.Analyzers
open FSharp.Compiler
open FSharp.Compiler.Service.Tests.Common
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text
open Xunit

module Syntax = FSharp.Analyzers.Syntax

let private syntax source =
    let input = parseSourceCode ("Test.fs", source)
    let source = AnalyzerTree.Source(input.FileName, lazy SourceText.ofString source)
    AnalyzerGeneratedProjection.syntaxView input source

[<Fact>]
let ``Generated syntax preserves long identifiers and trailing-dot recovery`` () =
    let view = syntax "module M\nopen System.String."

    let identifier =
        Syntax.descendantsOfType<ISynOpenDeclTargetModuleOrNamespace> view.Root
        |> Seq.exactlyOne
        |> _.LongId

    Assert.Equal("System.String", identifier.Text)
    Assert.Equal(2, identifier.Dots.Length)
    Assert.True(identifier.HasTrailingDot)
    Assert.Equal(identifier.Identifiers.Length, identifier.Dots.Length)

[<Fact>]
let ``Binding return annotations have one owning occurrence despite parser aliases`` () =
    let view = syntax "module M\nlet value () : Option<int> = None"
    let applications = Syntax.descendantsOfType<ISynTypeApp> view.Root |> Seq.toList
    Assert.Single applications |> ignore
    let binding = Syntax.descendantsOfType<ISynBinding> view.Root |> Seq.exactlyOne
    let annotation = binding.ReturnInfo.Value.TypeName
    let typed = binding.Expr :?> ISynExprTyped
    Assert.Equal(annotation, typed.TargetType)
    Assert.Equal(annotation.Parent, typed.TargetType.Parent)

[<Fact>]
let ``Configured diagnostic identities do not require a project`` () =
    let registration =
        configured [ "BAN0001"; "BAN0002" ] (fun _ -> failwith "Must not configure to inspect IDs")

    Assert.Equal<string list>([ "BAN0001"; "BAN0002" ], registration.DiagnosticIds)
    Assert.Empty registration.Rules

[<Fact>]
let ``Pruned traversal observes cancellation even when no node kind is requested`` () =
    let view = syntax ("module M\n" + String.replicate 20000 "do ignore 1\n")

    let mask =
        Array.create ((Enum.GetValues(typeof<SyntaxKind>) :?> SyntaxKind[]) |> Array.map int |> Array.max |> (+) 1) false

    use cancellation = new CancellationTokenSource()
    cancellation.Cancel()

    Assert.ThrowsAny<OperationCanceledException>(fun () -> view.Visit(mask, ignore, cancellationToken = cancellation.Token))
    |> ignore

[<Fact>]
let ``Unknown FCS enum values fail projection instead of losing data`` () =
    let view = syntax "module M\nlet value = ignore 1"
    let application = Syntax.descendantsOfType<ISynExprApp> view.Root |> Seq.exactlyOne
    let frame = (application :?> AnalyzerProjection.SyntaxAdapter).Frame

    let bad =
        match frame.Value :?> SynExpr with
        | SynExpr.App(_, infix, func, argument, m) -> SynExpr.App(enum<FSharp.Compiler.Syntax.ExprAtomicFlag> 127, infix, func, argument, m)
        | _ -> failwith "Expected an application"

    let converted =
        AnalyzerProjection.Frame(frame.Projection, frame.TypeId, bad, None, 0, 0, frame.Range).Node :?> ISynExprApp

    Assert.Throws<InvalidOperationException>(fun () -> converted.Flag |> ignore)
    |> ignore

[<Fact>]
let ``Guarded optional properties never turn cancellation into absent data`` () =
    Assert.ThrowsAny<OperationCanceledException>(fun () ->
        AnalyzerProjection.guarded (fun () -> raise (OperationCanceledException()))
        |> ignore)
    |> ignore

#if NETCOREAPP
[<Fact>]
let ``Unrelated analyzer option stamps allocate independently of option count`` () =
    requireOptimizedBuild ()
    let measure count =
        let options = Array.create count "--define:TRACE"

        let enumerate () =
            AnalyzerLoader.optionStamps Environment.CurrentDirectory options |> Seq.iter ignore

        enumerate ()

        [ for _ in 1 .. 3 do
              let before = GC.GetAllocatedBytesForCurrentThread()
              enumerate ()
              yield GC.GetAllocatedBytesForCurrentThread() - before ]
        |> List.min

    let small, large = measure 50, measure 4000
    Assert.True(large <= small + 64L, $"Expected fixed option stamp allocation; 50 options: {small} B, 4000 options: {large} B")

[<Fact>]
let ``Irrelevant syntax walk allocation is independent of file size`` () =
    requireOptimizedBuild ()
    let wanted = Array.zeroCreate (int SyntaxKind.SynConstString + 1)
    wanted[int SyntaxKind.SynConstString] <- true
    let unexpected _ = failwith "No string literals in the test file"

    let measure count =
        let body = [ for i in 1 .. count -> $"let value{i} () : int = (1 + 2) * (3 + 4)\n" ] |> String.concat ""
        let view = syntax ("module M\n" + body)
        view.Visit(wanted, unexpected)

        [ for _ in 1 .. 3 do
              let before = GC.GetAllocatedBytesForCurrentThread()
              view.Visit(wanted, unexpected)
              let bytes = GC.GetAllocatedBytesForCurrentThread() - before
              yield bytes ]
        |> List.min

    let small, large = measure 50, measure 4000
    Assert.True(large <= small + 64L, $"Expected fixed walk allocation; 50 bindings: {small} B, 4000 bindings: {large} B")

[<Fact>]
let ``Typed analyzer API is generated in memory from current FCS and reviewed policy`` () =
    let root = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "..", ".."))
    let generated = AnalyzerGenerator.generate root typeof<SynExpr>.Assembly

    if Environment.GetEnvironmentVariable "TEST_UPDATE_BSL" = "1" then
        AnalyzerGenerator.write root generated

    AnalyzerGenerator.verify root generated
#endif

[<Fact>]
let ``Category patterns expose typed union fields without field probes`` () =
    let view = syntax "module M\ntype Choice = First of int * int | Second"
    let case = Syntax.descendantsOfType<ISynUnionCase> view.Root |> Seq.head

    match case.CaseType with
    | FSharp.Analyzers.SynUnionCaseKind.Fields fields ->
        Assert.Equal(2, fields.Fields.Length)
        Assert.All(fields.Fields, fun field -> Assert.True(field.IdOpt.IsNone))
        Assert.Equal(case.CaseType, fields :> ISynUnionCaseKind)
    | _ -> failwith "Expected the declared union fields"

[<Theory>]
[<InlineData("let a =\n#if DEBUG\n    1\n#else\n    2\n#endif", true)>]
[<InlineData("let a =\n    1\n#nowarn \"40\"\n    |> id", true)>]
[<InlineData("let a =\n    1\n    |> id", false)>]
let ``Syntax nodes report directives inside their span`` (binding: string) expected =
    let view = syntax $"module M\n{binding}\nlet b = 2"
    let first = Syntax.descendantsOfType<ISynModuleDeclLet> view.Root |> Seq.head
    Assert.Equal(expected, Syntax.containsDirectives first)
