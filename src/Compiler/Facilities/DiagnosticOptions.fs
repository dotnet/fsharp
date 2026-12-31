// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

// This file contains simple types related to diagnostics that are made public in the
// FSharp.Compiler.Service API but which are also used throughout the
// F# compiler.
namespace FSharp.Compiler.Diagnostics

open System
open System.Globalization
open System.Text.RegularExpressions

module internal DiagnosticId =
    let format prefix number =
        if number < 0 then prefix else $"{prefix}%04d{number}"

    let parts (id: string) =
        if Regex.IsMatch(id, @"\A[A-Z]+[0-9]{4}\z") then
            struct (id.Substring(0, id.Length - 4), Int32.Parse(id.Substring(id.Length - 4), CultureInfo.InvariantCulture))
        else
            struct (id, -1)

    let isCustom (id: string) =
        Regex.IsMatch(id, @"\A[A-Za-z][A-Za-z0-9_. -]*(?<! )\z")
        && not (Regex.IsMatch(id, @"\AFS([^A-Za-z]|\z)", RegexOptions.IgnoreCase))

    let tryParseWarningNumber stripPrefix (text: string) =
        let text =
            if stripPrefix && text.StartsWith("FS", StringComparison.Ordinal) then
                text.Substring 2
            else
                text

        match Int32.TryParse text with
        | true, number -> Some number
        | false, _ -> None

/// Stored in WarnScopeData so that the public record shape is unchanged.
type private DiagnosticOptionData =
    {
        Custom: Map<string, bool option * bool option>
        Scopes: obj option ref
        AnalyzerConfig: FSharp.Compiler.AnalyzerConfig.Configuration voption
    }

[<RequireQualifiedAccess>]
type FSharpDiagnosticSeverity =
    | Hidden
    | Info
    | Warning
    | Error

type FSharpDiagnosticOptions =
    {
        WarnLevel: int
        GlobalWarnAsError: bool
        WarnOff: int list
        WarnOn: int list
        WarnAsError: int list
        WarnAsWarn: int list
        mutable WarnScopeData: obj option
    }

    static member Default =
        {
            WarnLevel = 3
            GlobalWarnAsError = false
            WarnOff = []
            WarnOn = []
            WarnAsError = []
            WarnAsWarn = []
            WarnScopeData = None
        }

    member private x.Data =
        match x.WarnScopeData with
        | Some(:? DiagnosticOptionData as data) -> data
        | _ ->
            lock x (fun () ->
                match x.WarnScopeData with
                | Some(:? DiagnosticOptionData as data) -> data
                | scopes ->
                    let data =
                        {
                            Custom = Map.empty
                            Scopes = ref scopes
                            AnalyzerConfig = ValueNone
                        }

                    x.WarnScopeData <- Some data
                    data)

    member internal x.ScopeData
        with get () = x.Data.Scopes.Value
        and set value = x.Data.Scopes.Value <- value

    /// The same options with warn scopes of their own, empty.
    member internal x.WithoutScopes() =
        { x with
            WarnScopeData = Some { x.Data with Scopes = ref None }
        }

    member internal x.CustomWarning id =
        x.Data.Custom.TryFind id |> Option.defaultValue (None, None)

    member internal x.AnalyzerConfig = x.Data.AnalyzerConfig

    member x.CheckXmlDocs =
        not (List.contains 3390 x.WarnOff)
        && (List.contains 3390 x.WarnOn
            || (match x.AnalyzerConfig with
                | ValueSome config -> config.MayConfigureDiagnostic "FS3390"
                | ValueNone -> false))

    member internal x.WithAnalyzerConfig config =
        { x with
            WarnScopeData =
                Some
                    { x.Data with
                        AnalyzerConfig = ValueSome config
                    }
        }

    member internal x.WithCustomWarning(id, enabled, asError) =
        if not (DiagnosticId.isCustom id) then
            x
        else
            let currentEnabled, currentAsError = x.CustomWarning id

            let custom =
                x.Data.Custom.Add(id, (Option.orElse currentEnabled enabled, Option.orElse currentAsError asError))

            { x with
                WarnScopeData = Some { x.Data with Custom = custom }
            }
