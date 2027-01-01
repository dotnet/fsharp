module FSharp.Editor.Tests.CodeFixes.AnalyzerCodeFixTests

open System
open System.Collections.Generic
open System.Collections.Immutable
open System.ComponentModel.Composition
open System.IO
open System.Runtime.CompilerServices
open System.Runtime.Remoting.Messaging
open System.Runtime.Remoting.Proxies
open System.Threading

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks
open Microsoft.VisualStudio.Language.Intellisense
open Microsoft.VisualStudio.Text
open Microsoft.VisualStudio.Text.Operations
open Microsoft.VisualStudio.Threading
open Microsoft.VisualStudio.Utilities
open Xunit

open FSharp.Editor.Tests.Helpers
open FSharp.Editor.Tests.Refactors.RefactorTestFramework

let private compile name code =
    lazy (FSharp.Test.Compiler.compileAnalyzer name code)

let private emptyString =
    compile
        "EditorFixAnalyzer"
        """
module EditorFixAnalyzer
open FSharp.Analyzers
[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "EDF0001" {
              onSyntax (fun (c: Context<ISynConstString>) ->
                  let finding = Diagnostic.create c.Span "Use a named value"
                  let fix title replacement = Diagnostic.withFix title [ { Span = c.Span; NewText = replacement } ]
                  let named = fix "Use String.Empty" "System.String.Empty"
                  let literal = fix "Use a literal" "\"replacement\""
                  match c.Node.Text with
                  | "without" -> c.Emit finding
                  | "error" -> finding |> Diagnostic.withSeverity Severity.Error |> named |> c.Emit
                  | _ when c.Span.StartLine % 2 = 0 -> finding |> named |> literal |> c.Emit
                  | _ -> finding |> literal |> named |> c.Emit)
          } ]
"""

let private additionalFix =
    compile
        "AdditionalFixAnalyzer"
        """
module AdditionalFixAnalyzer
open FSharp.Analyzers
[<AnalyzerExport>]
let register () =
    configured [ "EDF0002" ] (fun project ->
        let file = List.exactlyOne project.AdditionalFiles
        [ rule "EDF0002" {
            onSyntax (fun (c: Context<ISynConstString>) ->
                let span = { c.Span with FileName = file.Path; StartLine = 1; StartColumn = 0; EndLine = 1; EndColumn = 0 }
                Diagnostic.create c.Span "Track"
                |> Diagnostic.withLineInsertionFix "Track API" [ { Span = span; NewText = c.Node.Text + "\n" } ]
                |> c.Emit)
        } ])
"""

let private undoProxy<'T> invoke =
    let proxy =
        { new RealProxy(typeof<'T>) with
            member _.Invoke message =
                let call = message :?> IMethodCallMessage
                ReturnMessage(invoke call.MethodName call.Args, null, 0, call.LogicalCallContext, call)
        }

    proxy.GetTransparentProxy() :?> 'T

// The standalone editor catalog has text buffers, but no VS shell undo history.
[<Export(typeof<ITextUndoHistoryRegistry>)>]
type HeadlessAnalyzerUndoRegistry() =
    let histories = ConditionalWeakTable<obj, ITextUndoHistory>()

    let history () =
        let undo, redo = Stack<ITextUndoPrimitive[]>(), Stack<ITextUndoPrimitive[]>()

        undoProxy<ITextUndoHistory> (fun name args ->
            match name with
            | "CreateTransaction" ->
                let primitives = ResizeArray<ITextUndoPrimitive>()
                let mutable completed = false

                undoProxy<ITextUndoTransaction> (fun name args ->
                    match name with
                    | "AddUndo" -> primitives.Add(args[0] :?> ITextUndoPrimitive)
                    | "Complete" ->
                        undo.Push(primitives.ToArray())
                        redo.Clear()
                        completed <- true
                    | "Dispose" when not completed ->
                        for i = primitives.Count - 1 downto 0 do
                            primitives[i].Undo()
                    | "Dispose" -> ()
                    | _ -> invalidOp name

                    null)
                |> box
            | "Undo"
            | "Redo" ->
                Assert.Equal(1, unbox<int> args[0])

                if name = "Undo" then
                    let edits = undo.Pop()

                    for i = edits.Length - 1 downto 0 do
                        edits[i].Undo()

                    redo.Push edits
                else
                    let edits = redo.Pop()
                    Array.iter (fun (edit: ITextUndoPrimitive) -> edit.Do()) edits
                    undo.Push edits

                null
            | _ -> invalidOp name)

    [<Export(typeof<JoinableTaskContext>)>]
    member val Threading = new JoinableTaskContext() with get

    interface ITextUndoHistoryRegistry with
        member _.RegisterHistory context =
            histories.GetValue(context, fun _ -> history ())

        member _.GetHistory context =
            match histories.TryGetValue context with
            | true, history -> history
            | _ -> null

        member _.TryGetHistory(context, history: byref<ITextUndoHistory>) =
            histories.TryGetValue(context, &history)

        member _.AttachHistory(context, history) = histories.Add(context, history)

        member _.RemoveHistory _ =
            invalidOp "The fixture owns its undo histories."

type private Fixture =
    {
        Workspace: AdhocWorkspace
        Document: DocumentId
        Buffer: ITextBuffer
        Source: ISuggestedActionsSource
        Categories: ISuggestedActionCategoryRegistryService
        Undo: ITextUndoHistoryRegistry
    }

    member this.At(mark: string) =
        let snapshot = this.Buffer.CurrentSnapshot
        let position = snapshot.GetText().IndexOf(mark, StringComparison.Ordinal)
        SnapshotSpan(snapshot, position, 0)

    member this.Actions(range, categories) =
        let sets = ResizeArray<SuggestedActionSet>()

        let collector =
            { new ISuggestedActionSetCollector with
                member _.Priority = DefaultOrderings.Default
                member _.Add set = sets.Add set
                member _.Complete() = ()
            }

        (this.Source :?> IAsyncSuggestedActionsSource)
            .GetSuggestedActionsAsync(categories, range, ImmutableArray.Create collector, CancellationToken.None)
            .GetAwaiter()
            .GetResult()

        sets

    member this.Action(mark, title) =
        this.Actions(this.At mark, this.Categories.Any)
        |> Seq.collect _.Actions
        |> Seq.filter (fun action -> action.DisplayText = title)
        |> Assert.Single

    member this.Text(id: DocumentId) =
        (this.Workspace.CurrentSolution.GetDocument(id).GetTextAsync() |> GetTaskResult).ToString()

let private check (code: string) options configure test =
    let exports = createExportProvider ()
    let buffers = exports.GetExport<ITextBufferFactoryService>().Value
    let buffer = buffers.CreateTextBuffer(code, buffers.TextContentType)
    let projectId = ProjectId.CreateNewId()

    let document =
        RoslynTestHelpers.CreateDocumentInfo projectId "C:\\test.fs" code
        |> fun document -> document.WithTextLoader(TextLoader.From(buffer.AsTextContainer(), VersionStamp.Create()))

    use context =
        new TestContext(RoslynTestHelpers.CreateSolution [ RoslynTestHelpers.CreateProjectInfo projectId "C:\\test.fsproj" [ document ] ])

    let workspace = context.Solution.Workspace :?> AdhocWorkspace

    RoslynTestHelpers.SetProjectOptions
        projectId
        context.Solution
        { RoslynTestHelpers.DefaultProjectOptions with
            OtherOptions = options
        }

    let solution = configure document.Id context.Solution
    Assert.True(workspace.TryApplyChanges solution)
    workspace.OpenDocument document.Id

    let provider =
        exports.GetExports<ISuggestedActionsSourceProvider>()
        |> Seq.map _.Value
        |> Seq.find (fun provider -> provider :? AnalyzerSuggestedActionsSourceProvider)

    use published = new ManualResetEventSlim()
    use source = provider.CreateSuggestedActionsSource(null, buffer)
    source.SuggestedActionsChanged.Add(fun _ -> published.Set())

    let diagnostics =
        FSharpDocumentDiagnosticAnalyzer.GetDiagnostics(workspace.CurrentSolution.GetDocument document.Id, DiagnosticsType.Semantic)
        |> CancellableTask.startWithoutCancellation
        |> GetTaskResult

    Assert.Contains(
        diagnostics,
        fun diagnostic ->
            diagnostic.Id.StartsWith("EDF", StringComparison.Ordinal)
            || diagnostic.Id = "RS0016"
    )

    Assert.True(published.Wait(TimeSpan.FromSeconds 10), "The source did not publish analyzer fixes.")

    test
        {
            Workspace = workspace
            Document = document.Id
            Buffer = buffer
            Source = source
            Categories = exports.GetExport<ISuggestedActionCategoryRegistryService>().Value
            Undo = exports.GetExport<ITextUndoHistoryRegistry>().Value
        }

let private analyzer path = "--analyzer:" + path
let private unchanged _ solution = solution
let private both = "module M\nlet a = \"\"\nlet b = \"\""

let private fixAll (action: ISuggestedAction) scope =
    action.GetActionSetsAsync(CancellationToken.None)
    |> GetTaskResult
    |> Seq.collect _.Actions
    |> Seq.find (fun action -> action.DisplayText = scope)

[<Fact>]
let ``Cold menu and cached availability respect span and category`` () =
    let code = "module M\nlet a = \"\"\nlet b = \"error\"\nlet c = \"without\""

    check code [| analyzer emptyString.Value |] unchanged (fun editor ->
        let verify mark category count =
            let categories = editor.Categories.CreateSuggestedActionCategorySet [| category |]
            let span = editor.At mark
            let item = Assert.Single(editor.Actions(span, categories))
            Assert.Equal(category, item.CategoryName)
            Assert.Equal(count, Seq.length item.Actions)

            let available =
                (editor.Source :?> ISuggestedActionsSource2).GetSuggestedActionCategoriesAsync(categories, span, CancellationToken.None)
                |> GetTaskResult

            Assert.True(available.Contains category)

        verify "\"\"" PredefinedSuggestedActionCategoryNames.CodeFix 2
        verify "\"error\"" PredefinedSuggestedActionCategoryNames.ErrorFix 1

        for mark in [ "\"without\""; "module" ] do
            let span = editor.At mark
            Assert.Empty(editor.Actions(span, editor.Categories.Any))

            Assert.False(
                editor.Source.HasSuggestedActionsAsync(editor.Categories.Any, span, CancellationToken.None)
                |> GetTaskResult
            )

        let errors =
            editor.Categories.CreateSuggestedActionCategorySet [| PredefinedSuggestedActionCategoryNames.ErrorFix |]

        Assert.Empty(editor.Actions(editor.At "\"\"", errors))

        use action = editor.Action("\"\"", "Use String.Empty")
        action.Invoke CancellationToken.None
        Assert.Equal(code.Replace("a = \"\"", "a = System.String.Empty"), editor.Text(editor.Document)))

[<Fact>]
let ``Caret availability allocates no managed memory`` () =
    check both [| analyzer emptyString.Value |] unchanged (fun editor ->
        let hit, miss = editor.At "\"\"", editor.At "module"
        let categories = editor.Categories.Any

        let probe range =
            editor.Source.HasSuggestedActionsAsync(categories, range, CancellationToken.None)
            |> GetTaskResult

        let allocated =
            Delegate.CreateDelegate(typeof<Func<int64>>, typeof<GC>.GetMethod("GetAllocatedBytesForCurrentThread")) :?> Func<int64>

        Assert.True(probe hit)
        Assert.False(probe miss)

        let before = allocated.Invoke()
        let mutable hits = 0

        for _ in 1..10000 do
            if probe hit then
                hits <- hits + 1

            if probe miss then
                hits <- hits + 1

        Assert.Equal(0L, allocated.Invoke() - before)
        Assert.Equal(10000, hits))

[<Fact>]
let ``Unrelated workspace changes do not raise a light bulb refresh`` () =
    let other = ProjectId.CreateNewId()
    let otherDocument = DocumentId.CreateNewId other

    let configure _ (solution: Solution) =
        solution
            .AddProject(other, "Other", "Other", LanguageNames.FSharp)
            .AddDocument(otherDocument, "Other.fs", SourceText.From "module Other", filePath = "C:\\Other.fs")

    check both [| analyzer emptyString.Value |] configure (fun editor ->
        use raised = new ManualResetEventSlim()
        use seen = new ManualResetEventSlim()
        editor.Source.SuggestedActionsChanged.Add(fun _ -> raised.Set())
        use _ = editor.Workspace.RegisterWorkspaceChangedHandler(fun _ -> seen.Set())

        let updated =
            editor.Workspace.CurrentSolution.WithDocumentText(otherDocument, SourceText.From "module Changed")

        Assert.True(editor.Workspace.TryApplyChanges updated)
        Assert.True(seen.Wait(TimeSpan.FromSeconds 10.0))
        // The broker re-queries every source on this event, so it must not fire while the fixes stay the same.
        Assert.False(raised.Wait(TimeSpan.FromSeconds 2.0))

        Assert.True(
            editor.Source.HasSuggestedActionsAsync(editor.Categories.Any, editor.At "\"\"", CancellationToken.None)
            |> GetTaskResult
        ))

[<Theory>]
[<InlineData(true)>]
[<InlineData(false)>]
let ``Text and project changes invalidate both the probe and a previously offered action`` changeText =
    let mutable sibling = null

    let configure (id: DocumentId) (solution: Solution) =
        sibling <- DocumentId.CreateNewId(id.ProjectId)
        solution.AddDocument(sibling, "Sibling.fs", SourceText.From "module Sibling", filePath = "C:\\Sibling.fs")

    check both [| analyzer emptyString.Value |] configure (fun editor ->
        use action = editor.Action("\"\"", "Use String.Empty")

        let expected =
            if changeText then
                editor.Buffer.Replace(Span(both.IndexOf("\"\"", StringComparison.Ordinal), 2), "\"changed\"")
                |> ignore

                "module M\nlet a = \"changed\"\nlet b = \"\""
            else
                let updated =
                    editor.Workspace.CurrentSolution.WithDocumentText(sibling, SourceText.From "module Changed")

                Assert.True(editor.Workspace.TryApplyChanges updated)
                both

        let span = editor.At "\"\""
        Assert.Empty(editor.Actions(span, editor.Categories.Any))
        action.Invoke CancellationToken.None
        Assert.Equal(expected, editor.Text(editor.Document)))

[<Theory>]
[<InlineData("Document", false, false)>]
[<InlineData("Project", true, false)>]
[<InlineData("Solution", true, true)>]
let ``Fix All matches the variant and includes closed documents in scope`` scope sameProject otherProject =
    let other = ProjectId.CreateNewId()
    let otherDocument = DocumentId.CreateNewId other
    let mutable sibling = null
    let analyzerOption = analyzer emptyString.Value

    let configure (id: DocumentId) (solution: Solution) =
        let projectId = id.ProjectId
        sibling <- DocumentId.CreateNewId projectId
        let siblingPath = "C:\\Sibling.fs"
        let otherPath = "C:\\Other.fs"

        let solution =
            solution
                .AddDocument(sibling, "Sibling.fs", SourceText.From "module Sibling\nlet x = \"\"", filePath = siblingPath)
                .AddProject(other, "Other", "Other", LanguageNames.FSharp)
                .WithProjectFilePath(other, "C:\\Other.fsproj")
                .AddDocument(otherDocument, "Other.fs", SourceText.From "module Other\nlet y = \"\"", filePath = otherPath)

        for project, files in [ projectId, [| "C:\\test.fs"; siblingPath |]; other, [| otherPath |] ] do
            RoslynTestHelpers.SetProjectOptions
                project
                solution
                { RoslynTestHelpers.DefaultProjectOptions with
                    SourceFiles = files
                    OtherOptions = [| analyzerOption |]
                }

        solution

    check both [| analyzerOption |] configure (fun editor ->
        use action = editor.Action("\"\"", "Use String.Empty")
        use batch = fixAll action scope
        batch.Invoke CancellationToken.None
        Assert.Equal(both.Replace("\"\"", "System.String.Empty"), editor.Text editor.Document)

        let expected fix =
            if fix then "System.String.Empty" else "\"\""

        Assert.Equal($"module Sibling\nlet x = {expected sameProject}", editor.Text sibling)
        Assert.Equal($"module Other\nlet y = {expected otherProject}", editor.Text otherDocument))

[<Theory>]
[<InlineData("System.String.Empty", true)>]
[<InlineData("\"other\"", false)>]
let ``Linked targets coalesce identical edits and reject incompatible edits`` otherText compatible =
    let other = ProjectId.CreateNewId()
    let linked = DocumentId.CreateNewId(other)

    let configure _ (solution: Solution) =
        solution
            .AddProject(other, "Linked", "Linked", LanguageNames.FSharp)
            .AddDocument(linked, "test.fs", SourceText.From both, filePath = "C:\\TEST.fs")

    check both [| analyzer emptyString.Value |] configure (fun editor ->
        let solution = editor.Workspace.CurrentSolution
        let document = solution.GetDocument editor.Document

        let index =
            FSharpDocumentDiagnosticAnalyzer.GetAnalyzerFixes document
            |> CancellableTask.startWithoutCancellation
            |> GetTaskResult

        let edits =
            index.Findings[0].Fixes |> List.find (fst >> (=) "Use String.Empty") |> snd

        let otherEdits = edits |> List.map (fun edit -> { edit with NewText = otherText })

        let plan =
            AnalyzerFixPlan.prepare solution [ document.Project.Id, edits; other, otherEdits ] CancellationToken.None
            |> GetTaskResult

        match plan with
        | Some plan when compatible ->
            Assert.Single(plan.Preview) |> ignore
            Assert.True(AnalyzerFixPlan.commit null editor.Undo editor.Buffer "Fix" plan)
            let expected = "module M\nlet a = System.String.Empty\nlet b = \"\""
            Assert.Equal(expected, editor.Text editor.Document)
            Assert.Equal(expected, editor.Text linked)
        | None when not compatible -> ()
        | _ -> failwith "Incorrect plan for linked targets.")

[<Theory>]
[<InlineData(true, true)>]
[<InlineData(true, false)>]
[<InlineData(false, true)>]
[<InlineData(false, false)>]
let ``Fix All merges additional file edits and external changes can be undone and redone`` exists inWorkspace =
    let path =
        Path.Combine(TestFramework.createTemporaryDirectory().FullName, "PublicAPI.Unshipped.txt")

    let original = if exists then "existing\n" else ""
    let code = "module M\nlet a = \"Zulu\"\nlet b = \"alpha\"\nlet c = \"Zulu\""
    let mutable additional = null

    if exists then
        File.WriteAllText(path, original)

    let configure (id: DocumentId) (solution: Solution) =
        additional <- DocumentId.CreateNewId id.ProjectId

        if inWorkspace then
            solution.AddAdditionalDocument(additional, Path.GetFileName path, SourceText.From original, filePath = path)
        else
            solution

    check code [| analyzer additionalFix.Value; "--additionalfile:" + path |] configure (fun editor ->
        use action = editor.Action("\"Zulu\"", "Track API")
        use batch = fixAll action "Document"
        batch.Invoke CancellationToken.None
        Assert.Equal(code, editor.Text editor.Document)
        let expected = "alpha\nZulu\n" + original

        if inWorkspace then
            let text =
                editor.Workspace.CurrentSolution.GetAdditionalDocument(additional).GetTextAsync()
                |> GetTaskResult

            Assert.Equal(expected, text.ToString())

        if not (exists && inWorkspace) then
            let history = editor.Undo.GetHistory editor.Buffer
            Assert.Equal(expected, File.ReadAllText path)
            history.Undo 1

            if exists then
                Assert.Equal(original, File.ReadAllText path)
            else
                Assert.False(File.Exists path)

            history.Redo 1
            Assert.Equal(expected, File.ReadAllText path)

            File.WriteAllText(path, "changed")
            batch.Invoke CancellationToken.None
            Assert.Equal("changed", File.ReadAllText path))

[<Fact>]
let ``The shipped PublicApi analyzer bootstraps both API files with the same Fix All`` () =
    let directory = TestFramework.createTemporaryDirectory().FullName
    let shipped = Path.Combine(directory, "PublicAPI.Shipped.txt")
    let unshipped = Path.Combine(directory, "PublicAPI.Unshipped.txt")
    let path = Path.Combine(AppContext.BaseDirectory, "FSharp.Analyzers.PublicApi.dll")
    let code = "module M\nlet z = 1\nlet a = \"a\"\n"

    check
        code
        [|
            analyzer path
            "--additionalfile:" + shipped
            "--additionalfile:" + unshipped
        |]
        unchanged
        (fun editor ->
            let sets = editor.Actions(editor.At "z =", editor.Categories.Any)
            use action = sets |> Seq.collect _.Actions |> Assert.Single
            use batch = fixAll action "Document"
            batch.Invoke CancellationToken.None
            Assert.Equal(code, editor.Text editor.Document)
            Assert.Equal("", File.ReadAllText shipped)
            Assert.Equal("#nullable enable\nmodule M\nval M.a : string\nval M.z : int\n", File.ReadAllText unshipped)
            editor.Undo.GetHistory(editor.Buffer).Undo 1
            Assert.False(File.Exists shipped)
            Assert.False(File.Exists unshipped))
