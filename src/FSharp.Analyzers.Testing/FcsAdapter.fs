// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal FSharp.Analyzers.Testing.FcsAdapter

open System.Threading

open FSharp.Compiler
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Diagnostics.ExtendedData

let private loadInPlace = lazy AnalyzerLoader.loadInPlace ()

let declaredIds path =
    loadInPlace.Force()
    AnalyzerHost.declaredIds path

#nowarn "57"

let fixes (diagnostic: FSharpDiagnostic) =
    match diagnostic.ExtendedData with
    | Some(:? AnalyzerFixesExtendedData as data) -> data.Fixes
    | _ -> []

#warnon "57"

let applyFixes (files: Map<string, string>) diagnosticId fixes =
    let originals = files |> Map.map (fun _ -> Some)

    let accepted, refused =
        AnalyzerFixPlanner.planFiles id false originals snd fixes CancellationToken.None

    if not refused.IsEmpty then
        let reasons =
            [ for (title, _), reason in refused -> $"'{title}': {reason}" ]
            |> String.concat "\n"

        invalidOp $"Refused fixes for {diagnosticId}:\n{reasons}"

    AnalyzerFixPlanner.apply originals accepted
