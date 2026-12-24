// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System.Composition
open System.Threading.Tasks
open System.Collections.Immutable

open Microsoft.CodeAnalysis.Text
open Microsoft.CodeAnalysis.CodeFixes

open FSharp.Compiler.Syntax
open FSharp.Compiler.Text

open CancellableTasks

[<ExportCodeFixProvider(FSharpConstants.FSharpLanguageName, Name = CodeFix.RemoveSuperfluousCapture); Shared>]
type internal RemoveSuperfluousCaptureForUnionCaseWithNoDataCodeFixProvider [<ImportingConstructor>] () =
    inherit CodeFixProvider()

    static let title = SR.RemoveUnusedBinding()

    override _.FixableDiagnosticIds = ImmutableArray.Create("FS0725", "FS3191", "FS3548") // cannot happen at once

    override this.RegisterCodeFixesAsync ctx =
        if ctx.Document.Project.IsFSharpCodeFixesUnusedDeclarationsEnabled then
            ctx.RegisterFsharpFix this
        else
            Task.CompletedTask

    override this.GetFixAllProvider() =
        this.RegisterFsharpFixAll(fun diagnostics ->
            // Nested literal patterns (E.A (E.B x)) each get a diagnostic; fixing the outermost removes the inner ones.
            let spans = diagnostics |> Seq.map _.Location.SourceSpan |> Seq.toArray

            diagnostics
            |> Seq.filter (fun d ->
                let span = d.Location.SourceSpan
                spans |> Array.exists (fun outer -> outer <> span && outer.Contains span) |> not)
            |> Seq.toImmutableArray)

    interface IFSharpCodeFixProvider with
        member _.GetCodeFixIfAppliesAsync context =
            cancellableTask {
                let! sourceText = context.GetSourceTextAsync()
                let! parseResults = context.Document.GetFSharpParseResultsAsync CodeFix.RemoveSuperfluousCapture

                let m =
                    RoslynHelpers.TextSpanToFSharpRange(context.Document.FilePath, context.Span, sourceText)

                let patternHead _ node =
                    match node with
                    | SyntaxNode.SynPat(SynPat.LongIdent(
                        longDotId = lid; extraId = extraId; typarDecls = typarDecls; argPats = argPats; range = patRange)) when
                        Range.equals patRange m && not argPats.Patterns.IsEmpty
                        ->
                        [
                            lid.Range
                            (List.last lid.IdentsWithTrivia).Range
                            yield! extraId |> Option.map _.idRange |> Option.toList
                            match typarDecls with
                            | Some(SynValTyparDecls(Some decls, _)) -> decls.Range
                            | _ -> ()
                        ]
                        |> List.reduce Range.unionRanges
                        |> Some
                    | _ -> None

                return
                    (m.Start, parseResults.ParseTree)
                    ||> ParsedInput.tryPick patternHead
                    |> ValueOption.ofOption
                    |> ValueOption.bind (fun head ->
                        RoslynHelpers.TryFSharpRangeToTextSpan(sourceText, Range.mkRange m.FileName head.End m.End))
                    |> ValueOption.map (fun argsSpan ->
                        {
                            Name = CodeFix.RemoveSuperfluousCapture
                            Message = title
                            Changes = [ TextChange(argsSpan, "") ]
                        })
            }
