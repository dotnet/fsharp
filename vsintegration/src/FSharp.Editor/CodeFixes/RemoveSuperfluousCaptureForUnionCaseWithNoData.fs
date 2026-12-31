// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System.Composition
open System.Threading.Tasks
open System.Collections.Immutable

open Microsoft.CodeAnalysis.Text
open Microsoft.CodeAnalysis.CodeFixes

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.EditorServices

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
        // Nested literal patterns ("E.A (E.B x)") each report FS3191; fixing the outermost removes the inner ones.
        this.RegisterFsharpFixAll(fun diagnostics ->
            diagnostics
            |> Seq.filter (fun d ->
                diagnostics
                |> Seq.exists (fun outer ->
                    outer.Location.SourceSpan <> d.Location.SourceSpan
                    && outer.Location.SourceSpan.Contains d.Location.SourceSpan)
                |> not)
            |> Seq.toImmutableArray)

    interface IFSharpCodeFixProvider with
        member _.GetCodeFixIfAppliesAsync context =
            cancellableTask {
                let! sourceText = context.GetSourceTextAsync()
                let! _, checkResults = context.Document.GetFSharpParseAndCheckResultsAsync CodeFix.RemoveSuperfluousCapture

                let m =
                    RoslynHelpers.TextSpanToFSharpRange(context.Document.FilePath, context.Span, sourceText)

                let classifications =
                    checkResults.GetSemanticClassification(Some m, RelatedSymbolUseKind.AllInCode)

                // The diagnostic covers the whole pattern, like "Ns.Type.Case binding": keep the head and remove the rest.
                // The head is the first case or literal not followed by '.' (an enum type classifies like its cases).
                let nextTokenIs ch start =
                    let mutable i = start

                    while i < context.Span.End && System.Char.IsWhiteSpace sourceText[i] do
                        i <- i + 1

                    if i < context.Span.End && sourceText[i] = ch then
                        ValueSome i
                    else
                        ValueNone

                let headEnd (c: SemanticClassificationItem) =
                    match c.Type with
                    | SemanticClassificationType.UnionCase
                    | SemanticClassificationType.Enumeration
                    | SemanticClassificationType.Literal
                    | SemanticClassificationType.Field ->
                        RoslynHelpers.TryFSharpRangeToTextSpan(sourceText, c.Range)
                        |> ValueOption.map _.End
                        |> ValueOption.filter (fun e -> e < context.Span.End)
                        |> ValueOption.map (fun e -> nextTokenIs ')' e |> ValueOption.map ((+) 1) |> ValueOption.defaultValue e) // the operator in "M.( + ) x"
                        |> ValueOption.filter (fun e -> (nextTokenIs '.' e).IsNone)
                    | _ -> ValueNone

                return
                    classifications
                    |> Array.sortBy (fun c -> c.Range.StartLine, c.Range.StartColumn)
                    |> Array.tryPickV headEnd
                    |> ValueOption.map (fun headEnd ->
                        let reminderSpan = TextSpan.FromBounds(headEnd, context.Span.End)

                        {
                            Name = CodeFix.RemoveSuperfluousCapture
                            Message = title
                            Changes = [ TextChange(reminderSpan, "") ]
                        })
            }
