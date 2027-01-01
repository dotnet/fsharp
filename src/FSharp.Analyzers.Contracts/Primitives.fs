// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
namespace FSharp.Analyzers

open System

type AdditionalText =
    {
        Path: string
        Text: string
        Exists: bool
    }

[<RequireQualifiedAccess>]
type OutputKind =
    | Unknown = -1
    | Exe = 0
    | Library = 1
    | WinExe = 2
    | Module = 3

type ProjectContext =
    {
        Directory: string
        OutputFile: string option
        OutputKind: OutputKind
        Defines: string list
        LanguageVersion: string
        AdditionalFiles: AdditionalText list
    }

[<Struct>]
type SourceSpan =
    {
        FileName: string
        StartLine: int
        StartColumn: int
        EndLine: int
        EndColumn: int
    }

[<Struct>]
type SourcePosition = { Line: int; Column: int }

[<RequireQualifiedAccess>]
type Severity =
    | Hidden = 0
    | Info = 1
    | Warning = 2
    | Error = 3

[<RequireQualifiedAccess>]
type AnalysisView =
    | Syntax = 0
    | Typed = 1
    | Project = 2
    | Signature = 3
    | Declarations = 4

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

[<Struct>]
type SyntaxAccess =
    {
        Kind: SyntaxAccessKind
        Span: SourceSpan
    }

[<Struct>]
type IdentifierTrivia =
    {
        OriginalNotation: string option
        LeftParen: SourceSpan option
        RightParen: SourceSpan option
    }

[<Struct>]
type SyntaxToken =
    {
        Text: string
        Span: SourceSpan
        Trivia: IdentifierTrivia option
    }

[<Struct>]
type SyntaxLongIdentifier =
    {
        Text: string
        Identifiers: SyntaxToken list
        Dots: SourceSpan list
        Trivia: IdentifierTrivia option list
        Span: SourceSpan
        SpanWithoutTrailingDot: SourceSpan
        HasTrailingDot: bool
    }

[<Struct>]
type XmlDocumentation =
    {
        Lines: string list
        Span: SourceSpan
        ExternalFile: string option
        Signature: string option
    }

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

[<Interface>]
type IAnalysisView = interface end

[<Interface>]
type ISymbolView =
    inherit IAnalysisView

type IAnalysisNode =
    inherit IAnalysisView
    abstract Span: SourceSpan
    abstract SourceText: string
    abstract Parent: IAnalysisNode option
    abstract Children: IAnalysisNode list

type TextEdit = { Span: SourceSpan; NewText: string }

[<Sealed>]
type Diagnostic
    internal
    (message: string, span: SourceSpan, severity: Severity option, fixes: (string * TextEdit list) list, lineInsertionFixes: Set<int>) =
    member _.Message = message
    member _.Span = span
    member _.Severity = defaultArg severity Severity.Warning
    member internal _.ExplicitSeverity = severity
    member _.Fixes = fixes
    member internal _.LineInsertionFixes = lineInsertionFixes

module Diagnostic =
    let create span message =
        Diagnostic(message, span, None, [], Set.empty)

    let withSeverity severity (diagnostic: Diagnostic) =
        Diagnostic(diagnostic.Message, diagnostic.Span, Some severity, diagnostic.Fixes, diagnostic.LineInsertionFixes)

    let private appendFix lineInsertion title edits (diagnostic: Diagnostic) =
        Diagnostic(
            diagnostic.Message,
            diagnostic.Span,
            diagnostic.ExplicitSeverity,
            diagnostic.Fixes @ [ title, edits ],
            if lineInsertion then
                diagnostic.LineInsertionFixes.Add diagnostic.Fixes.Length
            else
                diagnostic.LineInsertionFixes
        )

    let withFix title edits diagnostic = appendFix false title edits diagnostic
    let withLineInsertionFix title edits diagnostic = appendFix true title edits diagnostic

[<Sealed>]
type SourceFile internal (path: string, sourceText: Lazy<string>) =
    member _.Path = path
    member _.SourceText = sourceText.Value

[<Sealed>]
type AnalyzerOptions internal (values: System.Collections.Generic.IReadOnlyDictionary<string, string>) =
    static let empty =
        AnalyzerOptions(System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase))

    static member internal Empty = empty

    member _.TryGetValue key =
        let mutable value = ""

        if values.TryGetValue(key, &value) then
            ValueSome value
        else
            ValueNone

[<Sealed>]
type RuleDescriptor(title: string, category: string, description: string, helpLink: string) =
    member _.Title = title
    member _.Category = category
    member _.Description = description
    member _.HelpLink = helpLink

    static member internal Default id =
        RuleDescriptor(id, "FSharp.Analyzers", "", "")

[<Flags>]
type GeneratedCodeAnalysisFlags =
    | None = 0
    | Analyze = 1
    | ReportDiagnostics = 2
