// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.AnalyzerPruningTests

open System
open System.Collections
open System.Collections.Generic
open System.IO
open System.IO.Enumeration
open System.Reflection
open FSharp.Analyzers
open FSharp.Compiler
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Service.Tests.Common
open FSharp.Compiler.Symbols
open FSharp.Compiler.Text
open FSharp.Test.Compiler
open Xunit

let private selective =
    [
        ExprKind.FSharpExprQuote
        ExprKind.FSharpExprObjectExpr
        ExprKind.FSharpExprTryWith
        ExprKind.FSharpExprTryFinally
        ExprKind.FSharpExprWhileLoop
        ExprKind.FSharpExprFastIntegerForLoop
        ExprKind.FSharpExprAddressOf
        ExprKind.FSharpExprAddressSet
        ExprKind.FSharpExprTypeTest
        ExprKind.FSharpExprDefaultValue
        ExprKind.FSharpExprNewArray
        ExprKind.FSharpExprILAsm
        ExprKind.FSharpExprTraitCall
        ExprKind.FSharpExprValueSet
        ExprKind.FSharpExprNewRecord
        ExprKind.FSharpExprNewAnonRecord
        ExprKind.FSharpExprAnonRecordGet
        ExprKind.FSharpExprNewUnionCase
        ExprKind.FSharpExprUnionCaseGet
        ExprKind.FSharpExprUnionCaseSet
        ExprKind.FSharpExprUnionCaseTag
        ExprKind.FSharpExprUnionCaseTest
        ExprKind.FSharpExprFSharpFieldGet
        ExprKind.FSharpExprFSharpFieldSet
        ExprKind.FSharpExprILFieldGet
        ExprKind.FSharpExprILFieldSet
        ExprKind.FSharpExprNewDelegate
        ExprKind.FSharpExprCoerce
        ExprKind.FSharpExprThisValue
        ExprKind.FSharpExprBaseValue
        ExprKind.FSharpExprNewObject
        ExprKind.FSharpObjectExprOverride
    ]

let private allKinds = Enum.GetValues(typeof<ExprKind>) :?> ExprKind array
let private kindCount = allKinds |> Array.map int |> Array.max |> (+) 1

let private masks =
    [
        for kind in selective do yield [ kind ]
        yield selective
        yield [ ExprKind.FSharpExprTryWith; ExprKind.FSharpExprConst ]
        yield [ ExprKind.FSharpExprQuote; ExprKind.FSharpImplementationFileDeclarationEntity ]
        yield [ ExprKind.FSharpExprObjectExpr; ExprKind.FSharpExprILFieldGet ]
        yield List.ofArray allKinds
    ]

let private snapshot (symbols: Dictionary<FSharpSymbol, int>) (expressions: Dictionary<FSharpExpr, int>) (node: IExprNode) =
    let values = ResizeArray<obj>()
    let access = BindingFlags.Public ||| BindingFlags.NonPublic
    let pending = Stack<obj>()
    let pushFields (fields: obj array) =
        for index in fields.Length - 1 .. -1 .. 0 do
            pending.Push fields[index]
    values.Add(box node.Kind)
    values.Add(box node.Span)
    match node with
    | :? AnalyzerProjection.TypedAdapter as adapter ->
        match adapter.Frame.Value with
        | :? FSharpExpr as expression -> pending.Push expression
        | _ -> ()
    | :? IFSharpSymbolUse as symbolUse -> values.Add(box symbolUse.Symbol.DisplayName)
    | _ -> ()

    while pending.Count <> 0 do
        let value = pending.Pop()
        match value with
        | null -> values.Add null
        | :? FSharpMemberOrFunctionOrValue as symbol ->
            match symbols.TryGetValue symbol with
            | true, identity -> values.Add(box ("reference", identity))
            | _ ->
                let identity = symbols.Count
                symbols.Add(symbol, identity)
                values.Add(box ("value", identity, symbol.DisplayName, symbol.CompiledName))
                let location = (symbol :> FSharpSymbol).DeclarationLocation
                values.Add(box (location, symbol.SignatureLocation, symbol.ImplementationLocation))
                pending.Push symbol.FullType
                values.Add(box (if symbol.IsModuleValueOrMember then symbol.XmlDocSig else ""))
                values.Add(box symbol.InlineAnnotation)
                match symbol.DeclaringEntity with
                | Some owner -> values.Add(box (owner.TryFullName, owner.CompiledName, owner.XmlDocSig))
                | None -> values.Add null
                for property in symbol.GetType().GetProperties() |> Array.sortBy _.Name do
                    if property.PropertyType = typeof<bool>
                       && property.Name.StartsWith("Is", StringComparison.Ordinal)
                       && property.GetIndexParameters().Length = 0 then
                        values.Add(box property.Name)
                        values.Add(property.GetValue symbol)
        | :? FSharpType as ty ->
            values.Add(box (ty.Format(FSharpDisplayContext.Empty), ty.IsFunctionType, ty.IsTupleType, ty.IsStructTupleType, ty.IsMeasureType))
            values.Add(box (ty.IsGenericParameter, ty.IsAbbreviation, ty.HasTypeDefinition, ty.IsAnonRecordType, ty.HasNullAnnotation))
        | :? FSharpEntity as entity ->
            values.Add(box (entity.TryFullName, entity.CompiledName, entity.XmlDocSig, entity.DeclarationLocation))
            values.Add(box (entity.IsFSharpModule, entity.IsNamespace, entity.IsFSharpAbbreviation, entity.IsValueType))
        | :? FSharpUnionCase as case ->
            values.Add(box (case.Name, case.CompiledName, case.XmlDocSig, case.DeclarationLocation))
            pending.Push case.ReturnType
        | :? FSharpField as field ->
            values.Add(box (field.Name, field.IsMutable, field.IsStatic, field.DeclarationLocation))
            pending.Push field.FieldType
        | :? FSharpSymbol as symbol ->
            values.Add(box (symbol.GetType().Name, symbol.DisplayName, symbol.DeclarationLocation, symbol.SignatureLocation))
        | :? FSharpExpr as expression ->
            match expressions.TryGetValue expression with
            | true, identity -> values.Add(box ("expression-reference", identity))
            | _ ->
                let identity = expressions.Count
                expressions.Add(expression, identity)
                values.Add(box ("expression", identity, expression.Range))
                pending.Push expression.Type
                pending.Push expression.E
        | :? Lazy<FSharpExpr list> -> ()
        | :? string -> values.Add value
        | :? IEnumerable as items ->
            values.Add(box "[")
            pending.Push "]"
            pushFields [| for item in items -> item |]
        | value ->
            let ty = value.GetType()
            if Microsoft.FSharp.Reflection.FSharpType.IsUnion(ty, access) then
                let case, fields = Microsoft.FSharp.Reflection.FSharpValue.GetUnionFields(value, ty, access)
                values.Add(box (case.DeclaringType.FullName, case.Tag))
                pushFields fields
            elif Microsoft.FSharp.Reflection.FSharpType.IsTuple ty then
                values.Add(box "(")
                pending.Push ")"
                pushFields (Microsoft.FSharp.Reflection.FSharpValue.GetTupleFields value)
            elif ty.Namespace = typeof<FSharpExpr>.Namespace then
                for property in ty.GetProperties() |> Array.sortByDescending _.Name do
                    if property.GetIndexParameters().Length = 0 then
                        pending.Push(property.GetValue value)
                        pending.Push property.Name
            else
                values.Add value
    values.ToArray()

let private compareView (view: AnalyzerProjection.View<IExprNode>) =
    for kinds in masks do
        let wanted = Array.zeroCreate kindCount
        for kind in kinds do wanted[int kind] <- true
        let collect prune =
            let found = ResizeArray<obj array>()
            let symbols = Dictionary<FSharpSymbol, int>()
            let expressions = Dictionary<FSharpExpr, int>(HashIdentity.Reference)
            view.Visit(wanted, (fun node -> found.Add(snapshot symbols expressions node)), pruneTyped = prune)
            found.ToArray()
        let pruned, complete = collect true, collect false
        Assert.True(pruned.Length = complete.Length, $"{kinds}: pruned {pruned.Length}, complete {complete.Length}")
        for index in 0 .. complete.Length - 1 do
            Assert.Equal<obj>(complete[index] :> seq<obj>, pruned[index] :> seq<obj>)

let private viewOfFile (contents: FSharpImplementationFileContents) =
    let data: AnalyzerProjection.FileData =
        {
            IsSignature = false
            Contents = lazy Some contents
            Signature = lazy (invalidOp "The comparison does not request signatures.")
            SymbolUses = lazy []
            NameOfOperators = lazy []
            OpenDeclarations = lazy []
        }
    let source = AnalyzerTree.Source(contents.FileName, lazy SourceText.ofString "")
    AnalyzerGeneratedProjection.fileView data source (lazy (invalidOp "The comparison does not request syntax."))

let private compareFile contents = compareView (viewOfFile contents)

let private checker = FSharpChecker.Create(keepAssemblyContents = true, projectCacheSize = 2)

let private compareProject (options: FSharpProjectOptions) =
    let results = checker.ParseAndCheckProject options |> Async.RunSynchronously
    Assert.Empty(results.Diagnostics |> Array.filter (fun error -> error.Severity = Diagnostics.FSharpDiagnosticSeverity.Error))
    for file in results.AssemblyContents.ImplementationFiles do compareFile file
    for file in results.GetOptimizedAssemblyContents().ImplementationFiles do compareFile file

[<Fact>]
let ``Selective typed traversal agrees with canonical FCS expression sources`` () =
    for factory in
        [
            ExprTests.Project1.createOptions
#if NETFRAMEWORK || !DEBUG
            // FSharpExprConvert overflows this project in Debug on .NET Core, as in ExprTests.
            ExprTests.ProjectStressBigExpressions.createOptions
#endif
            ExprTests.ProjectForWitnesses1.createOptions
            ExprTests.ProjectForWitnesses2.createOptions
            ExprTests.ProjectForWitnessesWithAndWithoutTraits.createOptions
            ExprTests.ProjectForWitnesses3.createOptions
            ExprTests.ProjectForWitnesses4.createOptions
        ] do
        compareProject (factory ())

[<Fact>]
let ``Promoted typed kinds retain canonical hits from language constructs`` () =
    let source =
        """module ProvenKinds
type Record = { mutable Field: int }
type Union = Case of int | Empty
exception Failure of int
type Base() = member _.Run() = 1
type Derived() =
    inherit Base()
    member _.RunBase() = base.Run()
type Self() as self =
    do ignore self
let records () =
    let value = { Field = 1 }
    value.Field <- 2
    value.Field
let unions value =
    match Case value with
    | Case result -> result
    | Empty -> 0
let anonymous () =
    let value = {| Field = 1 |}
    value.Field
let loops limit =
    let mutable total = 0
    while total < limit do total <- total + 1
    for index in 1 .. limit do total <- total + index
    total
let addresses () =
    let mutable value = 0
    let pointer = &value
    pointer <- 42
    value
let test (value: obj) =
    match value with
    | :? string as text -> text.Length
    | _ -> 0
let defaultValue () = Unchecked.defaultof<int>
let array () = [| 1; 2 |]
let ilFields () =
    let mutable options = System.Runtime.InteropServices.ComTypes.BIND_OPTS()
    options.cbStruct <- 1
    options.cbStruct
let ilSize () = (# "sizeof int32" : int #)
let inline traitCall (value: ^T) = ((^T) : (member Value: int) value)
let allocation () = System.Object()
let coercion (value: string) = value :> obj
let delegateValue () = System.Func<int>(fun () -> 42)
let objectValue () = { new System.IDisposable with member _.Dispose() = () }
let exceptionField (error: exn) =
    match error with
    | Failure value -> value
    | _ -> 0
"""
    let options = createProjectOptions [ source ] [ "--nowarn:9"; "--nowarn:42" ]
    let text = SourceText.ofString source
    let parse, results = parseAndCheckFileWith checker options.SourceFiles[0] 0 text options
    Assert.Empty(results.Diagnostics |> Array.filter (fun error -> error.Severity = Diagnostics.FSharpDiagnosticSeverity.Error))
    let root = results.GetTypedView(parse, text).Value
    let view = AnalyzerProjection.View<IExprNode>((root :?> AnalyzerProjection.TypedAdapter).Frame)
    let expected =
        selective
        |> List.filter (fun kind ->
            kind <> ExprKind.FSharpExprQuote
            && kind <> ExprKind.FSharpExprTryWith
            && kind <> ExprKind.FSharpExprTryFinally
            && kind <> ExprKind.FSharpExprUnionCaseTag
            && kind <> ExprKind.FSharpExprUnionCaseSet)
    for kind in expected do
        let wanted = Array.zeroCreate kindCount
        wanted[int kind] <- true
        let mutable hits = 0
        view.Visit(wanted, (fun _ -> hits <- hits + 1), pruneTyped = false)
        Assert.True(hits > 0, $"No canonical hit for {kind}.")
    compareView view

[<Fact>]
let ``Internal union operations retain their canonical typed kinds`` () =
    let source = "module Synthetic\ntype Union = Case of int\nlet value = Case 1"
    let options = createProjectOptions [ source ] []
    let text = SourceText.ofString source
    let _, results = parseAndCheckFileWith checker options.SourceFiles[0] 0 text options
    let case = results.PartialAssemblySignature.Entities[0].NestedEntities[0].UnionCases[0]
    let environment = (case :> FSharpSymbol).SymbolEnv
    let unionCase =
        match case.Item with
        | NameResolution.Item.UnionCase(Infos.UnionCaseInfo(_, unionCase), _) -> unionCase
        | _ -> failwith "Expected a union case."
    let m = case.DeclarationLocation
    let integer value = global.FSharp.Compiler.TypedTree.Expr.Const(global.FSharp.Compiler.TypedTree.Const.Int32 value, m, environment.g.int32_ty)
    let value =
        global.FSharp.Compiler.TypedTree.Expr.Op(global.FSharp.Compiler.TypedTree.TOp.UnionCase unionCase, [], [ integer 1 ], m)
    let operations =
        [
            ExprKind.FSharpExprUnionCaseTag, global.FSharp.Compiler.TypedTree.TOp.UnionCaseTagGet unionCase.TyconRef, [ value ]
            ExprKind.FSharpExprUnionCaseSet, global.FSharp.Compiler.TypedTree.TOp.UnionCaseFieldSet(unionCase, 0), [ value; integer 2 ]
        ]
    for kind, operation, arguments in operations do
        let expression = global.FSharp.Compiler.TypedTree.Expr.Op(operation, [], arguments, m)
        let signature =
            global.FSharp.Compiler.TypedTree.ModuleOrNamespaceType(
                global.FSharp.Compiler.TypedTree.ModuleOrNamespaceKind.Namespace true,
                Internal.Utilities.Collections.QueueList.empty,
                Internal.Utilities.Collections.QueueList.empty)
        let implementation =
            global.FSharp.Compiler.TypedTree.CheckedImplFile(
                Syntax.QualifiedNameOfFile(Syntax.Ident("Synthetic", m)), signature,
                global.FSharp.Compiler.TypedTree.TMDefDo(expression, m), false, false,
                global.FSharp.Compiler.TypedTree.StampMap [], Map.empty)
        let view = viewOfFile (FSharpImplementationFileContents(environment, implementation))
        let wanted = Array.zeroCreate kindCount
        wanted[int kind] <- true
        let mutable hits = 0
        view.Visit(wanted, (fun _ -> hits <- hits + 1), pruneTyped = false)
        Assert.Equal(1, hits)
        compareView view

let private familyRoot = Path.Combine(__SOURCE_DIRECTORY__, "..", "FSharp.Compiler.ComponentTests", "Analyzers", "Families")

let families: obj[] seq =
    seq {
        for family in Directory.GetDirectories familyRoot do
            if not (Path.GetFileName(family).StartsWith("_", StringComparison.Ordinal)) then
                yield [| box (Path.GetFileName family) |]
                for variant in Directory.GetDirectories family do
                    yield [| box (Path.Combine(Path.GetFileName family, Path.GetFileName variant)) |]
    }

[<Theory; MemberData(nameof families)>]
let ``Selective typed traversal agrees with analyzer family sources`` (name: string) =
    let directory = Path.Combine(familyRoot, name)
    let family = Path.Combine(familyRoot, name.Split(Path.DirectorySeparatorChar)[0])
    let files (directory: string) (pattern: string) =
        [|
            yield! Directory.GetFiles(directory, pattern)
            let includes = Path.Combine(directory, "Inputs.txt")
            if File.Exists includes then
                for relative in File.ReadAllLines includes do
                    let included = Path.GetFullPath(Path.Combine(directory, relative))
                    if FileSystemName.MatchesSimpleExpression(pattern.AsSpan(), (Path.GetFileName included).AsSpan()) then
                        yield included
        |]
        |> Array.sortBy Path.GetFileName
    let inputs pattern =
        match files directory pattern with
        | [||] -> files family pattern
        | files -> files
    let references =
        ([], inputs "Reference*.fs")
        ||> Array.fold (fun previous file ->
            let resource = Path.ChangeExtension(file, ".pure.json")
            let options =
                [
                    yield! previous
                    if File.Exists resource then yield $"--resource:{resource},{Path.GetFileName resource}"
                ]
            let library = compileLibrary (Path.GetFileNameWithoutExtension(file).Replace("Reference.", "", StringComparison.Ordinal) + ".dll") options (File.ReadAllText file)
            [ yield! previous; yield "-r:" + library ])
    let flags =
        [
            yield! references
            for path in inputs "Options.txt" do
                yield! File.ReadAllLines path |> Array.filter (String.IsNullOrWhiteSpace >> not)
        ]
    let defaults = createProjectOptions [ "module Placeholder" ] flags
    let sources =
        inputs "Cases*.fs*"
        |> Array.sortBy (fun file -> Path.ChangeExtension(Path.GetFileName file, null), file.EndsWith(".fs", StringComparison.Ordinal))
    compareProject { defaults with SourceFiles = sources }

[<Fact>]
let ``Selective expression nodes retain complete canonical navigation`` () =
    let root =
        AnalyzerTypedTests.root
            """module M
type First() =
    member _.Run() = try 1 with _ -> 2
let ignored () = 3
type Second() =
    member _.Run() = try 4 finally ()
module Nested =
    let quoted = <@ try 5 with _ -> 6 @>
    let objectValue = { new System.IDisposable with member _.Dispose() = try () finally () }
"""
    let view = AnalyzerProjection.View<IExprNode>((root :?> AnalyzerProjection.TypedAdapter).Frame)
    let wanted = Array.zeroCreate kindCount
    for kind in selective do wanted[int kind] <- true
    let collect prune =
        let found = ResizeArray<IExprNode>()
        view.Visit(wanted, found.Add, pruneTyped = prune)
        found.ToArray()
    let pruned, complete = collect true, collect false
    Assert.Equal(complete.Length, pruned.Length)
    for index in 0 .. complete.Length - 1 do
        Assert.Equal(complete[index], pruned[index])
        Assert.Equal(complete[index].GetHashCode(), pruned[index].GetHashCode())
        Assert.Contains(pruned[index], pruned[index].Parent.Value.Children)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``Selected expression symbols match canonical navigation`` navigationFirst =
    let root = AnalyzerTypedTests.root "module M\nlet quoted = <@ id <| 1 @>\n"
    let canonical () = Typed.descendantsOfType<IFSharpExprQuote> root |> Seq.exactlyOne
    if navigationFirst then canonical () |> ignore
    let view = AnalyzerProjection.View<IExprNode>((root :?> AnalyzerProjection.TypedAdapter).Frame)
    let wanted = Array.zeroCreate kindCount
    wanted[int ExprKind.FSharpExprQuote] <- true
    let found = ResizeArray<IExprNode>()
    view.Visit(wanted, found.Add)
    let selected = Assert.Single found
    let symbols node =
        [|
            for value in Typed.descendantsOfType<IFSharpExprLambda> node do yield value.Parameter :> IFSharpSymbol
            for value in Typed.descendantsOfType<IFSharpExprValue> node do yield value.Value :> IFSharpSymbol
        |]
    let selectedSymbols = symbols selected
    Assert.NotEmpty selectedSymbols
    GC.Collect()
    Assert.Equal<IFSharpSymbol>(selectedSymbols :> seq<_>, symbols (canonical ()) :> seq<_>)
