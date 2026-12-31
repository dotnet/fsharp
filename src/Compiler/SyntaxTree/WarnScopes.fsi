// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Compiler

open FSharp.Compiler.Diagnostics
open FSharp.Compiler.SyntaxTrivia
open FSharp.Compiler.Text
open FSharp.Compiler.UnicodeLexing

[<RequireQualifiedAccess>]
module internal WarnScopes =

    /// To be called during lexing to save #nowarn / #warnon directives.
    val ParseAndRegisterWarnDirective: lexbuf: Lexbuf -> unit

    /// To be called after lexing a file to create warn scopes from the stored line and
    /// warn directives and to add them to the warn scopes from other files in the diagnostics options.
    /// Note that isScript and subModuleRanges are needed only to avoid breaking changes for previous language versions.
    val MergeInto: FSharpDiagnosticOptions -> isScript: bool -> subModuleRanges: range list -> Lexbuf -> unit

    /// The warn scopes of one file, as MergeInto stored them after the file was parsed.
    type FileWarnScopes

    /// Get the warn scopes that MergeInto stored for a file, or None if it stored none.
    val TryGetFileWarnScopes: FSharpDiagnosticOptions -> fileName: string -> FileWarnScopes option

    /// Add the warn scopes of one file to the diagnostics options, replacing earlier warn scopes of the same file.
    /// This lets a file parsed once be type checked with the diagnostics options of another TcConfig.
    val MergeFileWarnScopes: FSharpDiagnosticOptions -> FileWarnScopes -> unit

    /// Get the collected ranges of the warn directives
    val getDirectiveTrivia: Lexbuf -> WarnDirectiveTrivia list

    /// Check if the range is inside a "warnon" scope for the given diagnostic ID, like FS0040 or APP0001.
    val IsWarnon: FSharpDiagnosticOptions -> warningId: string -> mo: range option -> bool

    /// IDs with an enabling scope anywhere in this file, irrespective of individual diagnostic locations.
    val WarnonIdsForFile: FSharpDiagnosticOptions -> fileName: string -> Set<string>

    /// Check if the range is inside a "nowarn" scope for the given diagnostic ID, like FS0040 or APP0001.
    val IsNowarn: FSharpDiagnosticOptions -> warningId: string -> mo: range option -> bool
