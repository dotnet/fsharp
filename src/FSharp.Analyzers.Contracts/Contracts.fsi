// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

namespace FSharp.Analyzers

open System
open System.Threading

[<Sealed>]
type internal RuleMetadata =
    member Id: string
    member Severity: Severity
    member EnabledByDefault: bool
    new: id: string * severity: Severity * enabledByDefault: bool * descriptor: RuleDescriptor -> RuleMetadata
    member Descriptor: RuleDescriptor
    member GeneratedCodeAnalysis: GeneratedCodeAnalysisFlags
    member WithGeneratedCodeAnalysis: flags: GeneratedCodeAnalysisFlags -> RuleMetadata

    new:
        id: string *
        severity: Severity *
        enabledByDefault: bool *
        descriptor: RuleDescriptor *
        generatedCodeAnalysis: GeneratedCodeAnalysisFlags ->
            RuleMetadata

[<Sealed>]
type internal AnalysisState =
    member Project: ProjectContext
    member File: SourceFile
    member Compilation: IFSharpProjectSignature
    member CancellationToken: CancellationToken
    member Emit: rule: RuleMetadata * diagnostic: Diagnostic -> unit

    member Options: AnalyzerOptions
    member GlobalOptions: AnalyzerOptions
    member IsGeneratedCode: bool

    new:
        project: ProjectContext *
        file: SourceFile *
        compilation: Lazy<IFSharpProjectSignature> *
        cancellationToken: CancellationToken *
        emit: (RuleMetadata -> Diagnostic -> unit) *
        options: AnalyzerOptions *
        globalOptions: AnalyzerOptions *
        isEnabled: (string -> bool -> string -> bool) *
        isGeneratedCode: Lazy<bool> ->
            AnalysisState

/// A host-created callback input. Copies share the file, project, cancellation and diagnostic sink.
/// Report uses the node's span and rule's severity; Emit preserves an explicitly set severity.
/// The context itself does not allocate when a callback is invoked.
[<Struct; NoEquality; NoComparison>]
type Context<'Node when 'Node :> IAnalysisNode> =
    val private node: 'Node
    val private state: AnalysisState
    val private rule: RuleMetadata
    internal new: node: 'Node * state: AnalysisState * rule: RuleMetadata -> Context<'Node>
    member Node: 'Node
    member Project: ProjectContext
    /// The shared semantic identity of this check, with exported and referenced signatures.
    /// A file check supplies the partial signature up to that file.
    /// This root exposes no file trees. Register IFSharpProject to access checked files.
    member Compilation: IFSharpProjectSignature
    /// The current source file; a project callback has an empty path and source text.
    member File: SourceFile
    member Span: SourceSpan
    member CancellationToken: CancellationToken
    member Report: message: string -> unit
    member Emit: diagnostic: Diagnostic -> unit
    member internal WithNode<'T when 'T :> IAnalysisNode> : node: 'T -> Context<'T>
    /// Options for the current file, or global options for a project callback.
    member Options: AnalyzerOptions
    /// Project-wide options from global analyzer configs, including MSBuild-visible properties.
    member GlobalOptions: AnalyzerOptions
    /// True for a generated source file; evaluated at most once per file/configuration snapshot.
    member IsGeneratedCode: bool

type IRuleRegistration =
    abstract DiagnosticId: string
    abstract Descriptor: RuleDescriptor
    abstract Severity: Severity
    /// False for opt-in rules. Hosts run them only when their diagnostic ID is explicitly enabled.
    abstract EnabledByDefault: bool
    abstract View: AnalysisView
    abstract SyntaxKinds: SyntaxKind list
    abstract TypedKinds: ExprKind list
    abstract Invoke: Context<IAnalysisNode> -> unit

type IAnalyzerRegistration =
    /// All possible diagnostic IDs, available without configuring a project.
    abstract DiagnosticIds: string list
    abstract Rules: IRuleRegistration list
    abstract GeneratedCodeAnalysis: GeneratedCodeAnalysisFlags

/// A registration whose rules depend on the project, e.g. on its additional files.
/// The host reuses the rules while the project context is unchanged.
type IConfiguredRegistration =
    inherit IAnalyzerRegistration
    abstract Configure: project: ProjectContext -> IRuleRegistration list

/// Marks a public static parameterless method that returns an IAnalyzerRegistration.
[<Sealed; AttributeUsage(AttributeTargets.Method)>]
type AnalyzerExportAttribute =
    inherit Attribute
    new: unit -> AnalyzerExportAttribute
