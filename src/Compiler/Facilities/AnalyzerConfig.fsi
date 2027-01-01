// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal FSharp.Compiler.AnalyzerConfig

open System.Collections.Generic

[<RequireQualifiedAccess>]
type Report =
    | Default
    | Error
    | Warning
    | Info
    | Hidden
    | Suppress

[<RequireQualifiedAccess>]
type Diagnostic =
    | InvalidSeverity of id: string * value: string * path: string
    | InvalidGlobalSection of name: string * path: string
    | MultipleGlobalKeys of key: string * section: string * paths: string list

[<Sealed>]
type Configuration =
    new: files: (string * string) list * report: (Diagnostic -> unit) -> Configuration
    member GlobalOptions: IReadOnlyDictionary<string, string>
    member OptionsForFile: path: string -> IReadOnlyDictionary<string, string>
    member Severity: path: string * id: string * allowBulkSeverity: bool * category: string -> Report voption
    member ExplicitlyEnabled: path: string * id: string -> bool
    member ReportDiagnostics: unit -> unit
    member MayConfigureDiagnostic: id: string -> bool
