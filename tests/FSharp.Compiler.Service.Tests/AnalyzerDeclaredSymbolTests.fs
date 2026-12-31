// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.AnalyzerDeclaredSymbolTests

open System
open System.IO
open FSharp.Analyzers
open FSharp.Compiler
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Service.Tests.Common
open FSharp.Compiler.Text
open FSharp.Test.Compiler
open Xunit

let private checkedFileFactory transparent sources =
    let checker = FSharpChecker.Create(useTransparentCompiler = transparent)
    let options = createProjectOptions sources []
    let source = SourceText.ofString (List.last sources)
    let file = Array.last options.SourceFiles
    let parse, result = parseAndCheckFileWith checker file 0 source options
    Assert.Empty(result.Diagnostics |> Array.filter (fun error -> error.Severity = Diagnostics.FSharpDiagnosticSeverity.Error))
    (fun () -> result.GetDeclarationView(parse, source).Value :> IExprNode), options.SourceFiles

let private checkedFile transparent sources =
    let create, files = checkedFileFactory transparent sources
    create (), files

let private collect (root: IExprNode) =
    let found, kind = Enum.TryParse<ExprKind>("FSharpDeclaredSymbol")
    Assert.True(found, "The declared-symbol kind is missing.")
    let contract = typeof<IExprNode>.Assembly.GetType("FSharp.Analyzers.IFSharpDeclaredSymbol")
    Assert.NotNull contract
    let property = contract.GetProperty("Symbol")
    let wanted = Array.zeroCreate ((Enum.GetValues(typeof<ExprKind>) :?> ExprKind array) |> Array.map int |> Array.max |> (+) 1)
    wanted[int kind] <- true
    let nodes = ResizeArray<IExprNode * IFSharpSymbol>()
    let view = AnalyzerProjection.View<IExprNode>((root :?> AnalyzerProjection.TypedAdapter).Frame)
    view.Visit(wanted, fun node -> nodes.Add(node, property.GetValue(node) :?> IFSharpSymbol))
    nodes.ToArray()

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Declared symbols belong only to the checked file`` transparent =
    let root, files =
        checkedFile transparent
            [
                "module Previous\nlet oldValue = 1\ntype OldAlias = string"
                "module Current\ntype Alias = string\ntype C() = member _.Value with get() = 42\nlet value = 2"
            ]
    let symbols = collect root
    Assert.NotEmpty symbols
    for node, _ in symbols do
        Assert.Equal(files[1], node.Span.FileName)
        Assert.Contains(node, node.Parent.Value.Children)
    Assert.DoesNotContain(symbols, fun (_, symbol) -> symbol.DisplayName = "Previous" || symbol.DisplayName = "oldValue" || symbol.DisplayName = "OldAlias")
    Assert.Contains(symbols, fun (_, symbol) ->
        match symbol with
        | :? IFSharpEntity as entity -> entity.DisplayName = "Alias" && entity.IsFSharpAbbreviation
        | _ -> false)
    Assert.Contains(symbols, fun (_, symbol) ->
        match symbol with
        | :? IFSharpMemberOrFunctionOrValue as memberValue -> memberValue.DisplayName = "Value" && memberValue.IsProperty
        | _ -> false)
    Assert.DoesNotContain(symbols, fun (_, symbol) ->
        match symbol with
        | :? IFSharpMemberOrFunctionOrValue as value -> value.IsCompilerGenerated
        | :? IFSharpField as field -> field.IsCompilerGenerated
        | _ -> false)

[<Fact>]
let ``Declared-symbol subscriptions do not force bodies or assembly signatures`` () =
    let root, _ = checkedFile false [ "module M\ntype Alias = string\nlet value = 42" ]
    let frame = (root :?> AnalyzerProjection.TypedAdapter).Frame
    let data = frame.Value :?> AnalyzerProjection.DeclarationViewData
    let file = { data.Data with GeneratedAttributes = fun _ -> failwith "Generated attributes were requested." }
    let view =
        AnalyzerGeneratedProjection.declarationView file frame.Projection.Source (lazy (failwith "Syntax was requested."))
    Assert.False(view.Root :? IFSharpFile)
    Assert.NotEmpty(collect view.Root)

[<Fact>]
let ``Checked file trees exclude declared-symbol nodes`` () =
    let code = "module M\nlet value = 42"
    let source = SourceText.ofString code
    let checker = FSharpChecker.Create(keepAssemblyContents = true)
    let options = createProjectOptions [ code ] []
    let parse, result = parseAndCheckFileWith checker options.SourceFiles[0] 0 source options
    let root = result.GetTypedView(parse, source).Value
    Assert.NotEmpty(Typed.descendantsOfType<IFSharpExprConst> root)
    Assert.Empty(Typed.descendantsOfType<IFSharpDeclaredSymbol> root)
    Assert.Empty(Typed.descendantsOfType<IFSharpDeclarationFile> root)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Signature declarations own paired implementation symbols`` transparent =
    let checker = FSharpChecker.Create(useTransparentCompiler = transparent)
    let signature = "module Library\ntype Alias = string\nval value: Alias\n"
    let implementation = "module Library\ntype Alias = string\nlet value: Alias = \"a\"\nlet private hidden = 42\n"
    let initial = createProjectOptions [ implementation ] []
    let directory = Path.GetDirectoryName initial.ProjectFileName
    let signaturePath = Path.Combine(directory, "Library.fsi")
    let implementationPath = Path.Combine(directory, "Library.fs")
    File.WriteAllText(signaturePath, signature)
    File.WriteAllText(implementationPath, implementation)
    let options = { initial with SourceFiles = [| signaturePath; implementationPath |] }
    let check path text =
        let text = SourceText.ofString text
        let parse, result = parseAndCheckFileWith checker path 0 text options
        Assert.Empty(result.Diagnostics |> Array.filter (fun error -> error.Severity = Diagnostics.FSharpDiagnosticSeverity.Error))
        collect (result.GetDeclarationView(parse, text).Value :> IExprNode)
    let signatureSymbols = check signaturePath signature
    let implementationSymbols = check implementationPath implementation
    Assert.Contains(signatureSymbols, fun (_, symbol) -> symbol.DisplayName = "Alias")
    Assert.Contains(signatureSymbols, fun (_, symbol) -> symbol.DisplayName = "value")
    let all = Array.append signatureSymbols implementationSymbols
    Assert.Equal(1, all |> Array.filter (fun (_, symbol) -> symbol.DisplayName = "Alias") |> Array.length)
    Assert.Equal(1, all |> Array.filter (fun (_, symbol) -> symbol.DisplayName = "value") |> Array.length)
    Assert.DoesNotContain(all, fun (_, symbol) -> symbol.DisplayName = "hidden")
    for node, _ in all do Assert.Equal(signaturePath, node.Span.FileName)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Standalone signature files expose their checked declarations`` transparent =
    let checker = FSharpChecker.Create(useTransparentCompiler = transparent)
    let source = "module Library\ntype Alias = string\nval value: Alias\n"
    let initial = createProjectOptions [ source ] []
    let path = Path.ChangeExtension(initial.SourceFiles[0], ".fsi")
    File.WriteAllText(path, source)
    let options = { initial with SourceFiles = [| path |] }
    let text = SourceText.ofString source
    let parse, result = parseAndCheckFileWith checker path 0 text options
    let symbols = collect (result.GetDeclarationView(parse, text).Value :> IExprNode)
    Assert.Contains(symbols, fun (_, symbol) -> symbol.DisplayName = "Alias")
    Assert.Contains(symbols, fun (_, symbol) -> symbol.DisplayName = "value")
    for node, _ in symbols do Assert.Equal(path, node.Span.FileName)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Declared symbols include extensions without revisiting their original type`` transparent =
    let root, files =
        checkedFile transparent
            [
                "namespace Lib\ntype C() = member _.Original = 1"
                "module Extensions\nopen Lib\ntype C with member _.Extra = 2"
            ]
    let symbols = collect root
    Assert.Contains(symbols, fun (_, symbol) ->
        match symbol with
        | :? IFSharpMemberOrFunctionOrValue as value -> value.DisplayName = "Extra" && value.IsExtensionMember
        | _ -> false)
    Assert.DoesNotContain(symbols, fun (_, symbol) -> symbol.DisplayName = "Original")
    for node, _ in symbols do Assert.Equal(files[1], node.Span.FileName)

[<Fact>]
let ``Declared active-pattern cases preserve equal names in separate groups`` () =
    let root, _ =
        checkedFile false
            [
                """module M
let (|Shared|_|) (input: int) = if input > 0 then Some () else None
let (|Shared|Other|) (input: bool) = if input then Shared else Other
let identity<'T> (argument: 'T) = argument
"""
            ]
    let symbols = collect root
    let cases =
        symbols
        |> Array.choose (fun (_, symbol) ->
            match symbol with
            | :? IFSharpActivePatternCase as case when case.Name = "Shared" -> Some case
            | _ -> None)
    Assert.Equal(2, cases.Length)
    Assert.Equal(2, cases |> Array.map _.Group.Name |> Array.distinct |> Array.length)
    Assert.DoesNotContain(symbols, fun (_, symbol) -> symbol.DisplayName = "argument" || symbol.DisplayName = "T")

#if NETCOREAPP
[<Fact>]
let ``Declared-symbol allocation does not scale with predecessor declarations`` () =
    requireOptimizedBuild ()
    let measure count =
        let previous =
            "module Previous\n"
            + ([ for index in 1 .. count -> $"let value{index} = {index}\n" ] |> String.concat "")
        let create, _ = checkedFileFactory false [ previous; "module Current\nlet value = 42" ]
        [
            for _ in 1 .. 3 do
                let root = create ()
                let before = GC.GetAllocatedBytesForCurrentThread()
                let symbols = collect root
                let allocated = GC.GetAllocatedBytesForCurrentThread() - before
                Assert.Equal(2, symbols.Length)
                yield allocated
        ]
        |> List.min
    let small, large = measure 50, measure 4000
    Assert.True(large <= small + 2048L, $"Declared symbols: 50 preceding declarations {small} B; 4000 preceding declarations {large} B")
#endif
