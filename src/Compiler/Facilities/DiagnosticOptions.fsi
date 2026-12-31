// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

// This file contains simple types related to diagnostics that are made public in the
// FSharp.Compiler.Service API but which are also used throughout the
// F# compiler.

namespace FSharp.Compiler.Diagnostics

/// Diagnostic identities such as FS0001, APP0001 or "TON 618".
module internal DiagnosticId =
    /// The identity text; a negative number means the prefix is the whole identity.
    val format: prefix: string -> number: int -> string

    /// Splits PREFIX0000 identities into prefix and number; others into (id, -1).
    val parts: id: string -> struct (string * int)

    /// True for a valid identity that is not an FS compiler diagnostic. FS followed by a non-letter is reserved for the compiler.
    val isCustom: id: string -> bool

    val tryParseWarningNumber: stripPrefix: bool -> text: string -> int option

[<RequireQualifiedAccess>]
type FSharpDiagnosticSeverity =
    | Hidden
    | Info
    | Warning
    | Error

type FSharpDiagnosticOptions =
    { WarnLevel: int
      GlobalWarnAsError: bool
      WarnOff: int list
      WarnOn: int list
      WarnAsError: int list
      WarnAsWarn: int list
      mutable WarnScopeData: obj option }

    static member Default: FSharpDiagnosticOptions

    member CheckXmlDocs: bool

    /// The data owned by WarnScopes.
    member internal ScopeData: obj option with get, set

    member internal WithoutScopes: unit -> FSharpDiagnosticOptions

    /// Explicit --warnon/--nowarn (Some true/Some false) and warn-as-error settings of a custom identity.
    member internal CustomWarning: id: string -> bool option * bool option

    member internal AnalyzerConfig: FSharp.Compiler.AnalyzerConfig.Configuration voption

    member internal WithAnalyzerConfig: config: FSharp.Compiler.AnalyzerConfig.Configuration -> FSharpDiagnosticOptions

    member internal WithCustomWarning:
        id: string * enabled: bool option * asError: bool option -> FSharpDiagnosticOptions
