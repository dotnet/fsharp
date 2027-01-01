namespace FSharp.Compiler.Service.Tests.HotReload

open System
open System.IO
open System.Reflection
open Microsoft.FSharp.Reflection
open Xunit

open Internal.Utilities.Library

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Text
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeBasics
open FSharp.Compiler.TypedTreeDiff
open FSharp.Compiler.TypedTreeOps

open FSharp.Compiler.Service.Tests.Common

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

    member this.CompileDeclaration(declaration: string) =
        this.Rewrite("module Library\nlet unchanged () = ()\n" + declaration + "\n")
        this.Compile()

    member _.Diff baseline updated =
        let tcGlobals, baselineImpl = baseline
        let _, updatedImpl = updated
        diffImplementationFile tcGlobals baselineImpl updatedImpl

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

    let inlineFunctionAndCaller increment argument =
        $"{moduleHeader}let inline f x = x + %d{increment}\nlet g () = f %d{argument}\n"

    let genericParameterAttribute =
        moduleHeader
        + "[<System.AttributeUsage(System.AttributeTargets.GenericParameter)>]\n"
        + "type P(value: string) =\n"
        + "    inherit System.Attribute()\n"
        + "    member _.Value = value\n"

    let deeplyNestedFunction operandCount terminalValue =
        moduleHeader + "let value (x: int) = x" + String.replicate operandCount " + 1" + $" + {terminalValue}\n"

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

    [<Theory>]
    [<InlineData("exception E of int", "exception E of string")>]
    [<InlineData("do printfn \"a\"", "do printfn \"b\"")>]
    [<InlineData("", "do printfn \"b\"")>]
    [<InlineData("do printfn \"a\"", "")>]
    [<InlineData("type C() = static member val P = 1 with get, set", "type C() = static member val P = 2 with get, set")>]
    member _.``edits to exception layout or one-time initialization require restart`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        let compile = harness.CompileDeclaration

        let baseline = compile before
        let unchanged = harness.Diff baseline (compile before)
        Assert.Empty(unchanged.SemanticEdits)
        Assert.Empty(unchanged.RudeEdits)
        let changed = harness.Diff baseline (compile after)
        Assert.NotEmpty(changed.RudeEdits)

    [<Theory>]
    [<InlineData("let first x y = x", "let first x y = y", "SignatureChange")>]
    [<InlineData("type C() = member _.M x y = x", "type C() = member _.M x y = y", "SignatureChange")>]
    [<InlineData("type A = int\nlet f (x: A) = x", "type A = string\nlet f (x: A) = x", "TypeLayoutChange")>]
    [<InlineData("[<System.Obsolete>]\nmodule M =\n    let f () = 1", "module M =\n    let f () = 1", "TypeLayoutChange")>]
    [<InlineData("module private M =\n    let f () = 1", "module M =\n    let f () = 1", "TypeLayoutChange")>]
    [<InlineData("", "module M =\n    begin end", "DeclarationAdded")>]
    [<InlineData("let f = List.map ((+) 1)", "let f = List.map ((+) 2)", "Unsupported")>]
    [<InlineData("let mutable counter = 0\ndo counter <- 5\nlet snapshot = counter",
                 "let mutable counter = 0\nlet snapshot = counter\ndo counter <- 5",
                 "Unsupported")>]
    [<InlineData("let a = System.Console.ReadLine()\nlet b = System.Console.ReadLine()",
                 "let b = System.Console.ReadLine()\nlet a = System.Console.ReadLine()",
                 "Unsupported")>]
    [<InlineData("let mutable first = 1", "let mutable first = 1\nlet mutable second = 2\ndo first <- 3", "Unsupported")>]
    [<InlineData("let mutable first = 1", "let mutable first = 1\nlet mutable second = (first <- 3; 2)", "Unsupported")>]
    [<InlineData("", "let line = System.Console.ReadLine()", "Unsupported")>]
    [<InlineData("let mutable first = 1", "let mutable first = 2\nlet mutable second = 2", "Unsupported")>]
    [<InlineData("let mutable first = 1\nlet mutable other = 3",
                 "let mutable other = 3\nlet mutable first = 1\nlet mutable second = 2",
                 "Unsupported")>]
    [<InlineData("let mutable total = 1", "[<System.ComponentModel.Description(\"a\")>]\nlet mutable total = 1", "SignatureChange")>]
    [<InlineData("let f () = 1", "[<ReflectedDefinition>]\nlet f () = 1", "SignatureChange")>]
    [<InlineData("let f () = 1", "[<System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)>]\nlet f () = 1", "SignatureChange")>]
#if NET5_0_OR_GREATER
    [<InlineData("let f () = 1", "[<System.Runtime.CompilerServices.SkipLocalsInit>]\nlet f () = 1", "SignatureChange")>]
#endif
    [<InlineData("let inline f x = x + 1", "[<System.ComponentModel.Description(\"a\")>]\nlet inline f x = x + 1", "SignatureChange")>]
    [<InlineData("type C() =\n    member _.P = 1",
                 "type C() =\n    [<System.ComponentModel.Description(\"a\")>]\n    member _.P = 1",
                 "SignatureChange")>]
    [<InlineData("[<Struct; NoComparison; NoEquality>]\ntype S =\n    val X: int",
                 "[<Struct; NoComparison; NoEquality>]\ntype S =\n    val X: int\n    val Y: int",
                 "TypeLayoutChange")>]
    [<InlineData("type C() =\n    member _.M() = 1",
                 "type C() =\n    [<DefaultValue>] static val mutable private S: int\n    member _.M() = 1",
                 "TypeLayoutChange")>]
    [<InlineData("[<System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)>]\ntype C =\n    new() = {}\n    member _.M() = 1",
                 "[<System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)>]\ntype C =\n    [<DefaultValue>] val mutable Slot: int\n    new() = {}\n    member _.M() = 1",
                 "TypeLayoutChange")>]
    [<InlineData("type C() =\n    [<DefaultValue>] val mutable Slot: int\n    member _.M() = 1",
                 "type C() =\n    [<DefaultValue>] val mutable Slot: string\n    member _.M() = 1",
                 "TypeLayoutChange")>]
    [<InlineData("let f () = 1", "[<System.ComponentModel.Description(\"a\")>]\nlet f () = 1", "SignatureChange")>]
    [<InlineData("[<System.ComponentModel.Description(\"a\")>]\nlet f () = 1", "[<System.ComponentModel.Description(\"b\")>]\nlet f () = 1", "SignatureChange")>]
    [<InlineData("[<System.ComponentModel.Description(\"a\")>]\nlet f () = 1", "let f () = 1", "SignatureChange")>]
    [<InlineData("type C() =\n    member _.M() = 1", "type C() =\n    [<System.Obsolete(\"b\")>]\n    member _.M() = 1", "SignatureChange")>]
    [<InlineData("[<System.Obsolete(\"before\")>]\nlet value = System.Random().Next()", "[<System.Obsolete(\"after\")>]\nlet value = System.Random().Next()", "SignatureChange")>]
    member _.``edits to inferred signatures, entities or startup order require restart``
        (before: string, after: string, expectedKind: string)
        =
        use harness = new DiffTestHarness()

        let compile = harness.CompileDeclaration

        let baseline = compile before
        let unchanged = harness.Diff baseline (compile before)
        Assert.Empty(unchanged.SemanticEdits)
        Assert.Empty(unchanged.RudeEdits)
        let changed = harness.Diff baseline (compile after)
        Assert.Empty(changed.SemanticEdits)
        Assert.Contains(changed.RudeEdits, fun edit -> string edit.Kind = expectedKind)

    [<Theory>]
    [<InlineData("type C(name: string) =\n    member _.M() = \"\"", "type C(name: string) =\n    member _.M() = name", "binds 'name'")>]
    [<InlineData("type C(``first@name``: string) =\n    member _.M() = \"\"",
                 "type C(``first@name``: string) =\n    member _.M() = ``first@name``",
                 "binds 'first@name'")>]
    [<InlineData("type C() =\n    let start = 5\n    member _.M() = 1", "type C() =\n    let start = 5\n    member _.M() = start", "binds 'start'")>]
    [<InlineData("type C() =\n    member _.M() = 1", "type C() as this =\n    member _.M() = 1", "self-referential-constructor")>]
    member _.``a field for a value that instances already hold, or for a self identifier, changes the layout``
        (before: string, after: string, reason: string)
        =
        use harness = new DiffTestHarness()

        let changed = harness.Diff (harness.CompileDeclaration before) (harness.CompileDeclaration after)

        Assert.Contains(
            changed.RudeEdits,
            fun edit -> edit.Kind = RudeEditKind.TypeLayoutChange && edit.Message.IndexOf(reason, StringComparison.Ordinal) >= 0
        )

    [<Theory>]
    [<InlineData("type C() =\n    member _.M() = 1", "type C() =\n    [<DefaultValue>] val mutable Slot: int\n    member _.M() = 1", "Field", "Slot")>]
    [<InlineData("type C() =\n    member _.M() = 1", "type C() =\n    let mutable total = 1\n    member _.M() = total", "Field", "total")>]
    [<InlineData("type C() =\n    member _.M() = 1", "type C() =\n    let start = 5\n    member _.M() = start", "Field", "start")>]
    [<InlineData("", "let mutable total = 41", "Value", "total")>]
    [<InlineData("", "let text = \"hello\"", "Value", "text")>]
    [<InlineData("let mutable first = 1", "let mutable first = 1\nlet mutable second = 2", "Value", "second")>]
    [<InlineData("do printfn \"a\"\nlet mutable first = 1",
                 "do printfn \"a\"\nlet mutable second = 2\nlet mutable first = 1",
                 "Value",
                 "second")>]
    member _.``an instance field of a class or a value that adds to the initialization of a file is a declaration addition``
        (before: string, after: string, kind: string, name: string)
        =
        use harness = new DiffTestHarness()

        let changed = harness.Diff (harness.CompileDeclaration before) (harness.CompileDeclaration after)
        let edit = Assert.Single(changed.RudeEdits)
        Assert.Equal(RudeEditKind.DeclarationAdded, edit.Kind)
        Assert.Equal(kind, string edit.Symbol.Value.Kind)
        Assert.Equal(name, edit.Symbol.Value.LogicalName)

    [<Theory>]
    [<InlineData("type C() =\n    static let x = 1\n    member _.M() = x + 1", "type C() =\n    static let x = 1\n    member _.M() = x + 2", "M")>]
    [<InlineData("type C() =\n    let x = 1\n    member _.X = x", "type C() =\n    let x = 2\n    member _.X = x", ".ctor")>]
    [<InlineData("type C() =\n    member val P = 1 with get, set", "type C() =\n    member val P = 2 with get, set", ".ctor")>]
    [<InlineData("module M =\n    do printfn \"a\"\n    let f () = 1", "module M =\n    do printfn \"a\"\n    let f () = 2", "f")>]
    [<InlineData("exception E of int\nlet f () = 1", "exception E of int\nlet f () = 2", "f")>]
    [<InlineData("let empty<'T> : 'T list = []", "let empty<'T> : 'T list = List.empty", "empty")>]
    [<InlineData("let f = fun x -> x + 1", "let f = fun x -> x + 2", "f")>]
    [<InlineData("let (|P|_|) (v: int) = if v > 0 then Some v else None\nlet f a b = match a, b with | P x, P y -> x - y | _ -> 0",
                 "let (|P|_|) (v: int) = if v > 0 then Some v else None\nlet f a b = match a, b with | P y, P x -> x - y | _ -> 0",
                 "f")>]
    member _.``method edits beside one-time initialization stay method body edits``
        (before: string, after: string, expectedMethod: string)
        =
        use harness = new DiffTestHarness()

        let compile declaration =
            harness.Rewrite(Sources.moduleHeader + declaration + "\n")
            harness.Compile()

        let result = harness.Diff (compile before) (compile after)

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)
        Assert.Equal(expectedMethod, edit.Symbol.LogicalName)

    [<Theory>]
    [<InlineData("exception E of int")>]
    [<InlineData("do printfn \"a\"")>]
    [<InlineData("module M =\n    do printfn \"a\"\n    let value = 1")>]
    [<InlineData("let (|Even|Odd|) v = if v % 2 = 0 then Even else Odd\nlet classify v = match v with Even -> 1 | Odd -> 2")>]
    [<InlineData("let (|Even|Odd|) v = if v % 2 = 0 then Even else Odd\nlet kind = match 3 with Even -> 1 | Odd -> 2")>]
    member _.``recompiled or moved declarations produce no edits`` (declaration: string) =
        use harness = new DiffTestHarness()

        let compile leadingLines =
            harness.Rewrite(Sources.moduleHeader + leadingLines + declaration + "\n")
            harness.Compile()

        let baseline = compile ""

        for updated in [ compile ""; compile "\n// moved\n\n" ] do
            let result = harness.Diff baseline updated
            Assert.Empty(result.SemanticEdits)
            Assert.Empty(result.RudeEdits)

    [<Theory>]
    [<InlineData("let f (x: string) = 1", "let f (x: string | null) = 1", "SignatureChange")>]
    [<InlineData("type R = { X: string }", "type R = { X: string | null }", "TypeLayoutChange")>]
    [<InlineData("type I = abstract M: string -> int", "type I = abstract M: (string | null) -> int", "TypeLayoutChange")>]
    member _.``nullable annotation change requires restart`` (before: string, after: string, expectedKind: string) =
        use harness = new DiffTestHarness([| "--checknulls+" |])

        let compile declaration =
            harness.Rewrite(Sources.moduleHeader + declaration + "\n")
            harness.Compile()

        let baseline = compile before
        let unchanged = harness.Diff baseline (compile before)
        Assert.Empty(unchanged.SemanticEdits)
        Assert.Empty(unchanged.RudeEdits)
        let changed = harness.Diff baseline (compile after)
        Assert.Contains(changed.RudeEdits, fun edit -> string edit.Kind = expectedKind)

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

    [<Fact>]
    member _.``reference-equal implementation file uses fast path`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.functionReturning "1")
        let baseline = harness.Compile()

        let result = harness.Diff baseline baseline

        Assert.Empty(result.SemanticEdits)
        Assert.Empty(result.RudeEdits)

    [<Fact>]
    member _.``long statement chain produces a method body edit`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.deeplySequentialFunction 600 1)
        let baseline = harness.Compile()
        harness.Rewrite(Sources.deeplySequentialFunction 600 2)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)

    [<Fact>]
    member _.``statement chain identity does not consume the process stack`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.functionReturning "1")
        let tcGlobals, baselineImpl = harness.Compile()

        let statementChain =
            let unitExpr = Expr.Const(Const.Unit, Range.range0, tcGlobals.unit_ty)
            let mutable chain = Expr.Const(Const.Int32 1, Range.range0, tcGlobals.int_ty)

            for _ in 1..100_000 do
                chain <- Expr.Sequential(unitExpr, chain, SequentialOpKind.NormalSeq, Range.range0)

            chain

        let updatedImpl = Sources.replaceBindingBodies statementChain baselineImpl
        let result = harness.Diff (tcGlobals, baselineImpl) (tcGlobals, updatedImpl)

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)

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
        Assert.True(edit.BaselineHash.IsSome)
        Assert.True(edit.UpdatedHash.IsSome)
        Assert.NotEqual(edit.BaselineHash, edit.UpdatedHash)

        let reverseResult = harness.Diff updated baseline
        let reverseEdit = Assert.Single(reverseResult.SemanticEdits)
        Assert.Empty(reverseResult.RudeEdits)
        Assert.Equal(edit.BaselineHash, reverseEdit.UpdatedHash)
        Assert.Equal(edit.UpdatedHash, reverseEdit.BaselineHash)

    [<Fact>]
    member _.``inline body change requires restart`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.inlineFunctionAndCaller 1 1)
        let baseline = harness.Compile()
        harness.Rewrite(Sources.inlineFunctionAndCaller 2 1)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits)
        Assert.Equal(RudeEditKind.InlineChange, rudeEdit.Kind)
        Assert.Equal(Some "f", rudeEdit.Symbol |> Option.map _.LogicalName)

    [<Fact>]
    member _.``unchanged inline function permits caller body update`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.inlineFunctionAndCaller 1 1)
        let baseline = harness.Compile()
        harness.Rewrite(Sources.inlineFunctionAndCaller 1 2)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)
        Assert.Equal("g", edit.Symbol.LogicalName)

    [<Fact>]
    member _.``field-backed module value initializer update fails closed`` () =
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
    member _.``adding an unclassified declaration fails closed`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\nlet existing () = 1\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\nlet existing () = 1\nlet added () = 2\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        let rudeEdit = Assert.Single(result.RudeEdits |> List.filter (fun edit -> edit.Symbol |> Option.exists (fun symbol -> symbol.LogicalName = "added")))
        Assert.Equal(RudeEditKind.DeclarationAdded, rudeEdit.Kind)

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
    member _.``removing a middle overload reports only the removed declaration`` () =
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
namespace A
type C() = class end
namespace B
type C() = class end
module Library =
    let value (x: A.C) = x
"""

        let updatedSource = baselineSource.Replace("(x: A.C)", "(x: C)")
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
    member _.``attribute payload change fails closed`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite("module Library\n[<System.Obsolete(\"before\")>]\nlet value () = 1\n")
        let baseline = harness.Compile()
        harness.Rewrite("module Library\n[<System.Obsolete(\"after\")>]\nlet value () = 1\n")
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
    member _.``adding a constructor fails closed`` () =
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
                edit.Kind = RudeEditKind.DeclarationAdded
                && (edit.Symbol |> Option.exists (fun symbol -> symbol.LogicalName = ".ctor"))
        )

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
    [<InlineData("member _.M(x: int) = x", "member _.M(y: int) = y")>]
    member _.``parameter metadata change fails closed`` (before: string, after: string) =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.moduleHeader + "type C() = " + before)
        let baseline = harness.Compile()
        harness.Rewrite(Sources.moduleHeader + "type C() = " + after)
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.SignatureChange)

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


    [<Fact>]
    member _.``extension receiver rename requires a restart`` () =
        use harness = new DiffTestHarness()
        let source = "module Library\ntype C() = class end\nmodule Extensions =\n    type C with\n        member this.M(x: int) = x\n"
        harness.Rewrite(source)
        let baseline = harness.Compile()
        harness.Rewrite(source.Replace("member this.", "member that."))
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.SignatureChange)

    [<Fact>]
    member _.``constructor parameter rename requires a restart`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.moduleHeader + "type C(before: int) = member _.Value = before")
        let baseline = harness.Compile()
        harness.Rewrite(Sources.moduleHeader + "type C(after: int) = member _.Value = after")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Contains(result.RudeEdits, fun edit -> edit.Kind = RudeEditKind.SignatureChange)

    [<Theory>]
    [<InlineData("type I<'T> = interface end", "type I<'U> = interface end", "TypeLayoutChange")>]
    [<InlineData("type C<[<P(\"a\")>] 'T>() = class end", "type C<[<P(\"b\")>] 'T>() = class end", "TypeLayoutChange")>]
    [<InlineData("type C<'T>() = class end", "type C<[<P(\"a\")>] 'T>() = class end", "TypeLayoutChange")>]
    [<InlineData("type I = abstract M<[<P(\"a\")>] 'T> : 'T -> int", "type I = abstract M<[<P(\"b\")>] 'T> : 'T -> int", "TypeLayoutChange")>]
    [<InlineData("type C<'K>() = member _.M<[<P(\"a\")>] 'T>(x: 'T) = x", "type C<'K>() = member _.M<[<P(\"b\")>] 'T>(x: 'T) = x", "SignatureChange")>]
    [<InlineData("let f<[<P(\"a\")>] 'T> (x: 'T) = x", "let f<[<P(\"b\")>] 'T> (x: 'T) = x", "SignatureChange")>]
    [<InlineData("let f<'T> (x: 'T) = x", "let f<[<P(\"a\")>] 'T> (x: 'T) = x", "SignatureChange")>]
    member _.``generic parameter name or attribute change requires restart`` (before: string, after: string, expectedKind: string) =
        use harness = new DiffTestHarness()

        let compile declaration =
            harness.Rewrite(Sources.genericParameterAttribute + declaration + "\n")
            harness.Compile()

        let baseline = compile before
        let unchanged = harness.Diff baseline (compile before)
        Assert.Empty(unchanged.SemanticEdits)
        Assert.Empty(unchanged.RudeEdits)
        let changed = harness.Diff baseline (compile after)
        Assert.Empty(changed.SemanticEdits)
        Assert.Contains(changed.RudeEdits, fun edit -> string edit.Kind = expectedKind)

    [<Theory>]
    [<InlineData("type C<[<P(\"a\")>] 'T>() = member _.M(x: 'T, n: int) = n + 1", "type C<[<P(\"a\")>] 'T>() = member _.M(x: 'T, n: int) = n + 2", "M")>]
    [<InlineData("type C() = member _.M<[<P(\"a\")>] 'T>(x: 'T, n: int) = n + 1", "type C() = member _.M<[<P(\"a\")>] 'T>(x: 'T, n: int) = n + 2", "M")>]
    [<InlineData("let f<[<P(\"a\")>] 'T> (x: 'T) (n: int) = n + 1", "let f<[<P(\"a\")>] 'T> (x: 'T) (n: int) = n + 2", "f")>]
    member _.``body edit beside generic parameter attributes stays a method body edit``
        (before: string, after: string, expectedMethod: string)
        =
        use harness = new DiffTestHarness()

        let compile declaration =
            harness.Rewrite(Sources.genericParameterAttribute + declaration + "\n")
            harness.Compile()

        let result = harness.Diff (compile before) (compile after)

        Assert.Empty(result.RudeEdits)
        let edit = Assert.Single(result.SemanticEdits)
        Assert.Equal(SemanticEditKind.MethodBody, edit.Kind)
        Assert.Equal(expectedMethod, edit.Symbol.LogicalName)

    [<Fact>]
    member _.``erased measure parameter rename produces no edits`` () =
        use harness = new DiffTestHarness()
        harness.Rewrite(Sources.moduleHeader + "type I<[<Measure>] 'u> = interface end\n")
        let baseline = harness.Compile()
        harness.Rewrite(Sources.moduleHeader + "type I<[<Measure>] 'v> = interface end\n")
        let updated = harness.Compile()

        let result = harness.Diff baseline updated

        Assert.Empty(result.SemanticEdits)
        Assert.Empty(result.RudeEdits)
