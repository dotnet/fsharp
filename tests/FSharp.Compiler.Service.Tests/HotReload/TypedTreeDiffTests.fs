namespace FSharp.Compiler.Service.Tests.HotReload

open System
open System.IO
open System.Reflection
open Microsoft.FSharp.Reflection
open FSharp.Compiler
open Xunit

open Internal.Utilities.Library

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.EditAndContinue
open FSharp.Compiler.Text
open FSharp.Compiler.Text.Range
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeBasics
open FSharp.Compiler.TypedTreeDiff
open FSharp.Compiler.TypedTreeOps

open FSharp.Compiler.Service.Tests.Common

// Internal (not private) so the closure-name-allocator tests can reuse the same
// compile-and-extract harness against real typed trees.
type internal DiffTestHarness(?otherOptions: string array) =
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

    let args =
        Array.append (mkProjectCommandLineArgs(dllPath, [ filePath ])) (defaultArg otherOptions [||])

    let projectOptions =
        { checker.GetProjectOptionsFromCommandLineArgs(projPath, args) with
            SourceFiles = [| filePath |] }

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
                |> Array.choose (fun diag -> if diag.Severity = FSharpDiagnosticSeverity.Error then Some diag.Message else None)
            failwithf "Compilation failed: %A" errors

        let implementation = projectResults.TypedImplementationFiles
        let tcGlobals = implementation.TcGlobals
        let implFiles = implementation.ImplementationFiles

        let matches (CheckedImplFile(qualifiedNameOfFile = qname)) =
            let text = qname.Text
            String.Equals(text, "Library.fs", StringComparison.Ordinal)
            || String.Equals(text, "Library", StringComparison.Ordinal)
            || String.Equals(text, "Test", StringComparison.Ordinal)

        let implFile =
            match List.tryFind matches implFiles with
            | Some impl -> impl
            // Single-file projects: accept whatever module name the source declares (e.g. a
            // multi-segment `module Library.Sub`), so tests can exercise non-default module paths.
            | None ->
                match implFiles with
                | [ single ] -> single
                | _ -> failwithf "Could not locate Library implementation file. Available files: %A" (implFiles |> List.map (fun (CheckedImplFile(qualifiedNameOfFile = qname)) -> qname.Text))

        tcGlobals, implFile

    /// Diffs with an explicit runtime capability set; addition classification depends on it.
    member _.DiffWith (capabilities: EditAndContinueCapabilities) baseline updated =
        let tcGlobals, baselineImpl = baseline
        let _, updatedImpl = updated
        diffImplementationFile tcGlobals capabilities baselineImpl updatedImpl

    /// Diffs with the conservative baseline-only capability set (the session default).
    member this.Diff baseline updated =
        this.DiffWith EditAndContinueCapabilities.BaselineOnly baseline updated

    interface IDisposable with
        member _.Dispose() =
            try checker.InvalidateAll() with _ -> ()
            try Directory.Delete(projectDir, true) with _ -> ()

[<CompilationRepresentation(CompilationRepresentationFlags.ModuleSuffix)>]
module private Sources =
    let moduleHeader = "module Library\n"

    let functionReturning value =
        $"{moduleHeader}let value () = {value}\n"

    let inlineFunction inlineKeyword =
        $"{moduleHeader}let {inlineKeyword}value x = x\n"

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

    let unionWithFields fieldText =
        $"{moduleHeader}type DU = | Case of {fieldText}\n"

    let deeplySequentialFunction statementCount terminalValue =
        [
            yield moduleHeader + "let value () ="

            for index in 1..statementCount do
                yield $"    ignore {index}"

            yield $"    {terminalValue}"
        ]
        |> String.concat "\n"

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

    /// Builds a chain of `length` nodes that each nest the rest in their last child, as
    /// statement sequences, list literals and computation expression continuations do.
    let longExpressionChain (g: FSharp.Compiler.TcGlobals.TcGlobals) length (terminalValue: int) =
        let m = range0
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

module TypedTreeDiffTests =

    [<Theory>]
    [<InlineData("exception E of int", "exception E of string")>]
    [<InlineData("do printfn \"a\"", "do printfn \"b\"")>]
    [<InlineData("", "do printfn \"b\"")>]
    [<InlineData("do printfn \"a\"", "")>]
    [<InlineData("type C() = static member val P = 1 with get, set", "type C() = static member val P = 2 with get, set")>]
    let ``edits to exception layout or one-time initialization require restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        let compile declaration =
            harness.Rewrite("module Library\nlet unchanged () = ()\n" + declaration + "\n")
            harness.Compile()

        let baseline = compile before
        let unchanged = harness.DiffWith EditAndContinueCapabilities.All baseline (compile before)
        Assert.Empty(unchanged.SemanticEdits)
        Assert.Empty(unchanged.RudeEdits)
        let changed = harness.DiffWith EditAndContinueCapabilities.All baseline (compile after)
        Assert.NotEmpty(changed.RudeEdits)

    let private assertRequiredCapabilities expected (result: TypedTreeDiffResult) =
        let actual = result.RequiredCapabilities |> List.map (fun capability -> capability.Name)
        Assert.Equal<string list>(expected, actual)

    [<Theory>]
    [<InlineData(false)>]
    [<InlineData(true)>]
    let ``type identity fallback preserves cancellation`` (canceled: bool) =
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

    /// Asserts that recompiling `before` gives no edits, then diffs `before` against `after`
    /// with every runtime capability granted.
    let private diffEditWithAllCapabilities (harness: DiffTestHarness) (before: string) (after: string) =
        let compile declaration =
            harness.Rewrite(Sources.moduleHeader + declaration + "\n")
            harness.Compile()

        let baseline = compile before
        let unchanged = harness.DiffWith EditAndContinueCapabilities.All baseline (compile before)
        Assert.Empty(unchanged.SemanticEdits)
        Assert.Empty(unchanged.RudeEdits)
        harness.DiffWith EditAndContinueCapabilities.All baseline (compile after)

    let private assertRestart (expectedKind: RudeEditKind) (result: TypedTreeDiffResult) =
        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = expectedKind)

    let private assertSingleMethodBodyEdit (expectedMethod: string) (result: TypedTreeDiffResult) =
        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)
        Assert.Equal(expectedMethod, edit.Symbol.LogicalName)

    [<Theory>]
    [<InlineData("let first x y = x", "let first x y = y")>]
    [<InlineData("let pair x y = (x, y)", "let pair x y = (y, x)")>]
    [<InlineData("type C() = member _.M x y = x", "type C() = member _.M x y = y")>]
    let ``inferred generic signature change requires restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness before after |> assertRestart RudeEditKind.SignatureChange

    [<Theory>]
    [<InlineData("let pair x y = (x, y)", "let pair x y = (x, y) |> id", "pair")>]
    [<InlineData("type C() = member _.M x y = x", "type C() = member _.M x y = id x", "M")>]
    let ``inferred generic body edit stays a method body edit`` (before: string, after: string, expectedMethod: string) =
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
    let ``nullable annotation change requires restart`` (before: string, after: string, expectedKind: string) =
        use harness = new DiffTestHarness([| "--checknulls+" |])
        let result = diffEditWithAllCapabilities harness before after
        Assert.Contains(result.RudeEdits, fun edit -> string edit.Kind = expectedKind)

    [<Fact>]
    let ``body edit of a nullable-annotated function stays a method body edit`` () =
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
    let ``abbreviation retarget requires restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness before after |> assertRestart RudeEditKind.TypeLayoutChange

    [<Fact>]
    let ``nullable abbreviation retarget requires restart`` () =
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
    let ``byref kind change requires restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness before after |> assertRestart RudeEditKind.SignatureChange

    [<Fact>]
    let ``body edit of a member with an inref parameter stays a method body edit`` () =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities harness "type C() = member _.M(x: inref<int>) = x + 1" "type C() = member _.M(x: inref<int>) = x + 2"
        |> assertSingleMethodBodyEdit "M"

    [<Theory>]
    [<InlineData("[<Measure>] type m\n[<Measure>] type s\ntype A = float<m>\nlet f (x: A) = x", "[<Measure>] type m\n[<Measure>] type s\ntype A = float<s>\nlet f (x: A) = x")>]
    [<InlineData("[<Measure>] type m\n[<Measure>] type s\n[<Measure>] type q = m", "[<Measure>] type m\n[<Measure>] type s\n[<Measure>] type q = s")>]
    let ``measure-only abbreviation retarget produces no edits`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        let result = diffEditWithAllCapabilities harness before after
        Assert.Empty(result.SemanticEdits)
        Assert.Empty(result.RudeEdits)

    [<Fact>]
    let ``body edit beside an abbreviation stays a method body edit`` () =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities harness "type A = int\nlet f (x: A) = x + 1" "type A = int\nlet f (x: A) = x + 2"
        |> assertSingleMethodBodyEdit "f"

    [<Theory>]
    [<InlineData("let f = List.map ((+) 1)", "let f = List.map ((+) 2)")>]
    [<InlineData("let f : int -> int = id", "let f : int -> int = (fun x -> x + 1) >> id")>]
    [<InlineData("let f : int -> string = id >> string", "let f : int -> string = id >> fun x -> string x + \"!\"")>]
    let ``function-typed module value initializer edit fails closed`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        let result = diffEditWithAllCapabilities harness before after
        Assert.Empty(result.SemanticEdits)

        Assert.Contains(
            result.RudeEdits,
            fun edit -> edit.Kind = RudeEditKind.Unsupported && edit.Symbol |> Option.exists (fun symbol -> symbol.LogicalName = "f")
        )

    [<Fact>]
    let ``immediate lambda module value body edit stays a method body edit`` () =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities harness "let f = fun x -> x + 1" "let f = fun x -> x + 2"
        |> assertSingleMethodBodyEdit "f"

    [<Theory>]
    [<InlineData("let empty<'T> : 'T list = []", "let empty<'T> : 'T list = List.empty", "empty")>]
    [<InlineData("let typeName<'T> = typeof<'T>.Name", "let typeName<'T> = typeof<'T>.FullName", "typeName")>]
    let ``type function body edit is a generic method body edit`` (before: string, after: string, expectedMethod: string) =
        use harness = new DiffTestHarness()
        let result = diffEditWithAllCapabilities harness before after
        assertSingleMethodBodyEdit expectedMethod result
        assertRequiredCapabilities [ "Baseline"; "GenericUpdateMethod" ] result

    [<Theory>]
    [<InlineData("let mutable counter = 0\ndo counter <- 5\nlet snapshot = counter", "let mutable counter = 0\nlet snapshot = counter\ndo counter <- 5")>]
    [<InlineData("let a = System.Console.ReadLine()\nlet b = System.Console.ReadLine()", "let b = System.Console.ReadLine()\nlet a = System.Console.ReadLine()")>]
    [<InlineData("module A =\n    let a = System.Console.ReadLine()\nmodule B =\n    let b = System.Console.ReadLine()", "module B =\n    let b = System.Console.ReadLine()\nmodule A =\n    let a = System.Console.ReadLine()")>]
    let ``reordering module initialization requires restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness before after |> assertRestart RudeEditKind.Unsupported

    [<Theory>]
    [<InlineData("let a = System.Console.ReadLine()\nlet b = System.Console.ReadLine()", "let a = System.Console.ReadLine()\nlet c = 3\nlet b = System.Console.ReadLine()")>]
    [<InlineData("let a = 1\ndo printfn \"x\"", "let a = 1\nlet c = 3\ndo printfn \"x\"")>]
    [<InlineData("let a = 1\nlet b = 2", "let a = 1\nmodule M =\n    let c = 3\nlet b = 2")>]
    let ``inserting a module value keeps the startup order of existing initializers`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        let result = diffEditWithAllCapabilities harness before after
        Assert.Empty(result.RudeEdits)
        Assert.NotEmpty(result.SemanticEdits)
        Assert.All(result.SemanticEdits, fun edit -> Assert.Equal(SemanticEditKind.Insert, edit.Kind))

    [<Theory>]
    [<InlineData("let a = 1\nlet f () = 2", "let f () = 2\nlet a = 1")>]
    [<InlineData("[<Literal>]\nlet A = 1\n[<Literal>]\nlet B = 2", "[<Literal>]\nlet B = 2\n[<Literal>]\nlet A = 1")>]
    let ``moving a declaration that the module initializer does not run produces no edits`` (before: string, after: string) =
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
    let ``recompiling unchanged code with generated locals produces no edits`` (source: string) =
        // Asserts inside the helper that the unchanged recompile has no edits.
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness source source |> ignore

    [<Fact>]
    let ``body edit beside generated locals stays a method body edit`` () =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities
            harness
            "let (|Even|Odd|) v = if v % 2 = 0 then Even else Odd\nlet classify v = match v with Even -> 1 | Odd -> 2"
            "let (|Even|Odd|) v = if v % 2 = 0 then Even else Odd\nlet classify v = match v with Even -> 1 | Odd -> 3"
        |> assertSingleMethodBodyEdit "classify"

    [<Fact>]
    let ``swapping active pattern results stays a method body edit`` () =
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
    let ``module attribute or access change requires restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        diffEditWithAllCapabilities harness before after |> assertRestart RudeEditKind.TypeLayoutChange

    [<Fact>]
    let ``added module is a type insert gated on the runtime capability`` () =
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
    let ``generic parameter name or attribute change requires restart with every runtime capability``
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
    let ``body edit beside generic parameter attributes stays a method body edit``
        (before: string, after: string, expectedMethod: string)
        =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities harness (Sources.genericParameterAttributeType + before) (Sources.genericParameterAttributeType + after)
        |> assertSingleMethodBodyEdit expectedMethod

    [<Theory>]
    [<InlineData("type I<[<Measure>] 'u> = interface end", "type I<[<Measure>] 'v> = interface end")>]
    [<InlineData("type A<'T> = 'T list", "type A<'U> = 'U list")>]
    let ``generic parameter rename that emits no GenericParam row produces no edits`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        let result = diffEditWithAllCapabilities harness before after
        Assert.Empty(result.SemanticEdits)
        Assert.Empty(result.RudeEdits)

    [<Fact>]
    let ``renaming a user local stays a method body edit`` () =
        use harness = new DiffTestHarness()

        diffEditWithAllCapabilities harness "let f x = let a = x + 1 in a * 2" "let f x = let b = x + 1 in b * 2"
        |> assertSingleMethodBodyEdit "f"

    [<Fact>]
    let ``unchanged file produces no edits`` () =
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
    let ``rude-edit symbol name is not module-prefix-doubled`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library.Sub\ntype State = { Count: int }\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library.Sub\ntype State = { Count: int; Extra: int }\n")
        let updated = harness.Compile()
        let result = harness.Diff baseline updated

        let names =
            (result.RudeEdits |> List.choose (fun e -> e.Symbol |> Option.map (fun s -> s.QualifiedName)))
            @ (result.SemanticEdits |> List.map (fun e -> e.Symbol.QualifiedName))

        // The State type lives in `module Library.Sub`, so its qualified name is "Library.Sub.State",
        // never the historically module-prefix-doubled "Library.Sub.Library.Sub.State".
        Assert.NotEmpty(names)
        Assert.All(names, fun n -> Assert.DoesNotContain("Library.Sub.Library.Sub", n))
        Assert.Contains("Library.Sub.State", names)

    [<Fact>]
    let ``long statement sequence edit stays a method body edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.deeplySequentialFunction 600 1)
        let baseline = harness.Compile()
        Assert.Empty((harness.Diff baseline (harness.Compile())).SemanticEdits)
        harness.Rewrite(Sources.deeplySequentialFunction 600 2)

        harness.Diff baseline (harness.Compile()) |> assertSingleMethodBodyEdit "value"

    [<Fact>]
    let ``long computation expression edit stays a method body edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.longSequenceExpressionFunction 400 0)
        let baseline = harness.Compile()
        Assert.Empty((harness.Diff baseline (harness.Compile())).SemanticEdits)
        harness.Rewrite(Sources.longSequenceExpressionFunction 400 1)

        harness.Diff baseline (harness.Compile()) |> assertSingleMethodBodyEdit "value"

    [<Fact>]
    let ``long expression chain edit stays a method body edit without exhausting the stack`` () =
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
    let ``deep expression identity fails closed before exhausting the process stack`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.deeplyNestedFunction 600 1)
        let baseline = harness.Compile()
        harness.Rewrite(Sources.deeplyNestedFunction 600 2)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.Unsupported, rudeEdit.Kind)

    /// Ordinals and parent chains name closures in the debug information, so the walk must
    /// visit lambda occurrences in source order: the function before its arguments, a binding
    /// before its body, loop operands and match targets in order, and a lambda before the
    /// lambdas inside it.
    [<Fact>]
    let ``lambda occurrences keep source order and parent chains`` () =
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
    let ``deep decision tree identity fails closed before exhausting the process stack`` () =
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
    let ``cyclic expression link fails closed`` () =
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
    let ``method body update produces semantic edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.functionReturning "1")
        let baseline = harness.Compile()
        harness.Rewrite(Sources.functionReturning "2")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Single(result.SemanticEdits) |> ignore
        Assert.Empty(result.RudeEdits)
        let edit = result.SemanticEdits[0]
        Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)
        Assert.Equal("value", edit.Symbol.LogicalName)
        assertRequiredCapabilities [ "Baseline" ] result

    [<Fact>]
    let ``field-backed module value initializer update fails closed`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\nlet existingValue = 1\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\nlet existingValue = 2\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.Unsupported, rudeEdit.Kind)
        Assert.Equal(Some "existingValue", rudeEdit.Symbol |> Option.map (fun symbol -> symbol.LogicalName))

    [<Fact>]
    let ``match decision-tree change produces method body edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\nlet value x = match x with | 0 -> 1 | _ -> 2\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\nlet value x = match x with | 1 -> 1 | _ -> 2\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        Assert.Contains(result.SemanticEdits, fun edit -> edit.Kind = SemanticEditKind.MethodBody)

    [<Fact>]
    let ``body identity does not trust colliding diagnostic hashes`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.functionReturning "\"mvaxuhep\"")
        let baseline = harness.Compile()
        harness.Rewrite(Sources.functionReturning "\"erytcfml\"")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        Assert.Contains(result.SemanticEdits, fun edit -> edit.Kind = SemanticEditKind.MethodBody)

    [<Fact>]
    let ``member accessibility change fails closed`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\ntype C() = member private _.M() = 1\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\ntype C() = member _.M() = 1\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.SignatureChange)

    [<Fact>]
    let ``attribute payload change fails closed`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\n[<System.Obsolete(\"before\")>]\nlet value () = 1\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\n[<System.Obsolete(\"after\")>]\nlet value () = 1\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.NotSupportedByRuntime)

    [<Fact>]
    let ``type parameter constraint change fails closed`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\ntype I<'T when 'T :> System.IDisposable> = interface end\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\ntype I<'T when 'T :> System.IComparable> = interface end\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.TypeLayoutChange)

    [<Fact>]
    let ``adding a constructor fails closed`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\ntype C() = class end\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\ntype C() = new (_x: int) = C()\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(
            result.RudeEdits,
            fun edit ->
                edit.Kind = RudeEditKind.InsertConstructor
                && (edit.Symbol |> Option.exists (fun symbol -> symbol.LogicalName = ".ctor"))
        )

    [<Fact>]
    let ``method generic arity excludes enclosing type parameters`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\ntype C<'T>() = member _.M<'U>(x: 'U) = 1\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\ntype C<'T>() = member _.M<'U>(x: 'U) = 2\n")
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "GenericUpdateMethod" ]
        let result = harness.DiffWith capabilities baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits |> List.filter (fun edit -> edit.Symbol.LogicalName = "M"))
        Assert.Equal(Some 1, edit.Symbol.GenericArity)
        assertRequiredCapabilities [ "Baseline"; "GenericUpdateMethod" ] result

    [<Fact>]
    let ``inline annotation change triggers rude edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.inlineFunction "inline ")
        let baseline = harness.Compile()
        harness.Rewrite(Sources.inlineFunction "")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Single(result.RudeEdits) |> ignore
        Assert.Equal(RudeEditKind.InlineChange, result.RudeEdits[0].Kind)

    [<Fact>]
    let ``union layout change triggers rude edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.unionWithFields "int")
        let baseline = harness.Compile()
        harness.Rewrite(Sources.unionWithFields "int * int")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // Union layout changes can also perturb synthesized comparer/hash methods.
        // Assert we still classify the user-visible shape change as a rude edit.
        let nonSynthesizedSemanticEdits =
            result.SemanticEdits |> List.filter (fun edit -> not edit.IsSynthesized)
        Assert.Empty(nonSynthesizedSemanticEdits)
        Assert.Contains(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.TypeLayoutChange)

    [<Fact>]
    let ``generic constraint change triggers rude edit`` () =
        // Test that adding/removing generic constraints is detected as a rude edit
        // (SignatureChange) since constraints affect runtime behavior.
        use harness = new DiffTestHarness()
        let baseline_source = "module Library\nlet identity<'T> (x: 'T) = x\n"
        let updated_source = "module Library\nlet identity<'T when 'T :> System.IDisposable> (x: 'T) = x\n"

        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // Should produce a rude edit (signature change) not a semantic edit
        Assert.NotEmpty(result.RudeEdits)
        Assert.Equal(RudeEditKind.SignatureChange, result.RudeEdits[0].Kind)

    [<Fact>]
    let ``mutable field change triggers rude edit`` () =
        // Test that toggling mutable on a field is detected as a type layout change
        // since it affects the runtime representation of the type.
        use harness = new DiffTestHarness()
        let baseline_source = "module Library\ntype MyRecord = { Value: int }\n"
        let updated_source = "module Library\ntype MyRecord = { mutable Value: int }\n"

        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // Should produce a rude edit (type layout change) since mutability affects representation
        Assert.NotEmpty(result.RudeEdits)
        Assert.Equal(RudeEditKind.TypeLayoutChange, result.RudeEdits[0].Kind)

    [<Fact>]
    let ``base class change triggers rude edit`` () =
        // Changing the base type (inherit A() -> inherit B()) leaves the ctor body as an
        // allowed MethodBody edit but shifts TypeDef.Extends. The representation hash must
        // catch it now that it reads tcaug_super.
        use harness = new DiffTestHarness()
        let baseline_source =
            "module Library\ntype A() = class end\ntype B() = class end\ntype C() =\n    inherit A()\n"
        let updated_source =
            "module Library\ntype A() = class end\ntype B() = class end\ntype C() =\n    inherit B()\n"

        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Contains(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.TypeLayoutChange)

    [<Fact>]
    let ``adding a marker interface triggers rude edit`` () =
        // A member-less marker interface adds no field/member edit, so without hashing the
        // interface set it would be silently dropped. The representation hash must catch it.
        use harness = new DiffTestHarness()
        let baseline_source =
            "module Library\ntype IMarker = interface end\ntype C() = class end\n"
        let updated_source =
            "module Library\ntype IMarker = interface end\ntype C() =\n    interface IMarker\n"

        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Contains(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.TypeLayoutChange)

    [<Theory>]
    [<InlineData(false)>]
    [<InlineData(true)>]
    let ``same-named base or interface swap across namespaces fails closed`` (isInterface: bool) =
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

    [<Fact>]
    let ``lambda lowering shape change triggers rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate () =
    let transform = fun x -> x + 1
    transform 41
"""
        let updated_source = """
module Library
let evaluate () =
    let transform = fun x -> fun y -> x + y
    transform 40 2
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // The structural change is a removed+added occurrence pair; the BaselineOnly
        // diff reports it as NotSupportedByRuntime (the addition needs NewTypeDefinition).
        Assert.NotEmpty(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, result.RudeEdits[0].Kind)

    [<Fact>]
    let ``lambda lowering shape change with extra closure layer triggers rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate () =
    let transform = fun value -> value + 1
    transform 41
"""
        let updated_source = """
module Library
let evaluate () =
    let transform =
        fun value ->
            let capture = value
            fun delta -> capture + delta

    transform 40 2
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Contains(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.NotSupportedByRuntime)

    [<Fact>]
    let ``state machine lowering shape change falls back to lambda rude edit in structural-only mode`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let runAsync () =
    async {
        return 1
    }
"""
        let updated_source = """
module Library
let runAsync () =
    async {
        let! value = async { return 1 }
        return value
    }
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // F# async lowers to closure chains: the let! rewrite adds/removes occurrences,
        // which the BaselineOnly diff reports as NotSupportedByRuntime (NewTypeDefinition).
        Assert.NotEmpty(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, result.RudeEdits[0].Kind)

    [<Fact>]
    let ``state machine lowering shape change with async resource scope falls back to lambda rude edit in structural-only mode`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let runAsync () =
    async {
        return 1
    }
"""
        let updated_source = """
module Library
let runAsync () =
    async {
        use reader = new System.IO.StringReader("42")
        return reader.Read()
    }
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.NotEmpty(result.RudeEdits)
        Assert.Contains(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.NotSupportedByRuntime)
        Assert.DoesNotContain(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.DeclarationAdded)
        Assert.DoesNotContain(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.DeclarationRemoved)

    [<Fact>]
    let ``task body edit with stable resume points is a method body update`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
open System.Threading.Tasks
let runTask () =
    task {
        let! value = Task.FromResult 1
        return value + 1
    }
"""
        let updated_source = """
module Library
open System.Threading.Tasks
let runTask () =
    task {
        let! value = Task.FromResult 1
        return value + 2
    }
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // The resumable step sequence (Delay/Bind/Return calls) is unchanged: the edit
        // is a plain MoveNext body update, not a state machine shape change.
        Assert.Empty(result.RudeEdits)
        Assert.Contains(result.SemanticEdits, fun e -> e.Kind = SemanticEditKind.MethodBody)

    [<Fact>]
    let ``task await addition triggers state machine shape rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
open System.Threading.Tasks
let runTask () =
    task {
        let! value = Task.FromResult 1
        return value + 1
    }
"""
        let updated_source = """
module Library
open System.Threading.Tasks
let runTask () =
    task {
        let! value = Task.FromResult 1
        let! extra = Task.FromResult 2
        return value + extra
    }
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // A new `let!` is a new resume point: F# task state machines are structs whose
        // awaiter/hoisted field layout cannot change, so this is rude (C# parity:
        // ChangingStateMachineShape).
        Assert.Contains(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.StateMachineShapeChange)

    [<Fact>]
    let ``task await removal triggers state machine shape rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
open System.Threading.Tasks
let runTask () =
    task {
        let! value = Task.FromResult 1
        let! extra = Task.FromResult 2
        return value + extra
    }
"""
        let updated_source = """
module Library
open System.Threading.Tasks
let runTask () =
    task {
        let! value = Task.FromResult 1
        return value + 2
    }
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Contains(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.StateMachineShapeChange)

    [<Fact>]
    let ``task await reorder triggers state machine shape rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
open System.Threading.Tasks
let runTask () =
    task {
        let! first = Task.FromResult 1
        let! second = Task.FromResult 2
        return first - second
    }
"""
        let updated_source = """
module Library
open System.Threading.Tasks
let runTask () =
    task {
        let! second = Task.FromResult 2
        let! first = Task.FromResult 1
        return first - second
    }
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // Same step count, but resume-point state numbers are positional: an in-flight
        // frame suspended at state 1 would resume into the other await's continuation.
        // The reorder surfaces as continuation capture churn inside a resumable member.
        Assert.Contains(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.StateMachineShapeChange)

    /// With class state machines a task that cannot suspend can take new steps. A task that can keeps
    /// its steps and their captures, because a suspended run resumes by position.
    [<Theory>]
    [<InlineData("added to a task that cannot suspend", false)>]
    [<InlineData("appended after a resume point", true)>]
    [<InlineData("reordered", true)>]
    let ``class state machine steps change only where no run can be suspended`` (edit: string, rejected: bool) =
        use harness = new DiffTestHarness([| "--test:HotReloadClassStateMachines" |])

        let source (steps: string list) =
            [ "module Library"; "open System.Threading.Tasks"; "let runTask () ="; "    task {"
              for step in steps do
                  "        " + step
              "    }" ]
            |> String.concat "\n"

        let first = "let! first = Task.FromResult 1"
        let second = "let! second = Task.FromResult 2"

        let baselineSteps, updatedSteps =
            match edit with
            | "added to a task that cannot suspend" -> [ "return 0" ], [ first; "return first" ]
            | "appended after a resume point" -> [ first; "return first" ], [ first; second; "return first - second" ]
            | _ -> [ first; second; "return first - second" ], [ second; first; "return first - second" ]

        harness.Rewrite(source baselineSteps)
        let baseline = harness.Compile()
        harness.Rewrite(source updatedSteps)
        let updated = harness.Compile()

        let result = harness.DiffWith EditAndContinueCapabilities.All baseline updated

        if rejected then
            Assert.Contains(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.StateMachineShapeChange)
        else
            Assert.Empty(result.RudeEdits)

    [<Fact>]
    let ``a custom resumable step can suspend even when its type and method names match FSharp.Core`` () =
        use harness = new DiffTestHarness([| "--test:HotReloadClassStateMachines" |])

        let source expression =
            $"""
namespace Microsoft.FSharp.Control

open System.Threading.Tasks

type TaskBuilderBase() =
    member inline _.Return(t: Task<int>) : TaskCode<int, int> = task.Bind(t, task.Return)

module Library =
    let run (b: TaskBuilderBase) (t: Task<int>) = task.Run({expression})
"""

        harness.Rewrite(source "b.Return t")
        let baseline = harness.Compile()
        harness.Rewrite(source "if t.IsCompleted then b.Return (Task.FromResult 42) else b.Return t")
        let updated = harness.Compile()

        let result = harness.DiffWith EditAndContinueCapabilities.All baseline updated
        Assert.Contains(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.StateMachineShapeChange)

    [<Fact>]
    let ``plain method gaining a while loop is a method body update`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate () =
    1
"""
        let updated_source = """
module Library
let evaluate () =
    let mutable acc = 0
    let mutable i = 0
    while i < 2 do
        acc <- acc + 1
        i <- i + 1
    acc
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // Plain control flow lowers to ordinary IL in the method body: while/for/try
        // additions are NOT state machine evidence.
        Assert.Empty(result.RudeEdits)
        Assert.Contains(result.SemanticEdits, fun e -> e.Kind = SemanticEditKind.MethodBody)

    [<Fact>]
    let ``async body edit gaining inner try with is not a state machine rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let runAsync () =
    async {
        let! value = async { return 1 }
        return value + 1
    }
"""
        let updated_source = """
module Library
let runAsync () =
    async {
        let! value = async { return 1 }
        let safe = (try value with _ -> 0)
        return safe + 1
    }
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // async lowers to closure chains, not resumable state machines: an inner
        // (expression-level) try/with is a closure body edit.
        Assert.DoesNotContain(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.StateMachineShapeChange)

    [<Fact>]
    let ``query lowering shape change falls back to lambda rude edit in structural-only mode`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
open Microsoft.FSharp.Linq

let queryValues () =
    query {
        for x in [1..5] do
        select x
    }
    |> Seq.toList
"""
        let updated_source = """
module Library
open Microsoft.FSharp.Linq

let queryValues () =
    query {
        for x in [1..5] do
        where (x > 2)
        select x
    }
    |> Seq.toList
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.NotEmpty(result.RudeEdits)
        Assert.Equal(RudeEditKind.LambdaShapeChange, result.RudeEdits[0].Kind)

    [<Fact>]
    let ``query lowering shape change with sort clause falls back to lambda rude edit in structural-only mode`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
open Microsoft.FSharp.Linq

let queryValues () =
    query {
        for x in [1..5] do
        select x
    }
    |> Seq.toList
"""
        let updated_source = """
module Library
open Microsoft.FSharp.Linq

let queryValues () =
    query {
        for x in [1..5] do
        sortByDescending x
        select x
    }
    |> Seq.toList
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Contains(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.LambdaShapeChange)

    [<Fact>]
    let ``query-like member names without query lowering do not trigger query rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library

type QueryLike() =
    member _.Where(x: int) = x

let evaluate () =
    let q = QueryLike()
    q.Where(41)
"""
        let updated_source = """
module Library

type QueryLike() =
    member _.Where(x: int) = x + 1

let evaluate () =
    let q = QueryLike()
    q.Where(41)
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.DoesNotContain(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.QueryExpressionShapeChange)
        Assert.DoesNotContain(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.StateMachineShapeChange)

    [<Fact>]
    let ``state-machine-like member names without lowered shape do not trigger state-machine rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library

type WorkflowLike() =
    member _.Bind(x: int) = x

let run () =
    let workflow = WorkflowLike()
    workflow.Bind(41)
"""
        let updated_source = """
module Library

type WorkflowLike() =
    member _.Bind(x: int) = x + 1

let run () =
    let workflow = WorkflowLike()
    workflow.Bind(41)
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.DoesNotContain(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.QueryExpressionShapeChange)
        Assert.DoesNotContain(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.StateMachineShapeChange)

    // =========================================================================
    // Method Addition Tests
    // Following Roslyn patterns for Edit and Continue restrictions
    // =========================================================================

    /// The full capability set a maximally-capable runtime advertises; addition tests pass it
    /// explicitly because the diff defaults to the conservative baseline-only set.
    let private allCapabilities = EditAndContinueCapabilities.All

    [<Fact>]
    let ``adding instance method to class produces semantic edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyClass() =
    member this.Existing() = 1
"""
        let updated_source = """
module Library
type MyClass() =
    member this.Existing() = 1
    member this.NewMethod() = 42
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "AddMethodToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        // Adding a non-virtual instance method should produce an Insert semantic edit
        Assert.Empty(result.RudeEdits)
        Assert.Single(result.SemanticEdits) |> ignore
        Assert.Equal(SemanticEditKind.Insert, result.SemanticEdits[0].Kind)

    [<Fact>]
    let ``adding static method to class produces semantic edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyClass() =
    static member Existing() = 1
"""
        let updated_source = """
module Library
type MyClass() =
    static member Existing() = 1
    static member NewStaticMethod() = 42
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "AddMethodToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        // Adding a static method should produce an Insert semantic edit
        Assert.Empty(result.RudeEdits)
        Assert.Single(result.SemanticEdits) |> ignore
        Assert.Equal(SemanticEditKind.Insert, result.SemanticEdits[0].Kind)

    [<Fact>]
    let ``adding method with AddMethodToExistingType capability produces semantic edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyClass() =
    member this.Existing() = 1
"""
        let updated_source = """
module Library
type MyClass() =
    member this.Existing() = 1
    member this.NewMethod() = 42
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // The single capability gating method additions is enough; no other capability is required.
        let capabilities = EditAndContinueCapabilities.Parse [ "AddMethodToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        Assert.Empty(result.RudeEdits)
        Assert.Single(result.SemanticEdits) |> ignore
        Assert.Equal(SemanticEditKind.Insert, result.SemanticEdits[0].Kind)

    [<Fact>]
    let ``adding method without AddMethodToExistingType capability produces NotSupportedByRuntime rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyClass() =
    member this.Existing() = 1
"""
        let updated_source = """
module Library
type MyClass() =
    member this.Existing() = 1
    member this.NewMethod() = 42
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // Session default: the runtime did not advertise AddMethodToExistingType.
        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        // The message must name the missing runtime capability so hosts can surface it.
        Assert.Contains("AddMethodToExistingType", rudeEdit.Message)

    [<Fact>]
    let ``adding virtual method produces rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyClass() =
    member this.Existing() = 1
"""
        let updated_source = """
module Library
type MyClass() =
    member this.Existing() = 1
    abstract member NewVirtual : unit -> int
    default this.NewVirtual() = 42
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // Always rude even when the runtime advertises every capability.
        let result = harness.DiffWith allCapabilities baseline updated

        // Adding a virtual method should produce a rude edit
        Assert.NotEmpty(result.RudeEdits)
        // At least one should be InsertVirtual
        let hasVirtualRudeEdit = result.RudeEdits |> List.exists (fun e -> e.Kind = RudeEditKind.InsertVirtual)
        Assert.True(hasVirtualRudeEdit, "Expected InsertVirtual rude edit for adding virtual method")

    [<Fact>]
    let ``adding override method produces rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type BaseClass() =
    abstract member Method : unit -> int
    default this.Method() = 1

type DerivedClass() =
    inherit BaseClass()
"""
        let updated_source = """
module Library
type BaseClass() =
    abstract member Method : unit -> int
    default this.Method() = 1

type DerivedClass() =
    inherit BaseClass()
    override this.Method() = 42
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.DiffWith allCapabilities baseline updated

        // Adding an override method should produce a rude edit
        Assert.NotEmpty(result.RudeEdits)
        let hasVirtualRudeEdit = result.RudeEdits |> List.exists (fun e -> e.Kind = RudeEditKind.InsertVirtual)
        Assert.True(hasVirtualRudeEdit, "Expected InsertVirtual rude edit for adding override method")

    [<Fact>]
    let ``adding operator produces rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyNumber(value: int) =
    member this.Value = value
"""
        let updated_source = """
module Library
type MyNumber(value: int) =
    member this.Value = value
    static member (+) (a: MyNumber, b: MyNumber) = MyNumber(a.Value + b.Value)
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.DiffWith allCapabilities baseline updated

        // Adding an operator should produce a rude edit
        Assert.NotEmpty(result.RudeEdits)
        let hasOperatorRudeEdit = result.RudeEdits |> List.exists (fun e -> e.Kind = RudeEditKind.InsertOperator)
        Assert.True(hasOperatorRudeEdit, "Expected InsertOperator rude edit for adding operator")

    [<Fact>]
    let ``adding explicit interface implementation produces explicit-interface rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library

type IFoo =
    abstract member Compute : unit -> int

type MyClass() =
    member _.Existing() = 1
"""
        let updated_source = """
module Library

type IFoo =
    abstract member Compute : unit -> int

type MyClass() =
    member _.Existing() = 1
    interface IFoo with
        member _.Compute() = 42
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.DiffWith allCapabilities baseline updated

        Assert.NotEmpty(result.RudeEdits)
        let hasExplicitInterfaceRudeEdit =
            result.RudeEdits |> List.exists (fun e -> e.Kind = RudeEditKind.InsertExplicitInterface)
        Assert.True(
            hasExplicitInterfaceRudeEdit,
            "Expected InsertExplicitInterface rude edit for adding explicit interface implementation"
        )

    [<Fact>]
    let ``adding module-level value with capabilities produces insert edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let existingValue = 1
"""
        let updated_source = """
module Library
let existingValue = 1
let newValue = 42
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "AddStaticFieldToExistingType"; "AddMethodToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        // Module-level values lower to static field + accessor on the module type; with the
        // static-field and method capabilities the addition is an Insert edit (the
        // capability-less rejection is covered by the dedicated gating tests below).
        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits |> List.filter (fun e -> e.Symbol.LogicalName = "newValue"))
        Assert.Equal(SemanticEditKind.Insert, edit.Kind)

    // =========================================================================
    // Property Addition Tests
    // =========================================================================

    [<Fact>]
    let ``adding auto-property to class with capabilities produces accessor inserts and field edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyClass() =
    member val ExistingProp = 1 with get, set
"""
        let updated_source = """
module Library
type MyClass() =
    member val ExistingProp = 1 with get, set
    member val NewProp = 42 with get, set
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "AddMethodToExistingType"; "AddInstanceFieldToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        // An auto-property lowers to get_/set_ accessor methods plus a backing instance
        // field initialized in the primary constructor. With the method and instance-field
        // capabilities the addition is fully supported: accessor Insert edits, a
        // constructor body update, and a TypeDefinition edit for the grown field table.
        Assert.Empty(result.RudeEdits)

        let insertNames =
            result.SemanticEdits
            |> List.filter (fun e -> e.Kind = SemanticEditKind.Insert)
            |> List.map (fun e -> e.Symbol.LogicalName)
            |> List.sort

        Assert.Equal<string list>([ "get_NewProp"; "set_NewProp" ], insertNames)

        Assert.Contains(
            result.SemanticEdits,
            fun e -> e.Kind = SemanticEditKind.TypeDefinition && e.Symbol.LogicalName = "MyClass")

        Assert.Contains(
            result.SemanticEdits,
            fun e -> e.Kind = SemanticEditKind.MethodBody && e.Symbol.LogicalName = ".ctor")

    [<Fact>]
    let ``adding auto-property without instance field capability names the missing capability`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyClass() =
    member val ExistingProp = 1 with get, set
"""
        let updated_source = """
module Library
type MyClass() =
    member val ExistingProp = 1 with get, set
    member val NewProp = 42 with get, set
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // Accessor methods are allowed, but the backing field needs the instance-field
        // capability: the entity-level field diff must name it.
        let methodOnly = EditAndContinueCapabilities.Parse [ "Baseline"; "AddMethodToExistingType" ]
        let result = harness.DiffWith methodOnly baseline updated

        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("AddInstanceFieldToExistingType", rudeEdit.Message)

    [<Fact>]
    let ``adding readonly property to class produces semantic edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyClass() =
    member this.ExistingProp = 1
"""
        let updated_source = """
module Library
type MyClass() =
    member this.ExistingProp = 1
    member this.NewReadonlyProp = 42
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "AddMethodToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        // Adding a readonly property should produce an Insert semantic edit
        Assert.Empty(result.RudeEdits)
        Assert.Single(result.SemanticEdits) |> ignore
        Assert.Equal(SemanticEditKind.Insert, result.SemanticEdits[0].Kind)

    // =========================================================================
    // Event Addition Tests
    // =========================================================================

    [<Fact>]
    let ``adding event with backing field at baseline capabilities names missing capabilities`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
open System

type MyClass() =
    let existingEvent = Event<EventHandler, EventArgs>()
    [<CLIEvent>]
    member this.ExistingEvent = existingEvent.Publish
"""
        let updated_source = """
module Library
open System

type MyClass() =
    let existingEvent = Event<EventHandler, EventArgs>()
    let newEvent = Event<EventHandler, EventArgs>()
    [<CLIEvent>]
    member this.ExistingEvent = existingEvent.Publish
    [<CLIEvent>]
    member this.NewEvent = newEvent.Publish
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // Adding an event with a backing field (let newEvent = ...) needs both the method
        // capability (add_/remove_ accessors) and the instance-field capability (the
        // backing field on the class). At baseline-only capabilities every part of the
        // addition is NotSupportedByRuntime, naming the missing capabilities.
        Assert.NotEmpty(result.RudeEdits)
        Assert.All(result.RudeEdits, fun e -> Assert.Equal(RudeEditKind.NotSupportedByRuntime, e.Kind))

        let mentionsFieldCapability =
            result.RudeEdits
            |> List.exists (fun e -> e.Message.Contains("AddInstanceFieldToExistingType"))

        Assert.True(mentionsFieldCapability, "Expected the backing-field addition to name AddInstanceFieldToExistingType")

    [<Fact>]
    let ``adding mutable module value with field and method capabilities produces insert edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let existing () = 1
"""
        let updated_source = """
module Library
let existing () = 1
let mutable newCounter = 0
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "AddStaticFieldToExistingType"; "AddMethodToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits |> List.filter (fun e -> e.Symbol.LogicalName = "newCounter"))
        Assert.Equal(SemanticEditKind.Insert, edit.Kind)
        assertRequiredCapabilities
            [
                "Baseline"
                "AddMethodToExistingType"
                "AddStaticFieldToExistingType"
            ]
            result

    [<Fact>]
    let ``adding mutable module value without static field capability names the missing capability`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let existing () = 1
"""
        let updated_source = """
module Library
let existing () = 1
let mutable newCounter = 0
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // Method additions allowed, static fields not: the value addition must report the
        // field capability as the missing one.
        let methodOnly = EditAndContinueCapabilities.Parse [ "Baseline"; "AddMethodToExistingType" ]
        let result = harness.DiffWith methodOnly baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("AddStaticFieldToExistingType", rudeEdit.Message)

    [<Fact>]
    let ``adding immutable module value with capabilities produces insert edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let existing () = 1
"""
        let updated_source = """
module Library
let existing () = 1
let newValue = System.DateTime.Now.Ticks
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "AddStaticFieldToExistingType"; "AddMethodToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits |> List.filter (fun e -> e.Symbol.LogicalName = "newValue"))
        Assert.Equal(SemanticEditKind.Insert, edit.Kind)

    [<Fact>]
    let ``adding module function requires only the method capability`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let existing () = 1
"""
        let updated_source = """
module Library
let existing () = 1
let newFunction (x: int) = x + 1
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // Module functions lower to static methods: AddMethodToExistingType alone suffices.
        let methodOnly = EditAndContinueCapabilities.Parse [ "Baseline"; "AddMethodToExistingType" ]
        let result = harness.DiffWith methodOnly baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits |> List.filter (fun e -> e.Symbol.LogicalName = "newFunction"))
        Assert.Equal(SemanticEditKind.Insert, edit.Kind)

    /// IlxGen emits a type function as a generic method with no field and no accessor.
    [<Theory>]
    [<InlineData("let empty<'T> : 'T list = []")>]
    [<InlineData("let typeName<'T> = typeof<'T>.Name")>]
    let ``adding a type function requires only the method capabilities`` (declaration: string) =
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
    let ``adding a field-backed module value without the field capability names it`` (declaration: string) =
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
    let ``adding module function without method capability produces NotSupportedByRuntime`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let existing () = 1
"""
        let updated_source = """
module Library
let existing () = 1
let newFunction (x: int) = x + 1
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("AddMethodToExistingType", rudeEdit.Message)

    [<Fact>]
    let ``adding instance field to class with capability produces type definition edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyClass() =
    member this.Existing() = 1
"""
        let updated_source = """
module Library
type MyClass() =
    [<DefaultValue>] val mutable NewField: int
    member this.Existing() = 1
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // Instance fields on classes are capability-gated. A [<DefaultValue>]
        // val mutable produces no binding/constructor change, so the addition surfaces as
        // a single TypeDefinition edit (the emitter discovers the new Field row from the
        // fresh compile); the symbol path mirrors the IL type name.
        let capabilities = EditAndContinueCapabilities.Parse [ "AddInstanceFieldToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.TypeDefinition, edit.Kind)
        Assert.Equal("MyClass", edit.Symbol.LogicalName)

    [<Fact>]
    let ``adding instance field without capability names the missing capability`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyClass() =
    member this.Existing() = 1
"""
        let updated_source = """
module Library
type MyClass() =
    [<DefaultValue>] val mutable NewField: int
    member this.Existing() = 1
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("AddInstanceFieldToExistingType", rudeEdit.Message)

    [<Fact>]
    let ``removing a middle overload reports only the removed declaration`` () =
        use harness = new DiffTestHarness()

        let baselineSource =
            """module Library
type C() =
    member _.M(value: bool) = if value then 1 else 0
    member _.M(value: int) = value
    member _.M(value: string) = value.Length
"""

        let updatedSource =
            """module Library
type C() =
    member _.M(value: bool) = if value then 1 else 0
    member _.M(value: string) = value.Length
"""

        harness.Rewrite(baselineSource)
        let baseline = harness.Compile()
        harness.Rewrite(updatedSource)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.DeclarationRemoved, rudeEdit.Kind)
        Assert.Equal(Some "M", rudeEdit.Symbol |> Option.map (fun symbol -> symbol.LogicalName))

    [<Fact>]
    let ``adding let-bound instance field to class with capability pairs constructor update`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyClass() =
    member this.Existing() = 1
"""
        let updated_source = """
module Library
type MyClass() =
    let mutable total = 41
    member this.Existing() = 1 + total
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // A `let mutable` class field folds its initializer into the primary constructor:
        // the diff pairs the constructor (and any member reading the field) as MethodBody
        // updates plus the TypeDefinition edit for the grown field table.
        let capabilities = EditAndContinueCapabilities.Parse [ "AddMethodToExistingType"; "AddInstanceFieldToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        Assert.Empty(result.RudeEdits)

        Assert.Contains(
            result.SemanticEdits,
            fun e -> e.Kind = SemanticEditKind.TypeDefinition && e.Symbol.LogicalName = "MyClass")

        Assert.Contains(
            result.SemanticEdits,
            fun e -> e.Kind = SemanticEditKind.MethodBody && e.Symbol.LogicalName = ".ctor")

        Assert.Contains(
            result.SemanticEdits,
            fun e -> e.Kind = SemanticEditKind.MethodBody && e.Symbol.LogicalName = "Existing")

    [<Fact>]
    let ``adding field to struct stays rude even with all capabilities`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
[<Struct>]
type MyStruct =
    val mutable A: int
"""
        let updated_source = """
module Library
[<Struct>]
type MyStruct =
    val mutable A: int
    val mutable B: int
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // Struct layouts are immutable under hot reload (runtime restriction, identical
        // for C#): the addition stays a TypeLayoutChange regardless of capabilities.
        let result = harness.DiffWith allCapabilities baseline updated

        Assert.Contains(result.RudeEdits, fun e -> e.Kind = RudeEditKind.TypeLayoutChange)

    // =========================================================================
    // Lambda occurrence model tests
    // Structured occurrence extraction, old/new alignment, and capture
    // compatibility classification in the typed-tree diff.
    // =========================================================================

    /// All lambda edits across all members of a diff result.
    let private allLambdaEdits (result: TypedTreeDiffResult) =
        result.LambdaEdits |> List.collect (fun memberEdits -> memberEdits.Edits)

    [<Fact>]
    let ``body edit inside lambda still produces method body edit`` () =
        // Regression pin: a pure body edit within an unchanged lambda set must remain an
        // ordinary MethodBody edit, now carrying a structured BodyEdited occurrence pair.
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate () =
    let transform = fun x -> x + 1
    transform 41
"""
        let updated_source = """
module Library
let evaluate () =
    let transform = fun x -> x + 2
    transform 41
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        Assert.Single(result.SemanticEdits) |> ignore
        Assert.Equal(SemanticEditKind.MethodBody, result.SemanticEdits[0].Kind)

        let lambdaEdit = Assert.Single(allLambdaEdits result)

        match lambdaEdit with
        | LambdaEdit.BodyEdited (baselineOcc, updatedOcc) ->
            Assert.Equal(0, baselineOcc.Id.Ordinal)
            Assert.Equal(0, updatedOcc.Id.Ordinal)
            Assert.Equal(baselineOcc.CurriedArity, updatedOcc.CurriedArity)
        | other -> failwithf "Expected BodyEdited, got %A" other

    [<Fact>]
    let ``adding a lambda produces structured rude edit naming the added ordinal`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate () =
    let double = fun x -> x * 2
    double 21
"""
        let updated_source = """
module Library
let evaluate () =
    let double = fun x -> x * 2
    let offset = fun x -> x + 1
    double 21 + offset 0
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // BaselineOnly capabilities: the addition is a supported EDIT KIND but exceeds
        // the runtime's capabilities (C# parity: RudeEditKind.NotSupportedByRuntime
        // naming the missing capability — the new closure class needs NewTypeDefinition).
        let result = harness.Diff baseline updated

        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("NewTypeDefinition", rudeEdit.Message)
        Assert.Contains("1 lambda added at ordinal 1", rudeEdit.Message)

        // The structured payload names the added occurrence; the surviving occurrence is
        // aligned, not reported as removed+added.
        let addedEdit = Assert.Single(allLambdaEdits result)

        match addedEdit with
        | LambdaEdit.Added updatedOcc ->
            Assert.Equal(1, updatedOcc.Id.Ordinal)
            Assert.Empty(updatedOcc.Id.ParentChain)
        | other -> failwithf "Expected Added, got %A" other

        // With the new-type and method capabilities the same edit is allowed: the member
        // body update covers it (the delta emitter emits the new closure TypeDef).
        let allowedCapabilities = EditAndContinueCapabilities.Parse [ "NewTypeDefinition"; "AddMethodToExistingType" ]
        let allowed = harness.DiffWith allowedCapabilities baseline updated

        Assert.Empty(allowed.RudeEdits)
        Assert.Single(allowed.SemanticEdits) |> ignore
        Assert.Equal(SemanticEditKind.MethodBody, allowed.SemanticEdits[0].Kind)

    [<Fact>]
    let ``removing a lambda produces structured rude edit naming the removed ordinal`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate () =
    let double = fun x -> x * 2
    let offset = fun x -> x + 1
    double 21 + offset 0
"""
        let updated_source = """
module Library
let evaluate () =
    let double = fun x -> x * 2
    double 21
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // Removed-only lambda sets need no new metadata (C# parity: deleted lambda bodies
        // just become unreachable; the baseline closure class stays in place, unused), so
        // the member body update covers the edit even at Baseline capabilities.
        Assert.Empty(result.RudeEdits)
        Assert.Single(result.SemanticEdits) |> ignore
        Assert.Equal(SemanticEditKind.MethodBody, result.SemanticEdits[0].Kind)

        let removedEdit = Assert.Single(allLambdaEdits result)

        match removedEdit with
        | LambdaEdit.Removed baselineOcc -> Assert.Equal(1, baselineOcc.Id.Ordinal)
        | other -> failwithf "Expected Removed, got %A" other

    [<Fact>]
    let ``reordering distinguishable lambdas aligns occurrences without rude edit`` () =
        // Reordering does not change the lambda set: the LCS alignment matches the
        // surviving occurrences instead of reporting a spurious removed+added pair.
        // (Two IDENTICAL occurrences that are reordered align positionally by construction;
        // that is intentional, since indistinguishable closures are interchangeable.)
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate (flag: bool) =
    let single = fun x -> x + 1
    let curried = fun x y -> x + y
    if flag then single 1 else curried 1 2
"""
        let updated_source = """
module Library
let evaluate (flag: bool) =
    let curried = fun x y -> x + y
    let single = fun x -> x + 1
    if flag then single 1 else curried 1 2
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        // No rude edit: the lambda set is unchanged. (Any body-level edit would surface as
        // an ordinary MethodBody edit; the whole-body hash treats adjacent independent lets
        // as order-insensitive, so a pure swap may produce no semantic edit at all.)
        Assert.Empty(result.RudeEdits)

        for edit in result.SemanticEdits do
            Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)

        // Both occurrences survive the reordering: nothing may be classified added/removed.
        let edits = allLambdaEdits result

        Assert.DoesNotContain(
            edits,
            fun edit ->
                match edit with
                | LambdaEdit.Added _
                | LambdaEdit.Removed _ -> true
                | _ -> false
        )

    [<Fact>]
    let ``a lambda inserted before a named lambda of the same shape is the added one`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate (k: int) =
    let kept = fun x -> x + k
    kept 1
"""
        let updated_source = """
module Library
let evaluate (k: int) =
    let inserted = fun x -> x * k
    let kept = fun x -> x + k + 1
    kept (inserted 1)
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "NewTypeDefinition"; "AddMethodToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        Assert.Empty(result.RudeEdits)

        match allLambdaEdits result with
        | [ LambdaEdit.Added added; LambdaEdit.BodyEdited(baselineOcc, updatedOcc) ] ->
            Assert.Equal(ValueSome "inserted", added.BindingName)
            Assert.Equal(0, added.Id.Ordinal)
            Assert.Equal(ValueSome "kept", baselineOcc.BindingName)
            Assert.Equal(0, baselineOcc.Id.Ordinal)
            Assert.Equal(1, updatedOcc.Id.Ordinal)
        | other -> failwithf "Expected the inserted lambda added and the kept lambda edited, got %A" other

    /// The source of evaluate with the outer bindings in the given order. Each holds a lambda under the
    /// inner name, or no lambda for an empty name. The form puts the lambda under the inner name.
    let private outerBindingsSource (form: string) (step: int) (bindings: (string * string) list) =
        let binding (outer: string, inner: string) =
            let constant = if outer = "t" then 100 + step else step
            let lambda = $"(fun (x: int) -> x + k + {constant})"

            match inner, form with
            | "", _ -> $"    let {outer} : (int -> int) list = []"
            | _, "direct" -> $"    let {outer} =\n        let {inner} = {lambda}\n        [ {inner} ]"
            | _, "call" -> $"    let {outer} =\n        let {inner} = 0\n        let h = pick {inner} {lambda}\n        [ h ]"
            | _ -> $"    let {outer} =\n        let {inner} = List.head [ {lambda} ]\n        [ {inner} ]"

        $"""
module Library
let pick (_: int) (f: int -> int) = f
let evaluate (k: int) =
{bindings |> List.map binding |> String.concat "\n"}
    g @ t
"""

    let private diffOuterBindings (form: string) (baseline: (string * string) list) (updated: (string * string) list) =
        use harness = new DiffTestHarness()
        harness.Rewrite(outerBindingsSource form 1 baseline)
        let baselineTree = harness.Compile()
        harness.Rewrite(outerBindingsSource form 2 updated)
        let updatedTree = harness.Compile()
        let capabilities = EditAndContinueCapabilities.Parse [ "NewTypeDefinition"; "AddMethodToExistingType" ]
        harness.DiffWith capabilities baselineTree updatedTree

    /// The lambda of g moves to t under the same local name, at the same place. The closures of g
    /// would run the code of t, so the edit is rude.
    [<Theory>]
    [<InlineData("head")>]
    [<InlineData("direct")>]
    [<InlineData("call")>]
    let ``a lambda whose local name moves to another outer binding is a rude edit`` (form: string) =
        let result = diffOuterBindings form [ "g", "item"; "t", "" ] [ "g", ""; "t", "item" ]

        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.LambdaShapeChange, rudeEdit.Kind)
        Assert.Contains("cannot be matched with the closures of the running code", rudeEdit.Message)
        Assert.Empty(allLambdaEdits result)

    /// g and t trade places. A binding name pairs each lambda with the lambda of its own outer
    /// binding at the other place. When g and t also trade inner names, or no binding names the
    /// lambdas, the pairing by place changes the binding path of each lambda, so the edit is rude.
    [<Fact>]
    let ``lambdas of outer bindings that trade places keep their closures only by binding name`` () =
        let kept = diffOuterBindings "direct" [ "g", "item"; "t", "entry" ] [ "t", "entry"; "g", "item" ]
        Assert.Empty(kept.RudeEdits)

        match allLambdaEdits kept with
        | [ LambdaEdit.BodyEdited(firstBaseline, firstUpdated); LambdaEdit.BodyEdited(secondBaseline, secondUpdated) ] ->
            for baselineOcc, updatedOcc in [ firstBaseline, firstUpdated; secondBaseline, secondUpdated ] do
                Assert.Equal<string list>(baselineOcc.BindingPath, updatedOcc.BindingPath)
                Assert.NotEqual(baselineOcc.Id.Ordinal, updatedOcc.Id.Ordinal)
        | other -> failwithf "Expected both lambdas edited across places, got %A" other

        for form, updated in
            [ "direct", [ "t", "item"; "g", "entry" ]
              "head", [ "t", "item"; "g", "entry" ]
              "head", [ "t", "entry"; "g", "item" ] ] do
            let result = diffOuterBindings form [ "g", "item"; "t", "entry" ] updated
            let rudeEdit = Assert.Single(result.RudeEdits)
            Assert.Equal(RudeEditKind.LambdaShapeChange, rudeEdit.Kind)
            Assert.Empty(allLambdaEdits result)

    [<Fact>]
    let ``an anonymous lambda inserted before an edited one of the same shape is a rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate (k: int) =
    [ (fun x -> x + k) ]
"""
        let updated_source = """
module Library
let evaluate (k: int) =
    [ (fun x -> x * k); (fun x -> x + k + 1) ]
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "NewTypeDefinition"; "AddMethodToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.LambdaShapeChange, rudeEdit.Kind)
        Assert.Contains("cannot be matched with the closures of the running code", rudeEdit.Message)
        Assert.Empty(allLambdaEdits result)

    [<Fact>]
    let ``nested lambda addition keeps outer occurrence matched`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate () =
    let outer = fun x -> x + 1
    outer 1
"""
        let updated_source = """
module Library
let evaluate () =
    let outer = fun x ->
        let inner = fun y -> y + x
        inner x + 1
    outer 1
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("1 lambda added at ordinal 1", rudeEdit.Message)

        let edits = allLambdaEdits result

        // The outer occurrence is matched (its body changed), never removed.
        Assert.DoesNotContain(
            edits,
            fun edit ->
                match edit with
                | LambdaEdit.Removed _ -> true
                | _ -> false
        )

        // The inner occurrence is Added with the outer occurrence in its parent chain.
        let added =
            edits
            |> List.pick (function
                | LambdaEdit.Added occ -> Some occ
                | _ -> None)

        Assert.Equal(1, added.Id.Ordinal)
        Assert.Equal<int list>([ 0 ], added.Id.ParentChain)

    [<Fact>]
    let ``capture rename produces capture-set rude edit`` () =
        // C# parity: RenamingCapturedVariable is a permanent rude edit.
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate () =
    let seed = 10
    let transform = fun x -> x + seed
    transform 1
"""
        let updated_source = """
module Library
let evaluate () =
    let start = 10
    let transform = fun x -> x + start
    transform 1
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.LambdaShapeChange, rudeEdit.Kind)
        Assert.Contains("RenamingCapturedVariable", rudeEdit.Message)
        Assert.Contains("'seed'", rudeEdit.Message)
        Assert.Contains("'start'", rudeEdit.Message)

        let lambdaEdit = Assert.Single(allLambdaEdits result)

        match lambdaEdit with
        | LambdaEdit.CaptureSetChanged (_, _, changes) ->
            let change = Assert.Single(changes)

            match change with
            | CaptureSetChange.Renamed (oldName, newName, _) ->
                Assert.Equal("seed", oldName)
                Assert.Equal("start", newName)
            | other -> failwithf "Expected Renamed, got %A" other
        | other -> failwithf "Expected CaptureSetChanged, got %A" other

    [<Fact>]
    let ``capture type change produces capture-set rude edit`` () =
        // C# parity: ChangingCapturedVariableType is a permanent rude edit.
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate () =
    let seed = 10
    let transform = fun (x: int) -> x + seed
    transform 1
"""
        let updated_source = """
module Library
let evaluate () =
    let seed = 10L
    let transform = fun (x: int) -> x + int seed
    transform 1
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.LambdaShapeChange, rudeEdit.Kind)
        Assert.Contains("ChangingCapturedVariableType", rudeEdit.Message)
        Assert.Contains("'seed'", rudeEdit.Message)

        let lambdaEdit = Assert.Single(allLambdaEdits result)

        match lambdaEdit with
        | LambdaEdit.CaptureSetChanged (_, _, changes) ->
            let change = Assert.Single(changes)

            match change with
            | CaptureSetChange.TypeChanged (name, _, _) -> Assert.Equal("seed", name)
            | other -> failwithf "Expected TypeChanged, got %A" other
        | other -> failwithf "Expected CaptureSetChanged, got %A" other

    [<Fact>]
    let ``capturing an additional value produces capture-set rude edit`` () =
        // Additive captures are rude today; the message records that they may become
        // applicable via the AddInstanceFieldToExistingType capability (Roslyn emits a new
        // closure field for them).
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let evaluate () =
    let first = 1
    let transform = fun x -> x + first
    transform 1
"""
        let updated_source = """
module Library
let evaluate () =
    let first = 1
    let second = 2
    let transform = fun x -> x + first + second
    transform 1
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.LambdaShapeChange, rudeEdit.Kind)
        Assert.Contains("'second'", rudeEdit.Message)
        Assert.Contains("AddInstanceFieldToExistingType", rudeEdit.Message)

        let lambdaEdit = Assert.Single(allLambdaEdits result)

        match lambdaEdit with
        | LambdaEdit.CaptureSetChanged (_, _, changes) ->
            let change = Assert.Single(changes)

            match change with
            | CaptureSetChange.CaptureAdded capture -> Assert.Equal("second", capture.LogicalName)
            | other -> failwithf "Expected CaptureAdded, got %A" other
        | other -> failwithf "Expected CaptureSetChanged, got %A" other

    [<Fact>]
    let ``lambda inside added function stays an insert edit`` () =
        // Lambdas inside newly added members are part of the Insert edit, not lambda edits
        // on existing members.
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let existing () = 1
"""
        let updated_source = """
module Library
let existing () = 1
let added (values: int list) = values |> List.map (fun v -> v + 1)
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.DiffWith allCapabilities baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.Insert, edit.Kind)
        Assert.Empty(allLambdaEdits result)

    // =========================================================================
    // Member addition coverage consolidation (field/property/event negative gating)
    // =========================================================================

    [<Fact>]
    let ``adding readonly property without method capability names the missing capability`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type MyClass() =
    member this.Existing = 1
"""
        let updated_source = """
module Library
type MyClass() =
    member this.Existing = 1
    member this.NewReadonly = 42
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // A getter-only property is a pure accessor-method addition (no backing field):
        // only the method capability gates it, and its absence must be named.
        let fieldOnly =
            EditAndContinueCapabilities.Parse [ "Baseline"; "AddInstanceFieldToExistingType" ]

        let result = harness.DiffWith fieldOnly baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("AddMethodToExistingType", rudeEdit.Message)

    [<Fact>]
    let ``adding CLIEvent without method capability names the missing capability`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
open System

type MyClass() =
    let existingEvent = Event<EventHandler, EventArgs>()
    [<CLIEvent>]
    member this.ExistingEvent = existingEvent.Publish
"""
        let updated_source = """
module Library
open System

type MyClass() =
    let existingEvent = Event<EventHandler, EventArgs>()
    let newEvent = Event<EventHandler, EventArgs>()
    [<CLIEvent>]
    member this.ExistingEvent = existingEvent.Publish
    [<CLIEvent>]
    member this.NewEvent = newEvent.Publish
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // The backing field is allowed (field capability present); the add_/remove_
        // accessor additions must name the missing method capability.
        let fieldOnly =
            EditAndContinueCapabilities.Parse [ "Baseline"; "AddInstanceFieldToExistingType" ]

        let result = harness.DiffWith fieldOnly baseline updated

        Assert.NotEmpty(result.RudeEdits)
        Assert.All(result.RudeEdits, fun e -> Assert.Equal(RudeEditKind.NotSupportedByRuntime, e.Kind))

        Assert.Contains(
            result.RudeEdits,
            fun e -> e.Message.Contains("AddMethodToExistingType"))

    [<Fact>]
    let ``adding CLIEvent with capabilities produces accessor inserts and field edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
open System

type MyClass() =
    let existingEvent = Event<EventHandler, EventArgs>()
    [<CLIEvent>]
    member this.ExistingEvent = existingEvent.Publish
"""
        let updated_source = """
module Library
open System

type MyClass() =
    let existingEvent = Event<EventHandler, EventArgs>()
    let newEvent = Event<EventHandler, EventArgs>()
    [<CLIEvent>]
    member this.ExistingEvent = existingEvent.Publish
    [<CLIEvent>]
    member this.NewEvent = newEvent.Publish
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "AddMethodToExistingType"; "AddInstanceFieldToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        Assert.Empty(result.RudeEdits)

        let insertNames =
            result.SemanticEdits
            |> List.filter (fun e -> e.Kind = SemanticEditKind.Insert)
            |> List.map (fun e -> e.Symbol.LogicalName)
            |> List.sort

        // add_/remove_ accessors plus the typed-tree get_NewEvent PropertyGet symbol
        // (which has no IL counterpart for [<CLIEvent>] members and is ignored by the
        // delta builder); the backing field surfaces as the TypeDefinition edit.
        Assert.Equal<string list>([ "add_NewEvent"; "get_NewEvent"; "remove_NewEvent" ], insertNames)

        Assert.Contains(
            result.SemanticEdits,
            fun e -> e.Kind = SemanticEditKind.TypeDefinition && e.Symbol.LogicalName = "MyClass")

    // =========================================================================
    // Generic edit gating
    // Roslyn parity (AbstractEditAndContinueAnalyzer): updating a member that is
    // generic or declared in a generic type requires GenericUpdateMethod
    // (RudeEditKind.UpdatingGenericNotSupportedByRuntime); additions in a generic
    // context additionally require GenericAddMethodToExistingType /
    // GenericAddFieldToExistingType.
    // =========================================================================

    [<Fact>]
    let ``generic function body edit without GenericUpdateMethod produces NotSupportedByRuntime`` () =
        use harness = new DiffTestHarness()
        let baseline_source = "module Library\nlet identity<'T> (x: 'T) = x\n"
        let updated_source = "module Library\nlet identity<'T> (x: 'T) = let y = x in y\n"

        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // Session default (BaselineOnly): the runtime did not advertise GenericUpdateMethod.
        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("GenericUpdateMethod", rudeEdit.Message)

    [<Fact>]
    let ``generic function body edit with GenericUpdateMethod produces method body edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = "module Library\nlet identity<'T> (x: 'T) = x\n"
        let updated_source = "module Library\nlet identity<'T> (x: 'T) = let y = x in y\n"

        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "GenericUpdateMethod" ]
        let result = harness.DiffWith capabilities baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)

    [<Fact>]
    let ``auto-generalized function body edit without GenericUpdateMethod produces NotSupportedByRuntime`` () =
        use harness = new DiffTestHarness()
        // No explicit typars: automatic generalization still compiles a generic method.
        let baseline_source = "module Library\nlet pair x y = (x, y)\n"
        let updated_source = "module Library\nlet pair x y = let t = (x, y) in t\n"

        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(
            result.RudeEdits,
            fun rude -> rude.Kind = RudeEditKind.NotSupportedByRuntime && rude.Message.Contains "GenericUpdateMethod"
        )

    [<Fact>]
    let ``generic class member body edit without GenericUpdateMethod produces NotSupportedByRuntime`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type Container<'T>(value: 'T) =
    member _.Describe() = "Hello " + value.ToString()
"""
        let updated_source = """
module Library
type Container<'T>(value: 'T) =
    member _.Describe() = "Welcome " + value.ToString()
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("GenericUpdateMethod", rudeEdit.Message)

    [<Fact>]
    let ``generic class member body edit with GenericUpdateMethod produces method body edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type Container<'T>(value: 'T) =
    member _.Describe() = "Hello " + value.ToString()
"""
        let updated_source = """
module Library
type Container<'T>(value: 'T) =
    member _.Describe() = "Welcome " + value.ToString()
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "GenericUpdateMethod" ]
        let result = harness.DiffWith capabilities baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)

    [<Fact>]
    let ``non-generic body edit needs no GenericUpdateMethod capability`` () =
        use harness = new DiffTestHarness()
        let baseline_source = "module Library\nlet value () = 1\n"
        let updated_source = "module Library\nlet value () = 2\n"

        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // BaselineOnly still applies plain method-body edits of non-generic members.
        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)

    [<Fact>]
    let ``adding generic function without GenericAddMethodToExistingType produces NotSupportedByRuntime`` () =
        use harness = new DiffTestHarness()
        let baseline_source = "module Library\nlet value () = 1\n"
        let updated_source = "module Library\nlet value () = 1\nlet pair x y = (x, y)\n"

        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        // AddMethodToExistingType alone is not enough for a generic method.
        let capabilities = EditAndContinueCapabilities.Parse [ "AddMethodToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("GenericAddMethodToExistingType", rudeEdit.Message)

    [<Fact>]
    let ``adding method to generic class without GenericAddMethodToExistingType produces NotSupportedByRuntime`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type Container<'T>(value: 'T) =
    member _.Get() = value
"""
        let updated_source = """
module Library
type Container<'T>(value: 'T) =
    member _.Get() = value
    member _.GetAgain() = value
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities = EditAndContinueCapabilities.Parse [ "AddMethodToExistingType" ]
        let result = harness.DiffWith capabilities baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.NotSupportedByRuntime, rudeEdit.Kind)
        Assert.Contains("GenericAddMethodToExistingType", rudeEdit.Message)

    [<Fact>]
    let ``adding field to generic class without GenericAddFieldToExistingType produces NotSupportedByRuntime`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
type Container<'T>(value: 'T) =
    member _.Get() = value
"""
        let updated_source = """
module Library
type Container<'T>(value: 'T) =
    [<DefaultValue>] val mutable Extra: int
    member _.Get() = value
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let capabilities =
            EditAndContinueCapabilities.Parse [ "AddInstanceFieldToExistingType"; "GenericUpdateMethod" ]

        let result = harness.DiffWith capabilities baseline updated

        Assert.Contains(
            result.RudeEdits,
            fun rude ->
                rude.Kind = RudeEditKind.NotSupportedByRuntime
                && rude.Message.Contains "GenericAddFieldToExistingType"
        )

    // --- Parity characterization: structural edits to NON-struct-state-machine CEs ---
    // task {} lowers to a struct resumable state machine, so adding/removing a step is a
    // StateMachineShapeChange rude edit (see the task tests above). async/seq/inner functions do
    // NOT use struct resumable code, so the same structural edit should classify differently (and,
    // we expect, more permissively, matching C#). These tests pin that distinction. The positive
    // (Empty rude edits) assertions encode the expected C#-parity outcome; if F# is stricter than
    // predicted, the failure documents exactly where.

    [<Fact>]
    let ``async let-bang addition is not a struct state machine rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let runAsync () =
    async {
        let! value = async { return 1 }
        return value + 1
    }
"""
        let updated_source = """
module Library
let runAsync () =
    async {
        let! value = async { return 1 }
        let! extra = async { return 2 }
        return value + extra
    }
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.DiffWith allCapabilities baseline updated

        // async lowers to continuation closures, not a struct resumable state machine: adding a
        // let! adds a continuation lambda (allowed with NewTypeDefinition/AddMethodToExistingType)
        // and edits the prior continuation body. Unlike task, this should NOT be rude.
        Assert.DoesNotContain(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.StateMachineShapeChange)
        Assert.Empty(result.RudeEdits)

    [<Fact>]
    let ``seq yield addition is not a struct state machine rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let numbers () =
    seq {
        yield 1
        yield 2
    }
"""
        let updated_source = """
module Library
let numbers () =
    seq {
        yield 1
        yield 2
        yield 3
    }
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.DiffWith allCapabilities baseline updated

        // seq {} lowers via the sequence-expression -> generated IEnumerable object path
        // (ConvertSequenceExprToObject), not resumable struct code. Adding a yield must not be a
        // StateMachineShapeChange; characterizing whether it lands as an allowed body update or a
        // synthesized-declaration change is the point of this test.
        Assert.DoesNotContain(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.StateMachineShapeChange)

    [<Fact>]
    let ``adding an inner function is not a struct state machine rude edit`` () =
        use harness = new DiffTestHarness()
        let baseline_source = """
module Library
let compute (x: int) =
    x + 1
"""
        let updated_source = """
module Library
let compute (x: int) =
    let helper y = y * 2
    helper x + 1
"""
        harness.Rewrite(baseline_source)
        let baseline = harness.Compile()
        harness.Rewrite(updated_source)
        let updated = harness.Compile()

        let result = harness.DiffWith allCapabilities baseline updated

        // An inner function lowers to a closure/local method, the same family as a lambda: adding
        // one should be an additive (allowed) edit with full capabilities, never a state machine
        // shape change.
        Assert.DoesNotContain(result.RudeEdits, fun rude -> rude.Kind = RudeEditKind.StateMachineShapeChange)
        Assert.Empty(result.RudeEdits)

    [<Fact>]
    let ``attribute and parameter updates report their runtime capabilities`` () =
        use harness = new DiffTestHarness()

        harness.Rewrite(
            "module Library\n[<System.Obsolete(\"old\")>]\nlet value (oldName: int) = oldName + 1\n"
        )

        let baseline = harness.Compile()

        harness.Rewrite(
            "module Library\n[<System.Obsolete(\"new\")>]\nlet value (newName: int) = newName + 1\n"
        )

        let updated = harness.Compile()
        let result = harness.DiffWith allCapabilities baseline updated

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
    let ``abstract member metadata change fails closed`` (before: string, after: string) =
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
    let ``ParamArray attribute change fails closed`` (before: string, after: string) =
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
    let ``field property and union case attribute changes fail closed`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.moduleHeader + before)
        let baseline = harness.Compile()
        harness.Rewrite(Sources.moduleHeader + after)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.TypeLayoutChange)

    [<Fact>]
    let ``unchanged abstract member metadata produces no edits`` () =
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
    let ``intrinsic parameter identities survive independent compilations`` (parameterType: string) =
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
    let ``extension receiver rename reports parameter updates`` () =
        use harness = new DiffTestHarness()
        let source = "module Library\ntype C() = class end\nmodule Extensions =\n    type C with\n        member this.M(x: int) = x\n"
        harness.Rewrite(source)
        let baseline = harness.Compile()
        harness.Rewrite(source.Replace("member this.", "member that."))
        let updated = harness.Compile()

        let result = harness.DiffWith (EditAndContinueCapabilities.Parse [ "Baseline"; "UpdateParameters" ]) baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(Some 2, edit.Symbol.TotalArgCount)
        Assert.Equal(
            Some [ RuntimeTypeIdentity.NamedType("Library.C", []); RuntimeTypeIdentity.NamedType("System.Int32", []) ],
            edit.Symbol.ParameterTypeIdentities)
        Assert.Equal(Some "Library.Extensions", edit.ContainingEntity)
        assertRequiredCapabilities [ "Baseline"; "UpdateParameters" ] result

    [<Fact>]
    let ``constructor parameter rename reports parameter updates`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.moduleHeader + "type C(before: int) = class end")
        let baseline = harness.Compile()
        harness.Rewrite(Sources.moduleHeader + "type C(after: int) = class end")
        let updated = harness.Compile()

        let result = harness.DiffWith (EditAndContinueCapabilities.Parse [ "Baseline"; "UpdateParameters" ]) baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits |> List.filter (fun edit -> edit.Symbol.CompiledName = Some ".ctor"))
        Assert.Equal(Some 1, edit.Symbol.TotalArgCount)
        assertRequiredCapabilities [ "Baseline"; "UpdateParameters" ] result
