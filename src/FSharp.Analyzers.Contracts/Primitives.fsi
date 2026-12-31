// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
namespace FSharp.Analyzers

open System

/// An additional analyzer input. Missing inputs retain their path with empty Text and Exists=false,
/// so a fix may create a file that the project has explicitly declared.
type AdditionalText =
    { Path: string
      Text: string
      Exists: bool }

[<RequireQualifiedAccess>]
type OutputKind =
    | Unknown = -1
    | Exe = 0
    | Library = 1
    | WinExe = 2
    | Module = 3

/// Immutable project inputs shared by rules.
type ProjectContext =
    {
        Directory: string
        OutputFile: string option
        /// Compiler output kind, also available to configured registrations.
        OutputKind: OutputKind
        Defines: string list
        LanguageVersion: string
        AdditionalFiles: AdditionalText list
    }

/// Lines are one-based and columns are zero-based.
[<Struct>]
type SourceSpan =
    { FileName: string
      StartLine: int
      StartColumn: int
      EndLine: int
      EndColumn: int }

[<Struct>]
type SourcePosition = { Line: int; Column: int }

[<RequireQualifiedAccess>]
type Severity =
    /// A finding with no visible message by default. Unlike an opt-in rule, its callbacks still run.
    | Hidden = 0
    | Info = 1
    | Warning = 2
    | Error = 3

[<RequireQualifiedAccess>]
type AnalysisView =
    | Syntax = 0
    | Typed = 1
    | Project = 2
    /// Once per project check, or on the partial signature of the file being checked.
    | Signature = 3
    /// File-local declarations with no checked-expression or symbol-use navigation.
    | Declarations = 4

/// Whether an argument was supplied or synthesized by checking the call.
[<RequireQualifiedAccess>]
type ArgumentKind =
    | Explicit = 0
    | DefaultValue = 1
    | ParamArray = 2

[<RequireQualifiedAccess>]
type SyntaxAccessKind =
    | Public = 0
    | Internal = 1
    | Private = 2

/// An access modifier and its source range.
[<Struct>]
type SyntaxAccess =
    { Kind: SyntaxAccessKind
      Span: SourceSpan }

/// The original notation and parentheses of an identifier.
[<Struct>]
type IdentifierTrivia =
    { OriginalNotation: string option
      LeftParen: SourceSpan option
      RightParen: SourceSpan option }

/// An identifier or token. Struct values are never boxed by node projection.
[<Struct>]
type SyntaxToken =
    { Text: string
      Span: SourceSpan
      Trivia: IdentifierTrivia option }

/// A long identifier, including dot ranges, per-identifier trivia and trailing-dot recovery.
[<Struct>]
type SyntaxLongIdentifier =
    { Text: string
      Identifiers: SyntaxToken list
      Dots: SourceSpan list
      Trivia: IdentifierTrivia option list
      Span: SourceSpan
      SpanWithoutTrailingDot: SourceSpan
      HasTrailingDot: bool }

/// XML documentation lines and their source range, or an external documentation reference.
[<Struct>]
type XmlDocumentation =
    { Lines: string list
      Span: SourceSpan
      ExternalFile: string option
      Signature: string option }

[<RequireQualifiedAccess>]
type SymbolUseKind =
    | Definition = 0
    | Pattern = 1
    | Type = 2
    | Attribute = 3
    | DispatchSlotImplementation = 4
    | OpenStatement = 5
    | Use = 6
    | Other = 7

[<RequireQualifiedAccess>]
type ConstantKind =
    | Null = 0
    | Unit = 1
    | Boolean = 2
    | Byte = 3
    | SByte = 4
    | Int16 = 5
    | UInt16 = 6
    | Int32 = 7
    | UInt32 = 8
    | Int64 = 9
    | UInt64 = 10
    | NativeInt = 11
    | UNativeInt = 12
    | Single = 13
    | Double = 14
    | Decimal = 15
    | Char = 16
    | String = 17
    | Array = 18
    | Type = 19

/// Common identity of host-implemented symbol, type and attribute views. Concrete interfaces expose typed properties.
[<Interface>]
type IAnalysisView = interface end

[<Interface>]
type ISymbolView =
    inherit IAnalysisView

/// Common source facts of host-created analysis nodes.
type IAnalysisNode =
    inherit IAnalysisView
    abstract Span: SourceSpan
    /// Demand-driven text, distinct from literal-value fields named Text.
    abstract SourceText: string
    abstract Parent: IAnalysisNode option
    abstract Children: IAnalysisNode list

type TextEdit = { Span: SourceSpan; NewText: string }

[<Sealed>]
type Diagnostic =
    member Message: string
    member Span: SourceSpan
    member Severity: Severity
    member internal ExplicitSeverity: Severity option
    member Fixes: (string * TextEdit list) list
    member internal LineInsertionFixes: Set<int>

module Diagnostic =
    val create: span: SourceSpan -> message: string -> Diagnostic
    val withSeverity: severity: Severity -> diagnostic: Diagnostic -> Diagnostic
    val withFix: title: string -> edits: TextEdit list -> diagnostic: Diagnostic -> Diagnostic
    /// An additional-file insertion fix whose newline-terminated lines may be batched by Fix All.
    /// Coincident insertions are deduplicated and ordered ordinal-ignore-case, then ordinal.
    /// Every edit must be an insertion into a declared additional file.
    val withLineInsertionFix: title: string -> edits: TextEdit list -> diagnostic: Diagnostic -> Diagnostic

[<Sealed>]
type SourceFile =
    internal new: path: string * sourceText: Lazy<string> -> SourceFile
    member Path: string
    member SourceText: string

/// Read-only, case-insensitive analyzer options. Values retain their EditorConfig casing.
[<Sealed>]
type AnalyzerOptions =
    internal new: values: System.Collections.Generic.IReadOnlyDictionary<string, string> -> AnalyzerOptions
    member TryGetValue: key: string -> string voption
    static member internal Empty: AnalyzerOptions

/// Presentation metadata shared by all findings of a rule.
[<Sealed>]
type RuleDescriptor =
    new: title: string * category: string * description: string * helpLink: string -> RuleDescriptor
    member Title: string
    member Category: string
    member Description: string
    member HelpLink: string
    static member internal Default: id: string -> RuleDescriptor

/// Flags matching Roslyn ConfigureGeneratedCodeAnalysis. Unconfigured registrations use both flags.
[<Flags>]
type GeneratedCodeAnalysisFlags =
    | None = 0
    | Analyze = 1
    | ReportDiagnostics = 2
