// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal Microsoft.VisualStudio.FSharp.Editor.AnalyzerFixPlan

open System
open System.IO
open System.Text
open System.Threading
open System.Threading.Tasks

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio
open Microsoft.VisualStudio.Shell.Interop
open Microsoft.VisualStudio.Text
open Microsoft.VisualStudio.Text.Operations
open Microsoft.VisualStudio.TextManager.Interop

open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Diagnostics.ExtendedData

type private DiskEdit =
    {
        Path: string
        Documents: DocumentId array
        Before: byte[] option
        After: byte[] option
    }

type private Target =
    {
        Path: string
        Documents: TextDocument array
        Text: SourceText
        Disk: byte[] option option
    }

    member this.IsNew =
        match this.Disk with
        | Some None -> true
        | _ -> false

type Plan =
    private
        {
            Before: Solution
            After: Solution
            Diffs: (string * SourceText * SourceText) array
            DiskEdits: DiskEdit array
        }

    member this.Preview = this.Diffs

let private pathKey (path: string) =
    Path.GetFullPath(path).ToUpperInvariant()

let private utf8 = UTF8Encoding(false)

let private resolve (solution: Solution) path createsFile (ct: CancellationToken) =
    task {
        let ids = solution.GetDocumentIdsWithFilePath path

        let documents =
            ids
            |> Seq.choose (fun id ->
                match solution.GetDocument id with
                | null -> Option.ofObj (solution.GetAdditionalDocument id)
                | document -> Some(document :> TextDocument))
            |> Seq.toArray

        if documents.Length <> ids.Length then
            return None
        else
            let! texts =
                documents
                |> Array.map (fun document -> document.GetTextAsync ct)
                |> Task.WhenAll

            let disk =
                if ids.IsEmpty then
                    Some(AnalyzerFixPlanner.tryReadBytes path)
                elif createsFile && not (File.Exists path) then
                    Some None
                else
                    None

            let text =
                match disk with
                | Some(Some bytes) ->
                    let text, encoding = AnalyzerFixPlanner.decode bytes
                    SourceText.From(text, encoding)
                | Some None -> SourceText.From("", utf8)
                | None -> texts[0]

            return
                if Array.exists (fun other -> not (text.ContentEquals other)) texts then
                    None
                else
                    Some
                        {
                            Path = path
                            Documents = documents
                            Text = text
                            Disk = disk
                        }
    }

let prepare (solution: Solution) (fixes: (ProjectId * AnalyzerTextEdit list) list) ct =
    backgroundTask {
        let! targets =
            fixes
            |> Seq.collect snd
            |> Seq.distinctBy (fun edit -> pathKey edit.Range.FileName)
            |> Seq.map (fun edit ->
                task {
                    let path = Path.GetFullPath edit.Range.FileName
                    let! target = resolve solution path edit.IsNewFile ct
                    return target |> Option.map (fun target -> pathKey path, target)
                })
            |> Task.WhenAll

        let targets = targets |> Seq.choose id |> Map.ofSeq

        let inputs =
            targets
            |> Map.map (fun _ target -> if target.IsNew then None else Some(target.Text.ToString()))

        let accepted, refused =
            AnalyzerFixPlanner.planFiles pathKey true inputs snd fixes ct

        let conflicts ((project, edits), reason) =
            reason = AnalyzerFixPlanner.Overlap
            && (let paths = edits |> List.map (fun edit -> pathKey edit.Range.FileName)

                accepted
                |> List.exists (fun ((other, _), targets) -> project <> other && List.exists targets.ContainsKey paths))

        if List.exists conflicts refused then
            return None
        else
            let mutable after = solution
            let diffs = ResizeArray<_>()
            let diskEdits = ResizeArray<_>()

            for KeyValue(path, edits) in AnalyzerFixPlanner.changes accepted do
                ct.ThrowIfCancellationRequested()
                let target = targets[path]

                let text =
                    target.Text.WithChanges(
                        edits
                        |> Seq.map (fun edit -> TextChange(TextSpan.FromBounds(edit.Start, edit.Finish), edit.NewText))
                    )

                if target.IsNew || not (text.ContentEquals target.Text) then
                    diffs.Add(target.Path, target.Text, text)

                    match target.Disk with
                    | Some before ->
                        let encoding =
                            if isNull text.Encoding then
                                utf8 :> Encoding
                            else
                                text.Encoding

                        diskEdits.Add
                            {
                                Path = target.Path
                                Documents = target.Documents |> Array.map _.Id
                                Before = before
                                After = Some(AnalyzerFixPlanner.encode encoding (text.ToString()))
                            }
                    | None -> ()

                    for document in target.Documents do
                        after <-
                            match document with
                            | :? Document -> after.WithDocumentText(document.Id, text)
                            | _ -> after.WithAdditionalDocumentText(document.Id, text)

            return
                if diffs.Count = 0 then
                    None
                else
                    Some
                        {
                            Before = solution
                            After = after
                            Diffs = diffs.ToArray()
                            DiskEdits = diskEdits.ToArray()
                        }
    }

let private replace path expected replacement =
    if not (AnalyzerFixPlanner.tryExchange path expected replacement ignore) then
        raise (IOException $"The fix target changed: {path}")

// Put disk writes in the invoking buffer's history so they undo with the Solution changes.
type private DiskUndo(edits: DiskEdit array, isBlocked: DiskEdit -> bool) =
    let mutable parent = null

    let apply forward =
        for edit in edits do
            if isBlocked edit then
                raise (IOException $"The fix target is open: {edit.Path}")

        let update (edit: DiskEdit) forward =
            if forward then
                replace edit.Path edit.Before edit.After
            else
                replace edit.Path edit.After edit.Before

        let mutable i = 0

        try
            for edit in edits do
                update edit forward
                i <- i + 1
        with _ ->
            while i > 0 do
                i <- i - 1
                update edits[i] (not forward)

            reraise ()

    interface ITextUndoPrimitive with
        member _.Parent
            with get () = parent
            and set value = parent <- value

        member _.CanRedo = true
        member _.CanUndo = true
        member _.Do() = apply true
        member _.Undo() = apply false
        member _.CanMerge _ = false

        member _.Merge _ =
            invalidOp "File edits cannot be merged."

let commit (services: IServiceProvider) (undoHistory: ITextUndoHistoryRegistry) (buffer: ITextBuffer) title plan =
    let workspace = plan.Before.Workspace

    let apply () =
        Object.ReferenceEquals(plan.Before, plan.After)
        || workspace.TryApplyChanges plan.After

    if not (Object.ReferenceEquals(workspace.CurrentSolution, plan.Before)) then
        false
    elif plan.DiskEdits.Length = 0 && plan.Diffs.Length = 1 then
        apply ()
    else
        let runningDocuments =
            if isNull services || plan.DiskEdits.Length = 0 then
                null
            else
                services.GetService(typeof<SVsRunningDocumentTable>) :?> IVsRunningDocumentTable4

        let isBlocked (edit: DiskEdit) =
            not (isNull runningDocuments)
            && runningDocuments.IsMonikerValid edit.Path
            && not (Array.exists workspace.IsDocumentOpen edit.Documents)

        if
            plan.DiskEdits
            |> Array.exists (fun edit -> isBlocked edit || AnalyzerFixPlanner.tryReadBytes edit.Path <> edit.Before)
        then
            false
        else
            let linked =
                if isNull services then
                    null
                else
                    services.GetService(typeof<SVsLinkedUndoTransactionManager>) :?> IVsLinkedUndoTransactionManager

            if not (isNull linked) then
                ErrorHandler.ThrowOnFailure(linked.OpenLinkedUndo(uint32 LinkedTransactionFlags2.mdtGlobal, title))
                |> ignore

            let mutable committed = false

            try
                let applied =
                    if plan.DiskEdits.Length = 0 then
                        apply ()
                    else
                        use undo = undoHistory.RegisterHistory(buffer).CreateTransaction title
                        let primitive = DiskUndo(plan.DiskEdits, isBlocked) :> ITextUndoPrimitive
                        primitive.Do()
                        undo.AddUndo primitive
                        let applied = apply ()

                        if applied then
                            undo.Complete()

                        applied

                if applied then
                    if not (isNull linked) then
                        ErrorHandler.ThrowOnFailure(linked.CloseLinkedUndo()) |> ignore

                    committed <- true
            finally
                if not (isNull linked) && not committed then
                    linked.AbortLinkedUndo() |> ignore

            committed
