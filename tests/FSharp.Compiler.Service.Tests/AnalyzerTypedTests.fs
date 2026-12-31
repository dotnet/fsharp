// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.AnalyzerTypedTests

open System
open System.IO
open FSharp.Analyzers
open FSharp.Compiler
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Service.Tests.Common
open FSharp.Compiler.Text
open FSharp.Test.Compiler
open Xunit

module Typed = FSharp.Analyzers.Typed
module Syntax = FSharp.Analyzers.Syntax

let private checker = FSharpChecker.Create(keepAssemblyContents = true)

let private viewWithSyntax observeSyntax observe source =
    let options = createProjectOptions [ source ] []
    let text = SourceText.ofString source

    let parse, results = parseAndCheckFileWith checker options.SourceFiles[0] 0 text options
    let uses =
        [
            for useInfo in results.GetAllUsesOfAllSymbolsInFile() ->
                useInfo.Symbol,
                (if useInfo.IsFromDefinition then
                     NameResolution.ItemOccurrence.Binding
                 elif useInfo.IsFromType then
                     NameResolution.ItemOccurrence.UseInType
                 elif useInfo.IsFromAttribute then
                     NameResolution.ItemOccurrence.UseInAttribute
                 else
                     NameResolution.ItemOccurrence.Use),
                useInfo.Range
        ]
    let source = AnalyzerTree.Source(options.SourceFiles[0], lazy text)
    let file: AnalyzerProjection.FileData =
        {
            IsSignature = false
            Contents = lazy results.ImplementationFile
            Signature = lazy results.PartialAssemblySignature
            SymbolUses =
                lazy
                    (uses
                     |> List.map (fun (symbol, occurrence, m) ->
                         { new AnalyzerProjection.SymbolUseData(occurrence, m) with
                             override _.Symbol = symbol }))
            NameOfOperators =
                lazy
                    [ for symbol, _, m in uses do
                          match symbol.Item with
                          | NameResolution.Item.Value value when global.FSharp.Compiler.TypedTreeOps.AttributeHelpers.isNameOfValRef symbol.SymbolEnv.g value -> yield m
                          | _ -> () ]
            OpenDeclarations = lazy (List.ofArray results.OpenDeclarations)
        }
    AnalyzerGeneratedProjection.fileView (observe file) source (lazy (observeSyntax (AnalyzerGeneratedProjection.syntaxView parse.ParseTree source).Root))

let private viewWith observe source = viewWithSyntax id observe source
let private view source = viewWith id source
let internal root source = (view source).Root

let private checkWithOptions extraOptions source =
    let options = createProjectOptions [ source ] extraOptions
    let text = SourceText.ofString source
    let parse, results = parseAndCheckFileWith checker options.SourceFiles[0] 0 text options
    Assert.Empty(results.Diagnostics |> Array.filter (fun diagnostic -> diagnostic.Severity = global.FSharp.Compiler.Diagnostics.FSharpDiagnosticSeverity.Error))
    parse, results, text

let private checkedRootFactory source =
    let parse, results, text = checkWithOptions [] source
    fun () -> results.GetTypedView(parse, text) |> Option.get

let private checkedRoot source = checkedRootFactory source ()

[<Fact>]
let ``Typed syntax links are lazy and share the syntax view`` () =
    let mutable syntaxReads = 0
    let view =
        viewWithSyntax (fun node -> syntaxReads <- syntaxReads + 1; node) id
            """module M
let value = System.String.Concat("a", "b")
"""
    let call =
        Typed.descendantsOfType<IFSharpExprCall> view.Root
        |> Seq.find (fun call -> call.Member.DisplayName = "Concat")
    Assert.Equal(0, syntaxReads)
    Assert.True(call.Syntax.IsSome)
    let syntax = call.Syntax.Value
    Assert.IsAssignableFrom<ISynExprApp> syntax |> ignore
    Assert.Equal("""System.String.Concat("a", "b")""", syntax.SourceText)
    Assert.Same(syntax, call.Syntax.Value)
    let file = view.Root :?> IFSharpFile
    Assert.Same(file.Syntax, view.Root.Syntax.Value)
    Assert.Equal(1, syntaxReads)

[<Fact>]
let ``Constructor initializers are not ordinary object creations`` () =
    let tree =
        root """module M
type Base(value:int) =
    member _.Value = value
type Derived() =
    inherit Base(1)
    new(value:int) = Derived()
let ordinary = Base(2)
let expression = { new Base(3) with override _.ToString() = "value" }
type ImportedBase() = inherit System.Exception("base")
let imported = System.Exception("ordinary")
let importedExpression = { new System.Exception("expression") with override _.ToString() = "value" }
"""
    let constructions =
        Typed.descendantsOfType<IFSharpExpr> tree
        |> Seq.choose (fun node ->
            match node with
            | :? IFSharpExprNewObject as creation -> Some(node, creation.Constructor, creation.Args)
            | :? IFSharpExprCall as call when call.Member.IsConstructor -> Some(node, call.Member, call.Args)
            | _ -> None)
        |> Seq.toList
    let baseCalls =
        constructions
        |> List.filter (fun (_, constructor, _) -> constructor.DeclaringEntity |> Option.exists (fun entity -> entity.DisplayName = "Base"))
        |> List.map (fun (node, _, args) -> (args.Head :?> IFSharpExprConst).Value.TryInt32.Value, node.IsConstructorInitializer)
        |> List.sortBy fst
    Assert.Equal<(int * bool) list>([ 1, true; 2, false; 3, true ], baseCalls)
    let selfCall =
        constructions
        |> List.find (fun (_, constructor, _) -> constructor.DeclaringEntity |> Option.exists (fun entity -> entity.DisplayName = "Derived"))
        |> fun (node, _, _) -> node
    Assert.True selfCall.IsConstructorInitializer
    let importedCalls =
        constructions
        |> List.filter (fun (_, constructor, _) -> constructor.DeclaringEntity |> Option.bind _.TryFullName = Some "System.Exception")
        |> List.map (fun (node, _, args) -> (args.Head :?> IFSharpExprConst).Value.TryString.Value, node.IsConstructorInitializer)
        |> List.sortBy fst
    Assert.Equal<(string * bool) list>([ "base", true; "expression", true; "ordinary", false ], importedCalls)

[<Fact>]
let ``Provider metadata distinguishes ordinary erased and generated types`` () =
    let entities =
        Typed.descendantsOfType<IFSharpImplementationFileDeclarationEntity> (root "module M\ntype C() = class end")
        |> Seq.map _.Entity
        |> Seq.toList
    Assert.NotEmpty entities
    for entity in entities do
        Assert.False(entity.IsProvided || entity.IsProvidedAndErased || entity.IsProvidedAndGenerated || entity.IsStaticInstantiation)
        Assert.False(entity.Assembly.IsProviderGenerated)
        Assert.Empty entity.StaticParameters

    let providerDirectory =
        Path.Combine(__SOURCE_DIRECTORY__, "..", "..", "artifacts", "bin", "TestTP", TestFramework.initialConfig.BUILD_CONFIG, "netstandard2.0")
    let references =
        [ for name in [ "TestTP.dll"; "CSharp_Analysis.dll" ] ->
              "-r:" + Path.Combine(providerDirectory, name) ]
    for typeName, name, erased in
        [ "ErasedWithConstructor.Provided.MyType", "MyType", true
          "GeneratedWithConstructor.Provided.GenerativeProvider<1>", "GenerativeProvider", false ] do
        let parse, results, text =
            checkWithOptions references $"module M\ntype Provided = {typeName}\nlet value (x:Provided) = x"
        let file = results.GetTypedView(parse, text).Value :?> IFSharpFile
        let entity =
            file.SymbolUses
            |> List.choose (fun useInfo ->
                match useInfo.Symbol with
                | :? IFSharpEntity as entity -> Some entity
                | _ -> None)
            |> List.find (fun entity -> entity.DisplayName = name)
        Assert.True entity.IsProvided
        Assert.Equal(erased, entity.IsProvidedAndErased)
        Assert.Equal(not erased, entity.IsProvidedAndGenerated)
        Assert.False entity.IsStaticInstantiation
        Assert.False entity.Assembly.IsProviderGenerated
        if not erased then
            let parameter = Assert.Single entity.StaticParameters
            Assert.Equal("Count", parameter.Name)
            Assert.Equal(Some "System.Int32", Types.fullName parameter.Kind)
            let project =
                AnalyzerGeneratedProjection.projectView
                    { Files = lazy []
                      Signature =
                        { Assembly = lazy results.PartialAssemblySignature
                          SourceFiles = [ file.Span.FileName ]
                          ReferencedAssemblies = lazy (List.ofSeq (results.ProjectContext.GetReferencedAssemblies())) }
                      OutputKind = OutputKind.Library
                      EntryPoint = lazy None
                      GetTypeByMetadataName = fun _ -> None }
            Assert.Contains(project.ReferencedAssemblies, fun assembly -> assembly.IsProviderGenerated)

    let provider =
        compileLibrary "StaticProvider" references """
namespace StaticProvided
open System.Reflection
open Microsoft.FSharp.Core.CompilerServices
open ProviderImplementation.ProvidedTypes
[<TypeProvider>]
type Provider(config: TypeProviderConfig) as this =
    inherit TypeProviderForNamespaces(config)
    do
        let create name = ProvidedTypeDefinition(Assembly.GetExecutingAssembly(), "StaticProvided", name, Some typeof<obj>)
        let template = create "Parameterized"
        template.DefineStaticParameters([ProvidedStaticParameter("Count", typeof<int>)], fun name _ -> create name)
        this.AddNamespace("StaticProvided", [template])
[<assembly:TypeProviderAssembly>]
do ()
"""
    for name in [ "TestTP.dll"; "CSharp_Analysis.dll" ] do
        File.Copy(Path.Combine(providerDirectory, name), Path.Combine(Path.GetDirectoryName provider, name))
    let parse, results, text =
        checkWithOptions ("-r:" + provider :: references)
            "module M\nlet value (x:StaticProvided.Parameterized<1>) = x"
    let file = results.GetTypedView(parse, text).Value :?> IFSharpFile
    let value = file.Signature.Entities.Head.MembersFunctionsAndValues |> List.find (fun value -> value.DisplayName = "value")
    let parameter = value.CurriedParameterGroups |> List.concat |> List.exactlyOne
    let instantiated = parameter.Type.TryTypeDefinition |> Option.get
    Assert.True instantiated.IsProvided
    Assert.True instantiated.IsProvidedAndErased
    Assert.True instantiated.IsStaticInstantiation

[<Theory>]
[<InlineData(ExprKind.FSharpSymbolUse, 0, 1)>]
[<InlineData(ExprKind.FSharpExprConst, 1, 0)>]
let ``Typed subscriptions construct only their requested data`` kind expectedContents expectedUses =
    let mutable contents, uses, signature, opens = 0, 0, 0, 0
    let mutable symbolReads = 0
    let observed (file: AnalyzerProjection.FileData) =
        { file with
            Contents = lazy (contents <- contents + 1; file.Contents.Value)
            SymbolUses =
                lazy
                    (uses <- uses + 1
                     file.SymbolUses.Value
                     |> List.map (fun data ->
                         { new AnalyzerProjection.SymbolUseData(data.Occurrence, data.Range) with
                             override _.Symbol =
                                 symbolReads <- symbolReads + 1
                                 data.Symbol }))
            Signature = lazy (signature <- signature + 1; file.Signature.Value)
            OpenDeclarations = lazy (opens <- opens + 1; file.OpenDeclarations.Value) }
    let view = viewWith observed "module M\nlet value = 42"
    let wanted =     Array.init (Enum.GetValues(typeof<ExprKind>) |> Seq.cast<ExprKind> |> Seq.map int |> Seq.max |> (+) 1) (fun index -> index = int kind)
    let visits = ResizeArray<IExprNode>()
    view.Visit(wanted, visits.Add)
    view.Visit(wanted, ignore)
    Assert.NotEmpty visits
    Assert.Equal((expectedContents, expectedUses, 0, 0), (contents, uses, signature, opens))
    let file = view.Root :?> IFSharpFile
    Assert.NotEmpty(file.SymbolUses)
    if kind = ExprKind.FSharpSymbolUse then
        Assert.Equal<IExprNode list>(file.SymbolUses |> List.map (fun node -> node :> IExprNode), List.ofSeq visits)
    Assert.Equal(0, symbolReads)
    for symbolUse in file.SymbolUses do
        symbolUse.Symbol.DisplayName |> ignore
    Assert.Equal(file.SymbolUses.Length, symbolReads)
    Assert.Equal((expectedContents, 1, 0, 0), (contents, uses, signature, opens))
    file.Signature.Entities |> ignore
    file.Signature.Entities |> ignore
    Assert.Equal(1, signature)

[<Fact>]
let ``Project signature navigation never constructs file views`` () =
    let mutable assembly = None
    let file = viewWith (fun file -> assembly <- Some file.Signature.Value; file) "module M\nlet value = 42"
    let mutable files = 0
    let project =
        AnalyzerGeneratedProjection.projectView
            { Files = lazy (files <- files + 1; [ file.Root :?> IFSharpFile ])
              Signature = { Assembly = lazy assembly.Value; SourceFiles = [ "M.fs" ]; ReferencedAssemblies = lazy [] }
              OutputKind = OutputKind.Unknown
              EntryPoint = lazy None
              GetTypeByMetadataName = fun _ -> None }
    project.Assembly.Entities |> ignore
    Assert.Equal(0, files)
    Assert.Single(project.Files) |> ignore
    Assert.Single(project.Files) |> ignore
    Assert.Equal(1, files)

[<Fact>]
let ``Typed member ownership includes its declaring entity and metadata file`` () =
    let tree = root """module M
type First() =
    static member Create() = First()
    member _.Value = 1
    member _.Method value = value + 1
type Second() =
    member _.Method() = 2
"""
    let contents = Typed.descendantsOfType<IFSharpImplementationFileContents> tree |> Seq.exactlyOne
    Assert.True(contents.Parent.Value :? IFSharpFile)
    let members =
        Typed.descendantsOfType<IFSharpImplementationFileDeclarationMemberOrFunctionOrValue> tree
        |> Seq.filter (fun memberNode -> memberNode.Value.DeclaringEntity |> Option.exists (fun entity -> not entity.IsFSharpModule))
        |> Seq.toList
    Assert.NotEmpty members
    for memberNode in members do
        let ancestors = Typed.ancestors memberNode |> Seq.toList
        Assert.Contains(ancestors, fun node -> node :? IFSharpFile)
        Assert.Contains(ancestors, fun node ->
            match node with
            | :? IFSharpImplementationFileDeclarationEntity as declaration -> Some declaration.Entity = memberNode.Value.DeclaringEntity
            | _ -> false)
        Assert.Contains(memberNode :> IExprNode, memberNode.Parent.Value.Children)

#if NETCOREAPP
[<Theory>]
[<InlineData(ExprKind.FSharpExprQuote, false)>]
[<InlineData(ExprKind.FSharpExprQuote, true)>]
[<InlineData(ExprKind.FSharpExprObjectExpr, false)>]
[<InlineData(ExprKind.FSharpExprObjectExpr, true)>]
[<InlineData(ExprKind.FSharpExprTryWith, false)>]
[<InlineData(ExprKind.FSharpExprTryWith, true)>]
[<InlineData(ExprKind.FSharpExprTryFinally, false)>]
[<InlineData(ExprKind.FSharpExprTryFinally, true)>]
[<InlineData(ExprKind.FSharpExprWhileLoop, false)>]
[<InlineData(ExprKind.FSharpExprFastIntegerForLoop, false)>]
[<InlineData(ExprKind.FSharpExprAddressOf, false)>]
[<InlineData(ExprKind.FSharpExprAddressSet, false)>]
[<InlineData(ExprKind.FSharpExprTypeTest, false)>]
[<InlineData(ExprKind.FSharpExprDefaultValue, false)>]
[<InlineData(ExprKind.FSharpExprNewArray, false)>]
[<InlineData(ExprKind.FSharpExprILAsm, false)>]
[<InlineData(ExprKind.FSharpExprTraitCall, false)>]
[<InlineData(ExprKind.FSharpExprValueSet, false)>]
[<InlineData(ExprKind.FSharpExprNewRecord, false)>]
[<InlineData(ExprKind.FSharpExprNewAnonRecord, false)>]
[<InlineData(ExprKind.FSharpExprAnonRecordGet, false)>]
[<InlineData(ExprKind.FSharpExprNewUnionCase, false)>]
[<InlineData(ExprKind.FSharpExprUnionCaseGet, false)>]
[<InlineData(ExprKind.FSharpExprUnionCaseSet, false)>]
[<InlineData(ExprKind.FSharpExprUnionCaseTag, false)>]
[<InlineData(ExprKind.FSharpExprUnionCaseTest, false)>]
[<InlineData(ExprKind.FSharpExprFSharpFieldGet, false)>]
[<InlineData(ExprKind.FSharpExprFSharpFieldSet, false)>]
[<InlineData(ExprKind.FSharpExprILFieldGet, false)>]
[<InlineData(ExprKind.FSharpExprILFieldSet, false)>]
[<InlineData(ExprKind.FSharpExprNewDelegate, false)>]
[<InlineData(ExprKind.FSharpExprCoerce, false)>]
[<InlineData(ExprKind.FSharpExprThisValue, false)>]
[<InlineData(ExprKind.FSharpExprBaseValue, false)>]
[<InlineData(ExprKind.FSharpExprNewObject, false)>]
[<InlineData(ExprKind.FSharpObjectExprOverride, false)>]
let ``Cold selective typed walk does not allocate for rejected bindings`` kind includeMatch =
    requireOptimizedBuild ()
    let wanted = Array.zeroCreate (Enum.GetValues<ExprKind>() |> Array.map int |> Array.max |> (+) 1)
    wanted[int kind] <- true
    let matching =
        if not includeMatch then
            ""
        else
            match kind with
            | ExprKind.FSharpExprQuote -> "let relevant () = <@ 42 @>\n"
            | ExprKind.FSharpExprObjectExpr -> "let relevant () = { new System.IDisposable with member _.Dispose() = () }\n"
            | ExprKind.FSharpExprTryWith -> "let relevant () = try 42 with _ -> 0\n"
            | ExprKind.FSharpExprTryFinally -> "let relevant () = try 42 finally ()\n"
            | _ -> failwith "Unexpected selective kind"

    let measure count =
        let body = [ for i in 1 .. count -> $"let value{i} () : int = (1 + 2) * (3 + 4)\n" ] |> String.concat ""
        let create = checkedRootFactory ("module M\n" + body + matching)
        [
            for _ in 1 .. 3 do
                let tree = create ()
                let view = AnalyzerProjection.View<IExprNode>((tree :?> AnalyzerProjection.TypedAdapter).Frame)
                let mutable delivered = 0
                let observe (_: IExprNode) = delivered <- delivered + 1
                let before = GC.GetAllocatedBytesForCurrentThread()
                view.Visit(wanted, observe)
                let allocated = GC.GetAllocatedBytesForCurrentThread() - before
                Assert.Equal((if includeMatch then 1 else 0), delivered)
                yield allocated
        ]
        |> List.min

    let small, large = measure 50, measure 4000
    Assert.True(large <= small + 2048L, $"Expected fixed cold allocation; 50 bindings: {small} B, 4000 bindings: {large} B")

[<Theory>]
[<InlineData("modules")>]
[<InlineData("types")>]
[<InlineData("expression")>]
let ``Cold selective typed rejection does not allocate per tree node`` shape =
    requireOptimizedBuild ()
    let wanted = Array.zeroCreate (int ExprKind.FSharpExprTryWith + 1)
    wanted[int ExprKind.FSharpExprTryWith] <- true
    let measure count =
        let body =
            match shape with
            | "modules" -> [ for index in 1 .. count -> $"module M{index} =\n    let value () = 42\n" ] |> String.concat ""
            | "types" -> [ for index in 1 .. count -> $"type C{index}() = member _.Value = 42\n" ] |> String.concat ""
            | "expression" -> "let value () = [" + ([ for index in 1 .. count -> string index ] |> String.concat ";") + "]\n"
            | _ -> failwith "Unexpected tree shape"
        let tree = checkedRoot ("module M\n" + body + "let relevant () = try 42 with _ -> 0\n")
        let view = AnalyzerProjection.View<IExprNode>((tree :?> AnalyzerProjection.TypedAdapter).Frame)
        let mutable delivered = 0
        let observe (_: IExprNode) = delivered <- delivered + 1
        let before = GC.GetAllocatedBytesForCurrentThread()
        view.Visit(wanted, observe)
        let allocated = GC.GetAllocatedBytesForCurrentThread() - before
        Assert.Equal(1, delivered)
        allocated
    let small, large = measure 50, measure 4000
    Assert.True(large <= small + 2048L, $"{shape}: 50 nodes {small} B; 4000 nodes {large} B")

[<Fact>]
let ``Irrelevant typed walk allocation is independent of file size`` () =
    requireOptimizedBuild ()
    let wanted = Array.zeroCreate (int ExprKind.FSharpExprNewObject + 1)
    wanted[int ExprKind.FSharpExprNewObject] <- true
    let unexpected _ = failwith "No object creation in the test file"

    let measure count =
        let body = [ for i in 1 .. count -> $"let value{i} () : int = (1 + 2) * (3 + 4)\n" ] |> String.concat ""
        let tree = checkedRoot ("module M\n" + body)
        let view = AnalyzerProjection.View<IExprNode>((tree :?> AnalyzerProjection.TypedAdapter).Frame)
        view.Visit(wanted, unexpected)

        [ for _ in 1 .. 3 do
              let before = GC.GetAllocatedBytesForCurrentThread()
              view.Visit(wanted, unexpected)
              yield GC.GetAllocatedBytesForCurrentThread() - before ]
        |> List.min

    let small, large = measure 50, measure 4000
    Assert.True(large <= small + 64L, $"Expected fixed typed walk allocation; 50 bindings: {small} B, 4000 bindings: {large} B")

[<Fact>]
let ``Declaring entity navigation reuses metadata readers`` () =
    requireOptimizedBuild ()
    let entity =
        Typed.descendantsOfType<IFSharpImplementationFileDeclarationEntity>
            (root "module Outer\nmodule Inner =\n    type C() = class end")
        |> Seq.map _.Entity
        |> Seq.find (fun entity -> entity.DisplayName = "C")
    let read () = entity.DeclaringEntity.Value.DisplayName
    for _ in 1..10 do Assert.Equal("Inner", read ())
    let before = GC.GetAllocatedBytesForCurrentThread()
    for _ in 1..100 do Assert.Equal("Inner", read ())
    let allocated = GC.GetAllocatedBytesForCurrentThread() - before
    Assert.True(allocated < 2_000_000L, $"100 declaring-entity reads allocated {allocated} bytes")

[<Fact>]
let ``Repeated captured value symbols reuse their projection`` () =
    requireOptimizedBuild ()
    let _, results, _ = checkWithOptions [] "module M\nlet value = 42\nlet result = value + value"
    let useInfo =
        results.GetAllUsesOfAllSymbolsInFile()
        |> Seq.find (fun useInfo -> useInfo.Symbol.DisplayName = "value")
    let environment = lazy useInfo.Symbol.SymbolEnv
    let captures =
        Array.init 1000 (fun _ ->
            AnalyzerProjection.CapturedSymbolUseData(environment, useInfo.Symbol.Item, NameResolution.ItemOccurrence.Use, useInfo.Range))
    let first = captures[0].Symbol
    let before = GC.GetAllocatedBytesForCurrentThread()
    for index in 1 .. captures.Length - 1 do captures[index].Symbol |> ignore
    let allocated = GC.GetAllocatedBytesForCurrentThread() - before
    Assert.True(allocated < 64_000L, $"Repeated value-symbol projections allocated {allocated} bytes")
    for capture in captures do Assert.Same(first, capture.Symbol)
#endif

[<Fact>]
let ``Imported CLI fields retain their metadata accessibility`` () =
    let value =
        Typed.descendantsOfType<IFSharpImplementationFileDeclarationMemberOrFunctionOrValue>
            (root "module M\nlet value = System.DateTime.MinValue")
        |> Seq.find (fun declaration -> declaration.Value.DisplayName = "value")
    let entity = value.Value.TryFullType.Value.TryTypeDefinition.Value
    Assert.Contains(entity.FSharpFields, fun field -> field.Name = "MinValue" && field.Accessibility.IsPublic)
    Assert.Contains(entity.FSharpFields, fun field -> not field.IsStatic && field.Accessibility.IsPrivate)

[<Fact>]
let ``Typed call interfaces expose resolved symbols arguments and types`` () =
    let call =
        Typed.descendantsOfType<IFSharpExprCall> (root "let f (s: string) = System.String.IsNullOrEmpty s")
        |> Seq.exactlyOne

    Assert.Equal("IsNullOrEmpty", call.Member.DisplayName)
    Assert.Equal(Some "System.String.IsNullOrEmpty", call.Member.TryFullName)
    Assert.Equal([ "s" ], call.Args |> List.map _.SourceText)
    let result = call.Type.TryAbbreviatedType |> Option.defaultValue call.Type
    Assert.Equal(Some "System.Boolean", result.TryTypeDefinition |> Option.bind _.TryFullName)

    let optionCall =
        Typed.descendantsOfType<IFSharpExprCall> (root "let f (x: int option) = x.Value")
        |> Seq.exactlyOne

    Assert.Equal(Some "Microsoft.FSharp.Core.FSharpOption`1", optionCall.Member.DeclaringEntity |> Option.bind _.TryFullName)

[<Fact>]
let ``Typed constants records and declaration parameter groups are lossless`` () =
    let constant =
        Typed.descendantsOfType<IFSharpExprConst> (root "let s = \"a\"")
        |> Seq.exactlyOne

    Assert.Equal(Some "a", constant.Value.TryString)

    let record =
        Typed.descendantsOfType<IFSharpExprNewRecord> (root "type R = { A: int }\nlet r = { A = 1 }")
        |> Seq.exactlyOne

    Assert.Equal([ "A" ], record.RecordType.TryTypeDefinition.Value.FSharpFields |> List.map _.Name)

    let declaration =
        Typed.descendantsOfType<IFSharpImplementationFileDeclarationMemberOrFunctionOrValue> (root "let f x = x")
        |> Seq.exactlyOne

    Assert.Equal<string option list list>([ [ Some "x" ] ], declaration.Value.CurriedParameterGroups |> List.map (List.map _.Name))

[<Fact>]
let ``Unit constants and nested typeof attribute values keep their typed payloads`` () =
    let unitValue =
        Typed.descendantsOfType<IFSharpExprConst> (root "let value = ()")
        |> Seq.exactlyOne

    Assert.Equal(ConstantKind.Unit, unitValue.Value.Kind)

    let source =
        "module M\nopen System\ntype TypesAttribute(one: Type, many: Type array) = inherit Attribute()\n[<Types(typeof<int>, [| typeof<string> |])>]\ntype C() = class end"

    let entity =
        Typed.descendantsOfType<IFSharpImplementationFileDeclarationEntity> (root source)
        |> Seq.map _.Entity
        |> Seq.find (fun entity -> entity.DisplayName = "C")

    let attribute =
        entity.Attributes
        |> List.find (fun attribute -> attribute.AttributeType.DisplayName = "TypesAttribute")

    let _, one = attribute.ConstructorArguments[0]
    let _, many = attribute.ConstructorArguments[1]
    Assert.Equal(ConstantKind.Type, one.Kind)

    let intType =
        one.TryType.Value.TryAbbreviatedType |> Option.defaultValue one.TryType.Value

    Assert.Equal(Some "System.Int32", intType.TryTypeDefinition |> Option.bind _.TryFullName)
    Assert.Equal(ConstantKind.Array, many.Kind)
    Assert.True(many.TryArray.Value.Head.TryType.Value.IsStringType)

[<Fact>]
let ``Symbol use interfaces preserve names and definition facts`` () =
    let uses =
        Typed.descendantsOfType<IFSharpSymbolUse> (root "module M\nlet f (s: string) = s.Length")
        |> Seq.toList

    Assert.Equal([ "M"; "f"; "s"; "string"; "s"; "Length" ], uses |> List.map (fun node -> node.Symbol.DisplayName))
    Assert.Equal<bool list>([ true; true; true; false; false; false ], uses |> List.map _.IsFromDefinition)

[<Fact>]
let ``Nameof operand references are semantic and retain their original occurrence category`` () =
    let source = """module M
let target value = value
let name = nameof target
let typeName = nameof System.String
let evaluated = target 1
let generic<'T>() = nameof<'T>
let nameof value = value
let shadowed = nameof target
"""
    let file = root source :?> IFSharpFile
    let references =
        file.SymbolUses
        |> List.filter (fun useInfo -> useInfo.Symbol.DisplayName = "target" && not useInfo.IsFromDefinition)
        |> List.map (fun useInfo -> useInfo.Span.StartLine, useInfo.IsFromUse, useInfo.IsFromNameOf)
    Assert.Equal<(int * bool * bool) list>([ 3, true, true; 5, true, false; 8, true, false ], references)
    let typeReference =
        file.SymbolUses |> List.find (fun useInfo -> useInfo.Span.StartLine = 4 && useInfo.Symbol.DisplayName = "String")
    Assert.True(typeReference.IsFromAttribute && typeReference.IsFromNameOf)
    Assert.False typeReference.IsFromUse
    let genericReferences = file.SymbolUses |> List.filter (fun useInfo -> useInfo.Span.StartLine = 6 && useInfo.IsFromType)
    Assert.Equal<bool list>([ false; true ], genericReferences |> List.map _.IsFromNameOf)

[<Theory>]
[<InlineData("System.Int32.MaxValue", "Int32", "MaxValue")>]
[<InlineData("System.Math.PI", "Math", "PI")>]
let ``Literal initializers record each resolved symbol once`` (expression: string) typeName fieldName =
    let file = checkedRoot $"module M\n[<Literal>]\nlet value = {expression}\nlet useValue = value" :?> IFSharpFile
    let initializer = file.SymbolUses |> List.filter (fun useInfo -> useInfo.Span.StartLine = 3)
    Assert.Single(initializer |> List.filter (fun useInfo -> useInfo.Symbol.DisplayName = typeName)) |> ignore
    Assert.Single(initializer |> List.filter (fun useInfo -> useInfo.Symbol.DisplayName = fieldName)) |> ignore
    let attribute = file.SymbolUses |> List.filter (fun useInfo -> useInfo.Span.StartLine = 2)
    Assert.Equal(2, attribute.Length)

[<Theory>]
[<InlineData("System.String.Concat(box 1,box 2,box 3,box 4,box 5)", "Concat", "args", "ParamArrayAttribute")>]
#if NETCOREAPP
[<InlineData("System.Text.RegularExpressions.Regex.IsMatch(\"a\", \"a\")", "IsMatch", "pattern", "StringSyntaxAttribute")>]
[<InlineData("System.Runtime.Intrinsics.X86.Sse.Shuffle(System.Runtime.Intrinsics.Vector128<float32>.Zero, System.Runtime.Intrinsics.Vector128<float32>.Zero, 0uy)", "Shuffle", "control", "ConstantExpectedAttribute")>]
[<InlineData("System.IO.Path.GetFileName(\"name\")", "GetFileName", "<return>", "NotNullIfNotNullAttribute")>]
#endif
let ``Imported method parameters retain their declared attributes`` (expression: string) methodName parameterName attributeName =
    let call =
        Typed.descendantsOfType<IFSharpExprCall> (root $"module M\nlet value = {expression}")
        |> Seq.find (fun call -> call.Member.DisplayName = methodName)
    let parameter =
        if parameterName = "<return>" then call.Member.ReturnParameter
        else
            call.Member.CurriedParameterGroups
            |> List.concat
            |> List.find (fun parameter -> parameter.Name = Some parameterName)
    Assert.Contains(parameter.Attributes, fun attribute -> attribute.AttributeType.DisplayName = attributeName)

[<Theory>]
[<InlineData("[<EntryPoint>]\nlet main _ = 0", true)>]
[<InlineData("let x = 0", false)>]
let ``Implementation file facts retain entry points and syntax`` (source: string, entryPoint: bool) =
    let file = root source
    Assert.Equal(entryPoint, (file :?> IFSharpImplementationFileContents).HasExplicitEntryPoint)
    let syntax = (file :?> IFSharpFile).Syntax
    Assert.Equal(SyntaxKind.ParsedInputImplFile, syntax.Kind)
    Assert.Equal(source, syntax.SourceText)

[<Fact>]
let ``Open declarations retain the namespace symbols of every contributing assembly`` () =
    let file = root "open System\nopen System.IO\nlet s = String.Empty" :?> IFSharpFile

    let names =
        file.OpenDeclarations
        |> List.collect _.Modules
        |> List.map _.DisplayName
        |> List.distinct

    Assert.Equal([ "System"; "IO" ], names)

[<Fact>]
let ``Symbol wrappers retain FCS semantic equality and hashes`` () =
    let calls =
        Typed.descendantsOfType<IFSharpExprCall> (root "let f (a: string) (b: string) = a.Length + b.Length")

    let length =
        calls
        |> Seq.map _.Member
        |> Seq.filter (fun value -> value.CompiledName = "get_Length")
        |> Seq.toList

    Assert.Equal(2, length.Length)
    Assert.Equal(length[0], length[1])
    Assert.Equal(length[0].GetHashCode(), length[1].GetHashCode())

[<Fact>]
let ``Equal measure types remain one semantic item`` () =
    let measures =
        Typed.descendantsOfType<IFSharpExpr> (root "[<Measure>] type kg\nlet f (x: float<kg * 1>) (y: float<kg>) = x + y")
        |> Seq.collect (fun node -> node.Type.TryGenericArguments |> Option.defaultValue [])
        |> Seq.filter _.IsMeasureType
        |> Seq.distinct
        |> Seq.toList

    Assert.Single measures |> ignore

[<Theory>]
[<InlineData(0)>]
[<InlineData(1)>]
[<InlineData(2)>]
[<InlineData(3)>]
[<InlineData(4)>]
let ``Generated typed pruning agrees with complete owning-edge traversal`` (selection: int) =
    let view =
        view
            "module M\nlet f (s: string) = System.String.IsNullOrEmpty s\nlet o = { new System.Object() with member _.ToString() = string (f \"\") }"

    let wanted kind =
        match selection with
        | 0 -> true
        | 1 -> kind = ExprKind.FSharpExprCall
        | 2 -> kind = ExprKind.FSharpSymbolUse
        | 3 ->
            kind = ExprKind.FSharpImplementationFileDeclarationEntity
            || kind = ExprKind.FSharpImplementationFileDeclarationMemberOrFunctionOrValue
            || kind = ExprKind.FSharpImplementationFileDeclarationInitAction
        | _ -> kind = ExprKind.FSharpObjectExprOverride

    let count =
        (Enum.GetValues(typeof<ExprKind>) :?> ExprKind[])
        |> Array.map int
        |> Array.max
        |> (+) 1

    let mask =
        Array.init count (fun value -> value > 0 && wanted (enum<ExprKind> value))

    let found = ResizeArray<IExprNode>()
    view.Visit(mask, found.Add)

    let expected =
        seq {
            yield view.Root
            yield! Typed.descendants view.Root
        }
        |> Seq.filter (fun node -> wanted node.Kind)
        |> Seq.toList

    Assert.NotEmpty expected
    Assert.Equal<IExprNode list>(expected, List.ofSeq found)
    Assert.Equal<int list>(expected |> List.map _.GetHashCode(), found |> Seq.map _.GetHashCode() |> Seq.toList)

[<Fact>]
let ``FCS returns the generated views that analyzer authors consume`` () =
    let source = "module M\nlet f (s: string) = System.String.IsNullOrEmpty s"
    let options = createProjectOptions [ source ] []
    let text = SourceText.ofString source

    let parse, results = parseAndCheckFileWith checker options.SourceFiles[0] 0 text options
    let syntax = parse.GetSyntaxView text
    Assert.Equal(
        [ "f (s: string)" ],
        Syntax.descendantsOfType<ISynBinding> syntax
        |> Seq.map _.SourceText
        |> Seq.toList
    )
    let typed = results.GetTypedView(parse, text) |> Option.get
    Assert.Equal(SyntaxKind.ParsedInputImplFile, (typed :?> IFSharpFile).Syntax.Kind)
    Assert.Equal<string option list>(
        [ Some "System.String.IsNullOrEmpty" ],
        Typed.descendantsOfType<IFSharpExprCall> typed
        |> Seq.map (fun call -> call.Member.TryFullName)
        |> Seq.toList
    )
