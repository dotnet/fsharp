namespace FSharp.Compiler.Service.Tests.HotReload

open System
open System.IO
open System.Reflection
open Microsoft.FSharp.Reflection
open Xunit

open Internal.Utilities.Library

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.EditAndContinue
open FSharp.Compiler.Text
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeBasics
open FSharp.Compiler.TypedTreeDiff
open FSharp.Compiler.TypedTreeOps

open FSharp.Compiler.Service.Tests.Common

module EncDebugInfo = FSharp.Compiler.EncMethodDebugInformation

type private DiffTestHarness(?otherOptions: string array) =
    let projectDir =
        let dir = Path.Combine(Path.GetTempPath(), "typed-tree-diff-tests", Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir) |> ignore
        dir

    let filePath = Path.Combine(projectDir, "Library.fs")
    let dllPath = Path.Combine(projectDir, "Test.dll")
    let projPath = Path.Combine(projectDir, "Test.fsproj")

    let checker =
        FSharpChecker.Create(
            keepAssemblyContents = true,
            keepAllBackgroundResolutions = false,
            keepAllBackgroundSymbolUses = false,
            enableBackgroundItemKeyStoreAndSemanticClassification = false,
            enablePartialTypeChecking = false,
            captureIdentifiersWhenParsing = false,
            useTransparentCompiler = FSharp.Test.CompilerAssertHelpers.UseTransparentCompiler
        )

    static let reflectionFlags =
        BindingFlags.Instance ||| BindingFlags.NonPublic ||| BindingFlags.Public

    static let tryGetTypedImplementationFilesTuple (projectResults: FSharpCheckProjectResults) =
        let resultsType = typeof<FSharpCheckProjectResults>

        match resultsType.GetProperty("TypedImplementationFiles", reflectionFlags) with
        | null ->
            match resultsType.GetMethod("get_TypedImplementationFiles", reflectionFlags) with
            | null -> invalidOp "Could not resolve TypedImplementationFiles reflection accessors."
            | getter -> getter.Invoke(projectResults, [||])
        | property -> property.GetValue(projectResults)

    let args =
        Array.append (mkProjectCommandLineArgs(dllPath, [ filePath ])) (defaultArg otherOptions [||])

    let projectOptions =
        {
            checker.GetProjectOptionsFromCommandLineArgs(projPath, args) with
                SourceFiles = [| filePath |]
        }

    member _.Rewrite(source: string) =
        File.WriteAllText(filePath, source)
        Range.setTestSource filePath source

    member _.Compile() =
        checker.InvalidateAll()

        let projectResults =
            checker.ParseAndCheckProject(projectOptions)
            |> Async.RunSynchronouslyImmediate

        if projectResults.Diagnostics |> Array.exists (fun diagnostic -> diagnostic.Severity = FSharpDiagnosticSeverity.Error) then
            let errors =
                projectResults.Diagnostics
                |> Array.choose (fun diag ->
                    if diag.Severity = FSharpDiagnosticSeverity.Error then
                        Some diag.Message
                    else
                        None)

            failwithf "Compilation failed: %A" errors

        let tupleItems =
            tryGetTypedImplementationFilesTuple projectResults
            |> FSharpValue.GetTupleFields

        let tcGlobals = tupleItems[0] :?> FSharp.Compiler.TcGlobals.TcGlobals
        let implFiles = tupleItems[3] :?> CheckedImplFile list

        let matches (CheckedImplFile(qualifiedNameOfFile = qname)) =
            let text = qname.Text
            String.Equals(text, "Library.fs", StringComparison.Ordinal)
            || String.Equals(text, "Library", StringComparison.Ordinal)
            || String.Equals(text, "Test", StringComparison.Ordinal)

        let implFile =
            match List.tryFind matches implFiles with
            | Some impl -> impl
            | None ->
                match implFiles with
                | [ single ] -> single
                | _ ->
                    let names =
                        implFiles
                        |> List.map (fun (CheckedImplFile(qualifiedNameOfFile = qname)) -> qname.Text)

                    failwithf "Could not locate Library implementation file. Available files: %A" names

        tcGlobals, implFile

    member _.DiffWith (capabilities: EditAndContinueCapabilities) baseline updated =
        let tcGlobals, baselineImpl = baseline
        let _, updatedImpl = updated
        diffImplementationFile tcGlobals capabilities baselineImpl updatedImpl

    member this.Diff baseline updated =
        this.DiffWith EditAndContinueCapabilities.All baseline updated

    interface IDisposable with
        member _.Dispose() =
            try
                checker.InvalidateAll()
            with _ ->
                ()

            try
                Directory.Delete(projectDir, true)
            with _ ->
                ()

module private Sources =
    let moduleHeader = "module Library\n"

    let functionReturning value =
        $"{moduleHeader}let value () = {value}\n"

    let deeplySequentialFunction statementCount terminalValue =
        [
            yield moduleHeader + "let value () ="

            for index in 1..statementCount do
                yield $"    ignore {index}"

            yield $"    {terminalValue}"
        ]
        |> String.concat "\n"

    let matchingFunction =
        moduleHeader
        + "let value input =\n"
        + "    match input with\n"
        + "    | 0 -> 1\n"
        + "    | _ -> 2\n"

    let rec tryFindMatchExpression expression =
        match expression with
        | Expr.Match _ -> Some expression
        | Expr.Lambda(bodyExpr = body)
        | Expr.TyLambda(bodyExpr = body) -> tryFindMatchExpression body
        | Expr.Let(binding = TBind(expr = bindingExpr); bodyExpr = body) ->
            tryFindMatchExpression bindingExpr |> Option.orElseWith (fun () -> tryFindMatchExpression body)
        | Expr.LetRec(bindings = bindings; bodyExpr = body) ->
            bindings
            |> List.tryPick (fun (TBind(expr = bindingExpr)) -> tryFindMatchExpression bindingExpr)
            |> Option.orElseWith (fun () -> tryFindMatchExpression body)
        | _ -> None

    let genericParameterAttributeType =
        "[<System.AttributeUsage(System.AttributeTargets.GenericParameter)>]\n"
        + "type P(value: string) =\n"
        + "    inherit System.Attribute()\n"
        + "    member _.Value = value\n"

    /// Each yield nests the rest of the sequence in a continuation lambda.
    let longSequenceExpressionFunction yieldCount lastValue =
        [
            yield moduleHeader + "let value () ="
            yield "    seq {"

            for index in 1..yieldCount do
                yield $"        yield {index}"

            yield $"        yield {lastValue}"
            yield "    }"
        ]
        |> String.concat "\n"

    /// A left-nested sum: each addition nests in the first argument of the next one.
    let deeplyNestedFunction termCount terminalValue =
        let terms = List.replicate termCount "x" |> String.concat " + "
        $"{moduleHeader}let value (x: int) = {terms} + {terminalValue}\n"

    /// 'deep' nests 300 additions to the left, which is past the nesting depth that edit
    /// classification supports. 'transform' has two lambda occurrences: the List.map argument
    /// and the lambda nested inside it.
    let deepExpressionBesideClosures (step: int) =
        moduleHeader
        + "let deep (x: int) = x"
        + String.replicate 300 " + 1"
        + "\nlet transform (values: int list) =\n"
        + "    let offset = 1\n"
        + $"    values |> List.map (fun v -> List.map (fun u -> u + offset + v + {step}) [ v ] |> List.sum)\n"

    /// Builds a chain of `length` nodes that each nest the rest in their last child, as
    /// statement sequences, list literals and computation expression continuations do.
    let longExpressionChain (g: FSharp.Compiler.TcGlobals.TcGlobals) length (terminalValue: int) =
        let m = Range.range0
        let constant (value: int) = Expr.Const(Const.Int32 value, m, g.int_ty)
        let mutable chain = constant terminalValue

        for index in 1..length do
            chain <-
                match index % 3 with
                | 0 -> Expr.Sequential(constant index, chain, NormalSeq, m)
                | 1 -> Expr.Op(TOp.Tuple(TupInfo.Const false), [ g.int_ty; g.int_ty ], [ constant index; chain ], m)
                | _ -> Expr.App(constant index, g.int_ty, [], [ chain ], m)

        chain

    let replaceLambdaBody (body: Expr) (lambda: Expr) =
        match lambda with
        | Expr.Lambda(unique, ctorThisValue, baseValue, parameters, _, m, bodyType) ->
            Expr.Lambda(unique, ctorThisValue, baseValue, parameters, body, m, bodyType)
        | _ -> failwith "Expected the compiled function body to be a lambda."

    let firstBindingBody (CheckedImplFile(contents = contents)) =
        let rec tryFind contents =
            match contents with
            | ModuleOrNamespaceContents.TMDefs definitions -> definitions |> List.tryPick tryFind
            | ModuleOrNamespaceContents.TMDefLet(TBind(expr = body), _) -> Some body
            | ModuleOrNamespaceContents.TMDefRec(bindings = bindings) ->
                bindings
                |> List.tryPick (function
                    | ModuleOrNamespaceBinding.Binding(TBind(expr = body)) -> Some body
                    | ModuleOrNamespaceBinding.Module(_, nested) -> tryFind nested)
            | _ -> None

        match tryFind contents with
        | Some body -> body
        | None -> failwith "Could not locate a binding body in the compiled test input."

    let replaceBindingBodies replacement (CheckedImplFile(qualifiedName, signature, contents, hasEntryPoint, isScript, anonRecords, namedDebugPoints)) =
        let rec replaceBinding binding =
            match binding with
            | ModuleOrNamespaceBinding.Binding(TBind(var, _, debugPoint)) ->
                ModuleOrNamespaceBinding.Binding(TBind(var, replacement, debugPoint))
            | ModuleOrNamespaceBinding.Module(entity, contents) ->
                ModuleOrNamespaceBinding.Module(entity, replaceContents contents)

        and replaceContents contents =
            match contents with
            | ModuleOrNamespaceContents.TMDefs definitions ->
                definitions
                |> List.map replaceContents
                |> ModuleOrNamespaceContents.TMDefs
            | ModuleOrNamespaceContents.TMDefLet(TBind(var, _, debugPoint), bindingRange) ->
                ModuleOrNamespaceContents.TMDefLet(TBind(var, replacement, debugPoint), bindingRange)
            | ModuleOrNamespaceContents.TMDefRec(isRec, opens, tycons, bindings, definitionRange) ->
                ModuleOrNamespaceContents.TMDefRec(
                    isRec,
                    opens,
                    tycons,
                    bindings |> List.map replaceBinding,
                    definitionRange
                )
            | other -> other

        CheckedImplFile(
            qualifiedName,
            signature,
            replaceContents contents,
            hasEntryPoint,
            isScript,
            anonRecords,
            namedDebugPoints
        )

type TypedTreeDiffTests() =

    let assertRequiredCapabilities expected (result: TypedTreeDiffResult) =
        let actual = result.RequiredCapabilities |> List.map (fun capability -> capability.Name)
        Assert.Equal<string list>(expected, actual)

    /// Asserts that recompiling `before` gives no edits, then diffs `before` against `after`
    /// with every runtime capability granted.
    let diffEditWithAllCapabilities (harness: DiffTestHarness) (before: string) (after: string) =
        let compile declaration =
            harness.Rewrite(Sources.moduleHeader + declaration + "\n")
            harness.Compile()

        let baseline = compile before
        let unchanged = harness.DiffWith EditAndContinueCapabilities.All baseline (compile before)
        Assert.Empty(unchanged.SemanticEdits)
        Assert.Empty(unchanged.RudeEdits)
        harness.DiffWith EditAndContinueCapabilities.All baseline (compile after)

    let assertRestart (expectedKind: RudeEditKind) (result: TypedTreeDiffResult) =
        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = expectedKind)

    let assertSingleMethodBodyEdit (expectedMethod: string) (result: TypedTreeDiffResult) =
        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)
        Assert.Equal(expectedMethod, edit.Symbol.LogicalName)

    [<Theory>]
    [<InlineData("exception E of int", "exception E of string")>]
    [<InlineData("do printfn \"a\"", "do printfn \"b\"")>]
    [<InlineData("", "do printfn \"b\"")>]
    [<InlineData("do printfn \"a\"", "")>]
    [<InlineData("type C() = static member val P = 1 with get, set", "type C() = static member val P = 2 with get, set")>]
    member _.``edits to exception layout or one-time initialization require restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        let compile declaration =
            harness.Rewrite("module Library\nlet unchanged () = ()\n" + declaration + "\n")
            harness.Compile()

        let baseline = compile before
        let unchanged = harness.Diff baseline (compile before)
        Assert.Empty(unchanged.SemanticEdits)
        Assert.Empty(unchanged.RudeEdits)
        let changed = harness.Diff baseline (compile after)
        Assert.NotEmpty(changed.RudeEdits)

    [<Theory>]
    [<InlineData(false)>]
    [<InlineData(true)>]
    member _.``type identity fallback preserves cancellation`` (canceled: bool) =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.functionReturning "1")
        let tcGlobals, baselineImpl = harness.Compile()
        let failure: exn = if canceled then OperationCanceledException() else InvalidOperationException()

        let typeRef =
            match tcGlobals.obj_ty_noNulls with
            | AppTy tcGlobals (typeRef, _) ->
                { typeRef.Deref with
                    entity_typars = LazyWithContext.Create((fun _ -> raise failure), id)
                    entity_il_repr_cache = null }
                |> mkLocalTyconRef
            | _ -> failwith "Expected System.Object to have a named type."

        let expression = Expr.Op(TOp.ExnConstr typeRef, [], [], Range.range0)
        let updatedImpl = Sources.replaceBindingBodies expression baselineImpl
        let diff () = harness.Diff (tcGlobals, baselineImpl) (tcGlobals, updatedImpl)

        if canceled then
            let thrown = Assert.Throws<OperationCanceledException>(fun () -> diff () |> ignore)
            Assert.Same(failure, thrown)
        else
            let result = diff ()
            Assert.Empty(result.RudeEdits)
            let edit = Assert.Single(result.SemanticEdits)
            Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)

    [<Theory>]
    [<InlineData(false)>]
    [<InlineData(true)>]
    member _.``same-named base or interface swap across namespaces fails closed`` (isInterface: bool) =
        use harness = new DiffTestHarness()
        let declarations, implementation =
            if isInterface then
                "module First =\n    type Marker = interface end\nmodule Second =\n    type Marker = interface end\n", "interface {0}.Marker"
            else
                "module First =\n    type Base() = class end\nmodule Second =\n    type Base() = class end\n", "inherit {0}.Base()"

        let source (namespaceName: string) =
            "module Library\n" + declarations + "type Derived() =\n    " + System.String.Format(implementation, namespaceName) + "\n"

        harness.Rewrite(source "First")
        let baseline = harness.Compile()
        harness.Rewrite(source "Second")
        let updated = harness.Compile()
        let result = harness.Diff baseline updated

        // Display names coincide, but the emitted base and interface tokens differ.
        Assert.Contains(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.TypeLayoutChange)

    [<Theory>]
    [<InlineData("let first x y = x", "let first x y = y")>]
    [<InlineData("let pair x y = (x, y)", "let pair x y = (y, x)")>]
    [<InlineData("type C() = member _.M x y = x", "type C() = member _.M x y = y")>]
    member _.``inferred generic signature change requires restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness before after |> assertRestart RudeEditKind.SignatureChange

    [<Theory>]
    [<InlineData("let pair x y = (x, y)", "let pair x y = (x, y) |> id", "pair")>]
    [<InlineData("type C() = member _.M x y = x", "type C() = member _.M x y = id x", "M")>]
    member _.``inferred generic body edit stays a method body edit`` (before: string, after: string, expectedMethod: string) =
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness before after |> assertSingleMethodBodyEdit expectedMethod

    [<Theory>]
    [<InlineData("let f (x: string) = 1", "let f (x: string | null) = 1", "SignatureChange")>]
    [<InlineData("let f (x: string) : string = x", "let f (x: string) : string | null = x", "SignatureChange")>]
    [<InlineData("let f (x: list<string>) = 1", "let f (x: list<string | null>) = 1", "SignatureChange")>]
    [<InlineData("type R = { X: string }", "type R = { X: string | null }", "TypeLayoutChange")>]
    [<InlineData("type U = A of string", "type U = A of (string | null)", "TypeLayoutChange")>]
    [<InlineData("type C() =\n    [<DefaultValue>] val mutable F: string", "type C() =\n    [<DefaultValue>] val mutable F: string | null", "TypeLayoutChange")>]
    [<InlineData("type I = abstract M: string -> int", "type I = abstract M: (string | null) -> int", "TypeLayoutChange")>]
    member _.``nullable annotation change requires restart`` (before: string, after: string, expectedKind: string) =
        use harness = new DiffTestHarness([| "--checknulls+" |])
        let result = diffEditWithAllCapabilities harness before after
        Assert.Contains(result.RudeEdits, fun edit -> string edit.Kind = expectedKind)

    [<Fact>]
    member _.``body edit of a nullable-annotated function stays a method body edit`` () =
        use harness = new DiffTestHarness([| "--checknulls+" |])

        diffEditWithAllCapabilities
            harness
            "let f (x: string | null) = match x with null -> 0 | s -> s.Length"
            "let f (x: string | null) = match x with null -> 0 | s -> s.Length + 1"
        |> assertSingleMethodBodyEdit "f"

    [<Theory>]
    [<InlineData("type A = int", "type A = string")>]
    [<InlineData("type A = int\nlet f () = box Unchecked.defaultof<A>", "type A = string\nlet f () = box Unchecked.defaultof<A>")>]
    [<InlineData("type A = int\nlet f () = typeof<A>.Name", "type A = string\nlet f () = typeof<A>.Name")>]
    [<InlineData("type A = int\nlet f () = sizeof<A>", "type A = int64\nlet f () = sizeof<A>")>]
    [<InlineData("type Pair<'a> = 'a * 'a", "type Pair<'a> = 'a * int")>]
    member _.``abbreviation retarget requires restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness before after |> assertRestart RudeEditKind.TypeLayoutChange

    [<Fact>]
    member _.``nullable abbreviation retarget requires restart`` () =
        use harness = new DiffTestHarness([| "--checknulls+" |])

        diffEditWithAllCapabilities harness "type A = string" "type A = string | null"
        |> assertRestart RudeEditKind.TypeLayoutChange

    // IlxGen emits [In] and IsReadOnlyAttribute for an inref parameter, [Out] for an outref
    // parameter and modreq(InAttribute) for an inref return. A method body update keeps the old
    // Param rows, and a changed return signature adds a second MethodDef.
    [<Theory>]
    [<InlineData("type C() = member _.M(x: inref<int>) = x", "type C() = member _.M(x: byref<int>) = x")>]
    [<InlineData("type C() = member _.M(x: byref<int>) = x", "type C() = member _.M(x: inref<int>) = x")>]
    [<InlineData("type C() = member _.M(x: outref<int>) = x <- 1", "type C() = member _.M(x: byref<int>) = x <- 1")>]
    [<InlineData("let f (x: inref<int>) = x", "let f (x: byref<int>) = x")>]
    [<InlineData("type C() =\n    static let mutable v = 1\n    member _.M() : inref<int> = &v", "type C() =\n    static let mutable v = 1\n    member _.M() : byref<int> = &v")>]
    member _.``byref kind change requires restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness before after |> assertRestart RudeEditKind.SignatureChange

    [<Fact>]
    member _.``body edit of a member with an inref parameter stays a method body edit`` () =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities harness "type C() = member _.M(x: inref<int>) = x + 1" "type C() = member _.M(x: inref<int>) = x + 2"
        |> assertSingleMethodBodyEdit "M"

    [<Theory>]
    [<InlineData("[<Measure>] type m\n[<Measure>] type s\ntype A = float<m>\nlet f (x: A) = x", "[<Measure>] type m\n[<Measure>] type s\ntype A = float<s>\nlet f (x: A) = x")>]
    [<InlineData("[<Measure>] type m\n[<Measure>] type s\n[<Measure>] type q = m", "[<Measure>] type m\n[<Measure>] type s\n[<Measure>] type q = s")>]
    member _.``measure-only abbreviation retarget produces no edits`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        let result = diffEditWithAllCapabilities harness before after
        Assert.Empty(result.SemanticEdits)
        Assert.Empty(result.RudeEdits)

    [<Fact>]
    member _.``body edit beside an abbreviation stays a method body edit`` () =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities harness "type A = int\nlet f (x: A) = x + 1" "type A = int\nlet f (x: A) = x + 2"
        |> assertSingleMethodBodyEdit "f"

    [<Theory>]
    [<InlineData("let f = List.map ((+) 1)", "let f = List.map ((+) 2)")>]
    [<InlineData("let f : int -> int = id", "let f : int -> int = (fun x -> x + 1) >> id")>]
    [<InlineData("let f : int -> string = id >> string", "let f : int -> string = id >> fun x -> string x + \"!\"")>]
    member _.``function-typed module value initializer edit fails closed`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        let result = diffEditWithAllCapabilities harness before after
        Assert.Empty(result.SemanticEdits)

        Assert.Contains(
            result.RudeEdits,
            fun edit -> edit.Kind = RudeEditKind.Unsupported && edit.Symbol |> Option.exists (fun symbol -> symbol.LogicalName = "f")
        )

    [<Fact>]
    member _.``immediate lambda module value body edit stays a method body edit`` () =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities harness "let f = fun x -> x + 1" "let f = fun x -> x + 2"
        |> assertSingleMethodBodyEdit "f"

    [<Theory>]
    [<InlineData("let empty<'T> : 'T list = []", "let empty<'T> : 'T list = List.empty", "empty")>]
    [<InlineData("let typeName<'T> = typeof<'T>.Name", "let typeName<'T> = typeof<'T>.FullName", "typeName")>]
    member _.``type function body edit is a generic method body edit`` (before: string, after: string, expectedMethod: string) =
        use harness = new DiffTestHarness()
        let result = diffEditWithAllCapabilities harness before after
        assertSingleMethodBodyEdit expectedMethod result
        assertRequiredCapabilities [ "Baseline"; "GenericUpdateMethod" ] result

    [<Theory>]
    [<InlineData("let mutable counter = 0\ndo counter <- 5\nlet snapshot = counter", "let mutable counter = 0\nlet snapshot = counter\ndo counter <- 5")>]
    [<InlineData("let a = System.Console.ReadLine()\nlet b = System.Console.ReadLine()", "let b = System.Console.ReadLine()\nlet a = System.Console.ReadLine()")>]
    [<InlineData("module A =\n    let a = System.Console.ReadLine()\nmodule B =\n    let b = System.Console.ReadLine()", "module B =\n    let b = System.Console.ReadLine()\nmodule A =\n    let a = System.Console.ReadLine()")>]
    member _.``reordering module initialization requires restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness before after |> assertRestart RudeEditKind.Unsupported

    [<Theory>]
    [<InlineData("let a = System.Console.ReadLine()\nlet b = System.Console.ReadLine()", "let a = System.Console.ReadLine()\nlet c = 3\nlet b = System.Console.ReadLine()")>]
    [<InlineData("let a = 1\ndo printfn \"x\"", "let a = 1\nlet c = 3\ndo printfn \"x\"")>]
    [<InlineData("let a = 1\nlet b = 2", "let a = 1\nmodule M =\n    let c = 3\nlet b = 2")>]
    member _.``inserting a module value keeps the startup order of existing initializers`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        let result = diffEditWithAllCapabilities harness before after
        Assert.Empty(result.RudeEdits)
        Assert.NotEmpty(result.SemanticEdits)
        Assert.All(result.SemanticEdits, fun edit -> Assert.Equal(SemanticEditKind.Insert, edit.Kind))

    [<Theory>]
    [<InlineData("let a = 1\nlet f () = 2", "let f () = 2\nlet a = 1")>]
    [<InlineData("[<Literal>]\nlet A = 1\n[<Literal>]\nlet B = 2", "[<Literal>]\nlet B = 2\n[<Literal>]\nlet A = 1")>]
    member _.``moving a declaration that the module initializer does not run produces no edits`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        let result = diffEditWithAllCapabilities harness before after
        Assert.Empty(result.SemanticEdits)
        Assert.Empty(result.RudeEdits)

    [<Theory>]
    [<InlineData("let (|Even|Odd|) v = if v % 2 = 0 then Even else Odd\nlet classify v = match v with Even -> 1 | Odd -> 2")>]
    [<InlineData("let (|Even|Odd|) v = if v % 2 = 0 then Even else Odd\nlet kind = match 3 with Even -> 1 | Odd -> 2")>]
    [<InlineData("let (|P|_|) (v: int) = if v > 0 then Some v else None\nlet f a = match a with | P x -> x | _ -> 0")>]
    [<InlineData("let (|Even|Odd|) v = if v % 2 = 0 then Even else Odd\nlet f () = List.map (fun v -> match v with Even -> 1 | Odd -> 2) [ 1; 2 ]")>]
    [<InlineData("type A = int\nlet f () = (Unchecked.defaultof<A>).ToString()")>]
    member _.``recompiling unchanged code with generated locals produces no edits`` (source: string) =
        // Asserts inside the helper that the unchanged recompile has no edits.
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness source source |> ignore

    [<Fact>]
    member _.``body edit beside generated locals stays a method body edit`` () =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities
            harness
            "let (|Even|Odd|) v = if v % 2 = 0 then Even else Odd\nlet classify v = match v with Even -> 1 | Odd -> 2"
            "let (|Even|Odd|) v = if v % 2 = 0 then Even else Odd\nlet classify v = match v with Even -> 1 | Odd -> 3"
        |> assertSingleMethodBodyEdit "classify"

    [<Fact>]
    member _.``swapping active pattern results stays a method body edit`` () =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities
            harness
            "let (|P|_|) (v: int) = if v > 0 then Some v else None\nlet f a b = match a, b with | P x, P y -> x - y | _ -> 0"
            "let (|P|_|) (v: int) = if v > 0 then Some v else None\nlet f a b = match a, b with | P y, P x -> x - y | _ -> 0"
        |> assertSingleMethodBodyEdit "f"

    [<Theory>]
    [<InlineData("[<System.Obsolete>]\nmodule M =\n    let f () = 1", "module M =\n    let f () = 1")>]
    [<InlineData("module private M =\n    let f () = 1", "module M =\n    let f () = 1")>]
    [<InlineData("[<AutoOpen>]\nmodule M =\n    let f () = 1", "module M =\n    let f () = 1")>]
    member _.``module attribute or access change requires restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness before after |> assertRestart RudeEditKind.TypeLayoutChange

    [<Fact>]
    member _.``added module is a type insert gated on the runtime capability`` () =
        use harness = new DiffTestHarness()
        let before = "let g () = 1"
        let after = "let g () = 1\nmodule M =\n    begin end"
        let withAllCapabilities = diffEditWithAllCapabilities harness before after
        Assert.Empty(withAllCapabilities.RudeEdits)
        let insert = Assert.Single(withAllCapabilities.SemanticEdits)
        Assert.Equal(SemanticEditKind.Insert, insert.Kind)
        Assert.Contains("NewTypeDefinition", withAllCapabilities.RequiredCapabilities |> List.map _.Name)

        harness.Rewrite(Sources.moduleHeader + before + "\n")
        let baseline = harness.Compile()
        harness.Rewrite(Sources.moduleHeader + after + "\n")
        let baselineOnly = harness.DiffWith EditAndContinueCapabilities.BaselineOnly baseline (harness.Compile())
        Assert.Empty(baselineOnly.SemanticEdits)
        Assert.Contains(baselineOnly.RudeEdits, fun edit -> edit.Kind = RudeEditKind.NotSupportedByRuntime)

    [<Theory>]
    [<InlineData("type I<'T> = interface end", "type I<'U> = interface end", "TypeLayoutChange")>]
    [<InlineData("type C<[<P(\"a\")>] 'T>() = class end", "type C<[<P(\"b\")>] 'T>() = class end", "TypeLayoutChange")>]
    [<InlineData("type C<'T>() = class end", "type C<[<P(\"a\")>] 'T>() = class end", "TypeLayoutChange")>]
    [<InlineData("type C<[<P(\"a\")>] 'T>() = member _.M() = 1", "type C<[<P(\"b\")>] 'T>() = member _.M() = 1", "TypeLayoutChange")>]
    [<InlineData("type I = abstract M<[<P(\"a\")>] 'T> : 'T -> int", "type I = abstract M<[<P(\"b\")>] 'T> : 'T -> int", "TypeLayoutChange")>]
    [<InlineData("type C<'K>() = member _.M<[<P(\"a\")>] 'T>(x: 'T) = x", "type C<'K>() = member _.M<[<P(\"b\")>] 'T>(x: 'T) = x", "SignatureChange")>]
    [<InlineData("let f<[<P(\"a\")>] 'T> (x: 'T) = x", "let f<[<P(\"b\")>] 'T> (x: 'T) = x", "SignatureChange")>]
    [<InlineData("let f<'T> (x: 'T) = x", "let f<[<P(\"a\")>] 'T> (x: 'T) = x", "SignatureChange")>]
    member _.``generic parameter name or attribute change requires restart with every runtime capability``
        (before: string, after: string, expectedKind: string)
        =
        // ChangeCustomAttributes is granted, but the delta writer emits no GenericParam rows.
        Assert.Contains("ChangeCustomAttributes", EditAndContinueCapabilities.AllNames)
        use harness = new DiffTestHarness()

        let result =
            diffEditWithAllCapabilities harness (Sources.genericParameterAttributeType + before) (Sources.genericParameterAttributeType + after)

        Assert.Contains(result.RudeEdits, fun edit -> string edit.Kind = expectedKind)

    [<Theory>]
    [<InlineData("type C<[<P(\"a\")>] 'T>() = member _.M(x: 'T, n: int) = n + 1", "type C<[<P(\"a\")>] 'T>() = member _.M(x: 'T, n: int) = n + 2", "M")>]
    [<InlineData("type C() = member _.M<[<P(\"a\")>] 'T>(x: 'T, n: int) = n + 1", "type C() = member _.M<[<P(\"a\")>] 'T>(x: 'T, n: int) = n + 2", "M")>]
    [<InlineData("let f<[<P(\"a\")>] 'T> (x: 'T) (n: int) = n + 1", "let f<[<P(\"a\")>] 'T> (x: 'T) (n: int) = n + 2", "f")>]
    member _.``body edit beside generic parameter attributes stays a method body edit``
        (before: string, after: string, expectedMethod: string)
        =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities harness (Sources.genericParameterAttributeType + before) (Sources.genericParameterAttributeType + after)
        |> assertSingleMethodBodyEdit expectedMethod

    [<Theory>]
    [<InlineData("type I<[<Measure>] 'u> = interface end", "type I<[<Measure>] 'v> = interface end")>]
    [<InlineData("type A<'T> = 'T list", "type A<'U> = 'U list")>]
    member _.``generic parameter rename that emits no GenericParam row produces no edits`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        let result = diffEditWithAllCapabilities harness before after
        Assert.Empty(result.SemanticEdits)
        Assert.Empty(result.RudeEdits)

    [<Fact>]
    member _.``renaming a user local stays a method body edit`` () =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities harness "let f x = let a = x + 1 in a * 2" "let f x = let b = x + 1 in b * 2"
        |> assertSingleMethodBodyEdit "f"

    [<Fact>]
    member _.``unchanged file produces no edits`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.functionReturning "1")
        let baseline = harness.Compile()
        harness.Rewrite(Sources.functionReturning "1")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Empty(result.RudeEdits)
        assertRequiredCapabilities [] result

    [<Fact>]
    member _.``reference-equal implementation file uses fast path`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.functionReturning "1")
        let baseline = harness.Compile()

        let result = harness.Diff baseline baseline

        Assert.Empty(result.SemanticEdits)
        Assert.Empty(result.RudeEdits)

    [<Fact>]
    member _.``long statement sequence edit stays a method body edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.deeplySequentialFunction 600 1)
        let baseline = harness.Compile()
        Assert.Empty((harness.Diff baseline (harness.Compile())).SemanticEdits)
        harness.Rewrite(Sources.deeplySequentialFunction 600 2)

        harness.Diff baseline (harness.Compile()) |> assertSingleMethodBodyEdit "value"

    [<Fact>]
    member _.``long computation expression edit stays a method body edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.longSequenceExpressionFunction 400 0)
        let baseline = harness.Compile()
        Assert.Empty((harness.Diff baseline (harness.Compile())).SemanticEdits)
        harness.Rewrite(Sources.longSequenceExpressionFunction 400 1)

        harness.Diff baseline (harness.Compile()) |> assertSingleMethodBodyEdit "value"

    [<Fact>]
    member _.``long expression chain edit stays a method body edit without exhausting the stack`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.functionReturning "1")
        let tcGlobals, baselineImpl = harness.Compile()
        let functionBody = Sources.firstBindingBody baselineImpl

        let withChainEndingIn terminalValue =
            let chain = Sources.longExpressionChain tcGlobals 100_000 terminalValue
            tcGlobals, Sources.replaceBindingBodies (Sources.replaceLambdaBody chain functionBody) baselineImpl

        harness.Diff (withChainEndingIn 1) (withChainEndingIn 2)
        |> assertSingleMethodBodyEdit "value"

    [<Fact>]
    member _.``deep expression identity fails closed before exhausting the process stack`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.deeplyNestedFunction 600 1)
        let baseline = harness.Compile()
        harness.Rewrite(Sources.deeplyNestedFunction 600 2)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.Unsupported, rudeEdit.Kind)

    [<Fact>]
    member _.``edit beside an expression past the depth budget requires restart`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.deepExpressionBesideClosures 0)
        let baseline = harness.Compile()
        harness.Rewrite(Sources.deepExpressionBesideClosures 1)

        let result = harness.Diff baseline (harness.Compile())

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.Unsupported, rudeEdit.Kind)
        Assert.Equal("Expression identity exceeded the supported nesting depth.", rudeEdit.Message)

    [<Fact>]
    member _.``baseline debug information keeps sibling closures beside an expression past the depth budget`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.deepExpressionBesideClosures 0)
        let tcGlobals, implFile = harness.Compile()

        let transform =
            collectMemberDebugInfoInputs tcGlobals implFile
            |> List.find (fun input -> input.Symbol.LogicalName = "transform")

        Assert.Equal(2, transform.LambdaOccurrences.Length)

        // The rows that the flag-on compile hands to the portable PDB writer.
        let rows =
            EncDebugInfo.computeMethodCustomDebugInfoRows tcGlobals [ implFile ] Map.empty

        let lambdaMap =
            rows["transform"]
            |> List.filter (fun row -> row.KindGuid = EncDebugInfo.PortableCustomDebugInfoKinds.encLambdaAndClosureMap)
            |> Assert.Single

        let _, closures, lambdas = EncDebugInfo.deserializeLambdaMap lambdaMap.Blob
        Assert.Equal(2, lambdas.Length)
        Assert.Equal(2, closures.Length)

    /// Ordinals and parent chains name closures in the debug information, so the walk must
    /// visit lambda occurrences in source order: the function before its arguments, a binding
    /// before its body, loop operands and match targets in order, and a lambda before the
    /// lambdas inside it.
    [<Fact>]
    member _.``lambda occurrences keep source order and parent chains`` () =
        use harness = new DiffTestHarness()

        harness.Rewrite(
            Sources.moduleHeader
            + "let ordered (values: int list) =\n"
            + "    let offset = 1\n"
            + "    let mapped = values |> List.map (fun v -> v + offset)\n"
            + "    let nested = List.map (fun v -> List.map (fun u -> u + v) [ v ]) mapped\n"
            + "    for items in nested do\n"
            + "        List.iter (fun u -> ignore (u + offset)) items\n"
            + "    let rec count n = if n = 0 then 0 else List.sumBy (fun v -> v + n) mapped + count (n - 1)\n"
            + "    match mapped with\n"
            + "    | [] -> List.sumBy (fun v -> v * 2) values + count 1\n"
            + "    | _ -> List.sumBy (fun v -> v + offset) values\n"
        )

        let tcGlobals, implFile = harness.Compile()

        let ordered =
            collectMemberDebugInfoInputs tcGlobals implFile
            |> List.find (fun input -> input.Symbol.LogicalName = "ordered")

        let occurrences =
            ordered.LambdaOccurrences
            |> List.map (fun occurrence -> occurrence.Range.StartLine, occurrence.Id.Ordinal, occurrence.Id.ParentChain)

        Assert.Equal<(int * int * int list) list>(
            [
                4, 0, []
                5, 1, []
                5, 2, [ 1 ]
                7, 3, []
                8, 4, []
                8, 5, [ 4 ]
                10, 6, []
                11, 7, []
            ],
            occurrences
        )

    [<Fact>]
    member _.``deep decision tree identity fails closed before exhausting the process stack`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.matchingFunction)
        let tcGlobals, baselineImpl = harness.Compile()

        let matchExpression =
            let rec tryFindInContents contents =
                match contents with
                | ModuleOrNamespaceContents.TMDefs definitions -> definitions |> List.tryPick tryFindInContents
                | ModuleOrNamespaceContents.TMDefLet(TBind(expr = body), _) -> Sources.tryFindMatchExpression body
                | ModuleOrNamespaceContents.TMDefRec(bindings = bindings) ->
                    bindings
                    |> List.tryPick (function
                        | ModuleOrNamespaceBinding.Binding(TBind(expr = body)) -> Sources.tryFindMatchExpression body
                        | ModuleOrNamespaceBinding.Module(_, nested) -> tryFindInContents nested)
                | _ -> None

            let (CheckedImplFile(contents = contents)) = baselineImpl

            match tryFindInContents contents with
            | Some expression -> expression
            | None -> failwith "Could not locate the match expression in the compiled test input."

        let deepMatchExpression =
            match matchExpression with
            | Expr.Match(debugPoint, inputRange, decision, targets, fullRange, exprType) ->
                let switchInput, switchRange =
                    match decision with
                    | TDSwitch(input, _, _, range) -> input, range
                    | _ -> failwith "Expected the compiled match expression to contain a decision-tree switch."

                let mutable deepDecision = decision

                for _ in 1..600 do
                    deepDecision <- TDSwitch(switchInput, [], Some deepDecision, switchRange)

                Expr.Match(debugPoint, inputRange, deepDecision, targets, fullRange, exprType)
            | _ -> failwith "Expected a match expression."

        let updatedImpl = Sources.replaceBindingBodies deepMatchExpression baselineImpl
        let result = harness.Diff (tcGlobals, baselineImpl) (tcGlobals, updatedImpl)

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.Unsupported, rudeEdit.Kind)

    [<Fact>]
    member _.``cyclic expression link fails closed`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.functionReturning "1")
        let tcGlobals, baselineImpl = harness.Compile()
        let expressionRef: Expr ref = ref Unchecked.defaultof<Expr>
        let cyclicExpression = Expr.Link expressionRef
        expressionRef.Value <- cyclicExpression
        let updatedImpl = Sources.replaceBindingBodies cyclicExpression baselineImpl

        let result = harness.Diff (tcGlobals, baselineImpl) (tcGlobals, updatedImpl)

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.Unsupported, rudeEdit.Kind)

    [<Fact>]
    member _.``method body update produces semantic edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.functionReturning "1")
        let baseline = harness.Compile()
        harness.Rewrite(Sources.functionReturning "2")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        let edit = Assert.Single(result.SemanticEdits)
        Assert.Empty(result.RudeEdits)
        Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)
        Assert.Equal("value", edit.Symbol.LogicalName)
        assertRequiredCapabilities [ "Baseline" ] result

    [<Fact>]
    member _.``signature change produces rude edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\nlet value (x: int) = x\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\nlet value (x: string) = x.Length\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.SignatureChange, rudeEdit.Kind)

    [<Fact>]
    member _.``adding module function produces insert edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\nlet existing () = 1\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\nlet existing () = 1\nlet added () = 2\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits |> List.filter (fun edit -> edit.Symbol.LogicalName = "added"))
        Assert.Equal(SemanticEditKind.Insert, edit.Kind)
        // IlxGen emits 'added' as a static method with no field, so no field capability is needed.
        assertRequiredCapabilities [ "Baseline"; "AddMethodToExistingType" ] result

    /// IlxGen emits a type function as a generic method with no field and no accessor.
    [<Theory>]
    [<InlineData("let empty<'T> : 'T list = []")>]
    [<InlineData("let typeName<'T> = typeof<'T>.Name")>]
    member _.``adding a type function requires only the method capabilities`` (declaration: string) =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\nlet existing () = 1\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\nlet existing () = 1\n" + declaration + "\n")
        let updated = harness.Compile()

        let methodOnly =
            EditAndContinueCapabilities.Parse [ "Baseline"; "AddMethodToExistingType"; "GenericAddMethodToExistingType" ]

        let result = harness.DiffWith methodOnly baseline updated
        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.Insert, edit.Kind)
        assertRequiredCapabilities [ "Baseline"; "AddMethodToExistingType"; "GenericAddMethodToExistingType" ] result

        let nonGeneric =
            EditAndContinueCapabilities.Parse [ "Baseline"; "AddMethodToExistingType"; "AddStaticFieldToExistingType" ]

        let result = harness.DiffWith nonGeneric baseline updated
        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("GenericAddMethodToExistingType", rudeEdit.Message)

    /// A value that IlxGen stores in a static field still needs the field capability, including a
    /// function-typed value.
    [<Theory>]
    [<InlineData("let newValue = System.DateTime.Now.Ticks")>]
    [<InlineData("let addOne : int list -> int list = List.map ((+) 1)")>]
    member _.``adding a field-backed module value without the field capability names it`` (declaration: string) =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\nlet existing () = 1\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\nlet existing () = 1\n" + declaration + "\n")
        let updated = harness.Compile()

        let methodOnly =
            EditAndContinueCapabilities.Parse [ "Baseline"; "AddMethodToExistingType"; "GenericAddMethodToExistingType" ]

        let result = harness.DiffWith methodOnly baseline updated
        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("AddStaticFieldToExistingType", rudeEdit.Message)

    [<Fact>]
    member _.``deleting module function produces declaration-removed rude edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\nlet kept () = 1\nlet removed () = 2\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\nlet kept () = 1\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.DeclarationRemoved, rudeEdit.Kind)
        Assert.Equal(Some "removed", rudeEdit.Symbol |> Option.map (fun symbol -> symbol.LogicalName))

    [<Fact>]
    member _.``record layout change produces type-layout rude edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\ntype State = { Count: int }\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\ntype State = { Count: int; Extra: int }\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Contains(
            result.RudeEdits,
            fun rudeEdit ->
                rudeEdit.Kind = RudeEditKind.TypeLayoutChange
                && (rudeEdit.Symbol |> Option.exists (fun symbol -> symbol.LogicalName = "State"))
        )

    [<Fact>]
    member _.``logical-name arity keeps generic and non-generic entities distinct`` () =
        use harness = new DiffTestHarness()

        let baselineSource = """
module Library
type Expr = | NonGeneric of int
type Expr<'T> = | Generic of value: 'T
"""

        let updatedSource = """
module Library
type Expr = | NonGeneric of int
type Expr<'T> = | Generic of value: 'T * extra: 'T option
"""

        harness.Rewrite(baselineSource)
        let baseline = harness.Compile()
        harness.Rewrite(updatedSource)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Contains(
            result.RudeEdits,
            fun rudeEdit ->
                rudeEdit.Kind = RudeEditKind.TypeLayoutChange
                && (rudeEdit.Symbol |> Option.exists (fun symbol -> symbol.LogicalName = "Expr`1"))
        )

        Assert.DoesNotContain(
            result.RudeEdits,
            fun rudeEdit ->
                rudeEdit.Kind = RudeEditKind.TypeLayoutChange
                && (rudeEdit.Symbol |> Option.exists (fun symbol -> symbol.LogicalName = "Expr"))
        )

    [<Fact>]
    member _.``compiled type identity distinguishes equal display names`` () =
        use harness = new DiffTestHarness()

        let baselineSource = """
module Library
module A =
    type C() = class end
module B =
    type C() = class end
let value (x: A.C) = x
"""

        let updatedSource = baselineSource.Replace("(x: A.C)", "(x: B.C)")
        harness.Rewrite(baselineSource)
        let baseline = harness.Compile()
        harness.Rewrite(updatedSource)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.SignatureChange)

    [<Fact>]
    member _.``match decision-tree change produces method body edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\nlet value x = match x with | 0 -> 1 | _ -> 2\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\nlet value x = match x with | 1 -> 1 | _ -> 2\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        Assert.Contains(result.SemanticEdits, fun edit -> edit.Kind = SemanticEditKind.MethodBody)

    [<Fact>]
    member _.``body identity does not trust colliding diagnostic hashes`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.functionReturning "\"mvaxuhep\"")
        let baseline = harness.Compile()
        harness.Rewrite(Sources.functionReturning "\"erytcfml\"")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        Assert.Contains(result.SemanticEdits, fun edit -> edit.Kind = SemanticEditKind.MethodBody)

    [<Fact>]
    member _.``member accessibility change fails closed`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\ntype C() = member private _.M() = 1\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\ntype C() = member _.M() = 1\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.SignatureChange)

    [<Fact>]
    member _.``type parameter constraint change fails closed`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\ntype I<'T when 'T :> System.IDisposable> = interface end\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\ntype I<'T when 'T :> System.IComparable> = interface end\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.TypeLayoutChange)

    [<Fact>]
    member _.``parameter attribute change fails closed`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\nlet value ([<System.Runtime.InteropServices.In>] x: int) = x\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\nlet value ([<System.Runtime.InteropServices.Out>] x: int) = x\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.Unsupported)

    [<Fact>]
    member _.``method generic arity excludes enclosing type parameters`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\ntype C<'T>() = member _.M<'U>(x: 'U) = 1\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\ntype C<'T>() = member _.M<'U>(x: 'U) = 2\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits |> List.filter (fun edit -> edit.Symbol.LogicalName = "M"))
        Assert.Equal(Some 1, edit.Symbol.GenericArity)
        assertRequiredCapabilities [ "Baseline"; "GenericUpdateMethod" ] result

    [<Fact>]
    member _.``attribute and parameter updates report their runtime capabilities`` () =
        use harness = new DiffTestHarness()

        harness.Rewrite(
            "module Library\n[<System.Obsolete(\"old\")>]\nlet value (oldName: int) = oldName + 1\n"
        )

        let baseline = harness.Compile()

        harness.Rewrite(
            "module Library\n[<System.Obsolete(\"new\")>]\nlet value (newName: int) = newName + 1\n"
        )

        let updated = harness.Compile()
        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        Assert.Single(result.SemanticEdits) |> ignore

        assertRequiredCapabilities
            [
                "Baseline"
                "ChangeCustomAttributes"
                "UpdateParameters"
            ]
            result


    [<Theory>]
    [<InlineData("type I = abstract M: int -> int", "type I = abstract M: string -> int")>]
    [<InlineData("type I = interface end", "type I = abstract M: int -> int")>]
    [<InlineData("type I = abstract M: int -> int", "type I = interface end")>]
    [<InlineData("[<AbstractClass>] type C() = abstract M: int -> int", "[<AbstractClass>] type C() = abstract M: string -> int")>]
    [<InlineData("type I = abstract M: x: int -> int", "type I = abstract M: y: int -> int")>]
    member _.``abstract member metadata change fails closed`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.moduleHeader + before)
        let baseline = harness.Compile()
        harness.Rewrite(Sources.moduleHeader + after)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.TypeLayoutChange)

    [<Theory>]
    [<InlineData("member _.M([<System.ParamArray>] xs: int[]) = xs.Length", "member _.M(xs: int[]) = xs.Length")>]
    member _.``parameter attribute change fails closed`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.moduleHeader + "type C() = " + before)
        let baseline = harness.Compile()
        harness.Rewrite(Sources.moduleHeader + "type C() = " + after)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.Unsupported)

    [<Theory>]
    [<InlineData("type R = { [<field: System.Obsolete(\"before\")>] X: int }", "type R = { [<field: System.Obsolete(\"after\")>] X: int }")>]
    [<InlineData("type R = { [<property: System.Obsolete(\"before\")>] X: int }", "type R = { [<property: System.Obsolete(\"after\")>] X: int }")>]
    [<InlineData("type U = | [<System.Obsolete(\"before\")>] A of int | B", "type U = | [<System.Obsolete(\"after\")>] A of int | B")>]
    member _.``field property and union case attribute changes fail closed`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.moduleHeader + before)
        let baseline = harness.Compile()
        harness.Rewrite(Sources.moduleHeader + after)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.TypeLayoutChange)

    [<Fact>]
    member _.``unchanged abstract member metadata produces no edits`` () =
        use harness = new DiffTestHarness()
        let source = Sources.moduleHeader + "type I = abstract M: [<System.ParamArray>] xs: int[] -> int"
        harness.Rewrite(source)
        let baseline = harness.Compile()
        harness.Rewrite(source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Empty(result.RudeEdits)


    [<Theory>]
    [<InlineData("int[]")>]
    [<InlineData("int[,]")>]
    [<InlineData("byref<int>")>]
    [<InlineData("nativeptr<int>")>]
    [<InlineData("nativeptr<byte>")>]
    member _.``intrinsic parameter identities survive independent compilations`` (parameterType: string) =
        use harness = new DiffTestHarness()
        let source = Sources.moduleHeader + $"type C() = member _.M(x: {parameterType}) = ()"
        harness.Rewrite(source)
        let baseline = harness.Compile()
        harness.Rewrite(source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Empty(result.RudeEdits)

    [<Fact>]
    member _.``extension receiver rename reports parameter updates`` () =
        use harness = new DiffTestHarness()
        let source = "module Library\ntype C() = class end\nmodule Extensions =\n    type C with\n        member this.M(x: int) = x\n"
        harness.Rewrite(source)
        let baseline = harness.Compile()
        harness.Rewrite(source.Replace("member this.", "member that."))
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(Some 2, edit.Symbol.TotalArgCount)
        Assert.Equal(
            Some [ RuntimeTypeIdentity.NamedType("Library.C", []); RuntimeTypeIdentity.NamedType("System.Int32", []) ],
            edit.Symbol.ParameterTypeIdentities)
        Assert.Equal(Some "Library.Extensions", edit.ContainingEntity)
        assertRequiredCapabilities [ "Baseline"; "UpdateParameters" ] result

    [<Fact>]
    member _.``constructor parameter rename reports parameter updates`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.moduleHeader + "type C(before: int) = class end")
        let baseline = harness.Compile()
        harness.Rewrite(Sources.moduleHeader + "type C(after: int) = class end")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits |> List.filter (fun edit -> edit.Symbol.CompiledName = Some ".ctor"))
        Assert.Equal(Some 1, edit.Symbol.TotalArgCount)
        assertRequiredCapabilities [ "Baseline"; "UpdateParameters" ] result
