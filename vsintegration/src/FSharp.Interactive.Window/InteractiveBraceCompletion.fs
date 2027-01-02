// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Interactive

open System
open System.ComponentModel.Composition

open Microsoft.VisualStudio
open Microsoft.VisualStudio.Shell
open Microsoft.VisualStudio.Text
open Microsoft.VisualStudio.Text.BraceCompletion
open Microsoft.VisualStudio.TextManager.Interop
open Microsoft.VisualStudio.Utilities

module internal BraceCompletion =

    /// True if the bracket or quote typed at the position gets its closing one, as in the F# editor.
    let isWanted scanners (text: string) position opening =
        let follows before after =
            position > 0
            && position < text.Length
            && text[position - 1] = before
            && text[position] = after

        // These are the second characters of [| |], {| |}, [< >] and (* *). Alone they are operators.
        let isBracket =
            match opening with
            | '|' -> follows '[' ']' || follows '{' '}'
            | '<' -> follows '[' ']'
            | '*' -> follows '(' ')'
            | _ -> true

        isBracket
        && not (SubmissionAnalysis.endsInCommentOrString scanners (text.Substring(0, position)))

/// Visual Studio inserts, skips and deletes the closing character. The F# editor adds nothing to that.
[<Sealed>]
type internal InteractiveBraceCompletionContext() =

    interface IBraceCompletionContext with
        member _.Start _session = ()
        member _.Finish _session = ()
        member _.OnReturn _session = ()
        member _.AllowOverType _session = true

[<Export(typeof<IBraceCompletionContextProvider>)>]
[<ContentType(InteractiveInputContentType.Name)>]
[<BracePair('(', ')')>]
[<BracePair('[', ']')>]
[<BracePair('{', '}')>]
[<BracePair('"', '"')>]
[<BracePair('|', '|')>]
[<BracePair('<', '>')>]
[<BracePair('*', '*')>]
type internal InteractiveBraceCompletionProvider
    [<ImportingConstructor>]
    (scanners: ILexicalScannerFactory, [<Import(typeof<SVsServiceProvider>)>] services: IServiceProvider) =

    let textManager =
        lazy (services.GetService typeof<SVsTextManager> :?> IVsTextManager4)

    /// "Automatic brace completion" of F#. Visual Studio applies it to the editor, but not to this window.
    let isTurnedOn () =
        let preferences =
            [|
                LANGPREFERENCES3(guidLang = InteractiveWindowGuids.FSharpLanguageServiceId)
            |]

        textManager.Value.GetUserPreferences4(null, preferences, null)
        |> ErrorHandler.ThrowOnFailure
        |> ignore

        preferences[0].fBraceCompletion <> 0u

    interface IBraceCompletionContextProvider with
        member _.TryCreateContext(_view, openingPoint: SnapshotPoint, openingBrace, _closingBrace, context) =
            let isWanted =
                isTurnedOn ()
                && BraceCompletion.isWanted scanners (openingPoint.Snapshot.GetText()) openingPoint.Position openingBrace

            if isWanted then
                context <- InteractiveBraceCompletionContext()

            isWanted
