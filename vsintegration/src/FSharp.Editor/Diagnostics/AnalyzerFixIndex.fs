// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text

open FSharp.Compiler.Diagnostics.ExtendedData

[<Struct; NoEquality; NoComparison>]
type internal AnalyzerFixFinding =
    {
        Diagnostic: Diagnostic
        Fixes: (string * AnalyzerTextEdit list) list
    }

[<Sealed>]
type internal AnalyzerFixIndex(findings: AnalyzerFixFinding array) =
    static let empty = AnalyzerFixIndex [||]

    let ends =
        let mutable lastEnd = 0

        Array.sortInPlaceBy (fun finding -> finding.Diagnostic.Location.SourceSpan.Start) findings

        findings
        |> Array.map (fun finding ->
            lastEnd <- max lastEnd finding.Diagnostic.Location.SourceSpan.End
            lastEnd)

    static member Empty = empty
    member _.Findings = findings
    member _.IsEmpty = findings.Length = 0

    member _.FirstCandidate(position: int) =
        let mutable low = 0
        let mutable high = ends.Length

        while low < high do
            let mid = low + (high - low) / 2

            if ends[mid] < position then low <- mid + 1 else high <- mid

        low

    member _.TryNextOverlap(span: TextSpan, index: byref<int>) =
        while index < findings.Length
              && findings[index].Diagnostic.Location.SourceSpan.End < span.Start do
            index <- index + 1

        index < findings.Length
        && findings[index].Diagnostic.Location.SourceSpan.Start <= span.End

    member this.Categories(span: TextSpan, requested: int) =
        let mutable i = this.FirstCandidate span.Start
        let mutable found = 0

        while found <> requested && this.TryNextOverlap(span, &i) do
            let bit =
                if findings[i].Diagnostic.Severity = DiagnosticSeverity.Error then
                    1
                else
                    2

            found <- found ||| (bit &&& requested)
            i <- i + 1

        found
