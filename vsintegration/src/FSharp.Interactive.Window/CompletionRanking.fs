// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Interactive

open System
open System.Collections.Immutable
open System.Globalization
open System.Threading

open Microsoft.VisualStudio.Language.Intellisense.AsyncCompletion.Data
open Microsoft.VisualStudio.Text
open Microsoft.VisualStudio.Text.PatternMatching

/// A name of the list against the text that the user has typed.
[<Struct; NoComparison; NoEquality>]
type internal RankedName =
    {
        /// Where the server put the name.
        Index: int
        Name: string
        Pattern: PatternMatch voption
        IsMatch: bool
    }

[<Struct; NoComparison; NoEquality>]
type internal RankedList =
    {
        Names: RankedName[]
        Selected: int
        /// Enter and a commit character insert the selected name only then. Tab always does.
        IsHardSelection: bool
        /// The only match, which Ctrl+Space inserts at once.
        Unique: int voption
    }

/// What the list shows and selects while the user types: the rules of Roslyn, which the F# editor follows. Roslyn's own
/// implementation needs a Roslyn document. The default one of Visual Studio never moves the matches to the top.
module internal CompletionRanking =

    /// Three or more lower-case letters are also found in the middle of a word, after all other matches.
    let private tryMatchInside (typed: string) (name: string) =
        if typed.Length >= 3 && Seq.forall Char.IsLower typed then
            match name.IndexOf(typed, StringComparison.Ordinal) with
            | -1 -> ValueNone
            | start -> ValueSome(PatternMatch(PatternMatchKind.Fuzzy, false, true, ImmutableArray.Create(Span(start, typed.Length))))
        else
            ValueNone

    let private matcherOf (matchers: IPatternMatcherFactory) typed =
        let matcher =
            matchers.CreatePatternMatcher(
                typed,
                PatternMatcherCreationOptions(CultureInfo.CurrentCulture, PatternMatcherCreationFlags.IncludeMatchedSpans)
            )

        fun name ->
            matcher.TryMatch name
            |> ValueOption.ofNullable
            |> ValueOption.orElseWith (fun () -> tryMatchInside typed name)

    let private isDeletion reason =
        reason = CompletionTriggerReason.Deletion
        || reason = CompletionTriggerReason.Backspace

    let private commonPrefixLength ignoreCase (x: string) (y: string) =
        let fold (c: char) =
            if ignoreCase then Char.ToLowerInvariant c else c

        let mutable length = 0

        while length < min x.Length y.Length && fold x[length] = fold y[length] do
            length <- length + 1

        length

    let private compareInList (x: RankedName) (y: RankedName) =
        let byPattern =
            match x.Pattern, y.Pattern with
            | ValueSome patternX, ValueSome patternY -> patternX.CompareTo patternY
            | ValueSome _, ValueNone -> -1
            | ValueNone, ValueSome _ -> 1
            | _ -> 0

        if byPattern <> 0 then
            byPattern
        else
            x.Index.CompareTo y.Index

    let private compareForSelection (x: RankedName) (y: RankedName) =
        let isStartOf (longer: string) (name: string) =
            name.Length < longer.Length && longer.StartsWith(name, StringComparison.Ordinal)

        match x.Pattern, y.Pattern with
        | ValueSome patternX, ValueSome patternY ->
            match patternX.CompareTo(patternY, ignoreCase = true) with
            | 0 when x.Name |> isStartOf y.Name -> -1
            | 0 when y.Name |> isStartOf x.Name -> 1
            | 0 -> patternX.CompareTo(patternY, ignoreCase = false)
            | order -> order
        | ValueSome _, ValueNone -> -1
        | ValueNone, ValueSome _ -> 1
        | _ -> 0

    let private compareByPrefix ignoreCase typed (x: RankedName) (y: RankedName) =
        (commonPrefixLength ignoreCase y.Name typed).CompareTo(commonPrefixLength ignoreCase x.Name typed)

    let private compareAfterDeletion typed x y =
        match compareByPrefix true typed x y with
        | 0 -> compareByPrefix false typed x y
        | order -> order

    /// The first of the best names, -1 if there is none.
    let private indexOfBest compare isCandidate (names: RankedName[]) =
        let mutable best = -1

        for index in 0 .. names.Length - 1 do
            if isCandidate names[index] && (best < 0 || compare names[index] names[best] < 0) then
                best <- index

        best

    /// The names to show for the typed text and the one to select. None closes the list.
    let tryRank
        matchers
        (typed: string)
        isAfterDot
        (opened: CompletionTriggerReason)
        (updated: CompletionTriggerReason)
        (character: char)
        (names: string seq)
        (cancellationToken: CancellationToken)
        =
        let isTyped = updated = CompletionTriggerReason.Insertion

        let isNumber = typed.Length > 0 && Char.IsNumber typed[0] && not isAfterDot

        let isErased =
            typed.Length = 0
            && opened = CompletionTriggerReason.Insertion
            && updated = CompletionTriggerReason.Backspace

        if isNumber || isErased then
            ValueNone
        else
            let keepsAll =
                typed.Length <= 1
                || isDeletion opened
                || (opened <> CompletionTriggerReason.Insertion
                    && opened <> CompletionTriggerReason.InvokeAndCommitIfUnique)

            let tryMatch =
                if typed.Length = 0 then
                    fun _ -> ValueNone
                else
                    matcherOf matchers typed

            let ranked =
                [|
                    for index, name in Seq.indexed names do
                        cancellationToken.ThrowIfCancellationRequested()
                        let pattern = tryMatch name

                        let isMatch =
                            if isDeletion opened && isDeletion updated then
                                commonPrefixLength true name typed > 0
                            else
                                pattern.IsSome

                        if isMatch || keepsAll then
                            {
                                Index = index
                                Name = name
                                Pattern = pattern
                                IsMatch = isMatch
                            }
                |]

            Array.sortInPlaceWith compareInList ranked

            let matching compare = indexOfBest compare _.IsMatch ranked

            let list selected isHardSelection unique =
                ValueSome
                    {
                        Names = ranked
                        Selected = max selected 0
                        IsHardSelection = isHardSelection
                        Unique = unique
                    }

            if ranked.Length = 0 then
                if isTyped then ValueNone else list 0 false ValueNone
            elif isDeletion opened then
                match matching (compareAfterDeletion typed) with
                | -1 when isTyped -> ValueNone
                | -1 -> list 0 false ValueNone
                | best -> list best (ranked[best].Name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase)) ValueNone
            else
                let best = matching compareForSelection

                // Without a match, the nearest name is a hint.
                let selected =
                    if best >= 0 then
                        best
                    else
                        indexOfBest (compareByPrefix true typed) (fun _ -> true) ranked

                let name = ranked[selected].Name

                let endsName =
                    typed.Length > 1
                    && not (Char.IsLetterOrDigit character || character = '_')
                    && not (name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase))

                if isTyped && endsName then
                    ValueNone
                elif best < 0 then
                    list selected false ValueNone
                else
                    let isHardSelection = typed = name || not (Seq.forall Char.IsPunctuation typed)

                    let isUnique = ranked |> Seq.filter _.IsMatch |> Seq.truncate 2 |> Seq.length = 1

                    list best isHardSelection (if isUnique then ValueSome best else ValueNone)
