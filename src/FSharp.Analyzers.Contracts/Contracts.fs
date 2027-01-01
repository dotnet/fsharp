// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

namespace FSharp.Analyzers

open System
open System.Threading

[<Sealed>]
type internal RuleMetadata
    (id: string, severity: Severity, enabledByDefault: bool, descriptor: RuleDescriptor, generatedCodeAnalysis: GeneratedCodeAnalysisFlags)
    =
    new(id, severity, enabledByDefault, descriptor) =
        RuleMetadata(
            id,
            severity,
            enabledByDefault,
            descriptor,
            GeneratedCodeAnalysisFlags.Analyze
            ||| GeneratedCodeAnalysisFlags.ReportDiagnostics
        )

    member _.Id = id
    member _.Severity = severity
    member _.EnabledByDefault = enabledByDefault
    member _.Descriptor = descriptor
    member _.GeneratedCodeAnalysis = generatedCodeAnalysis

    member this.WithGeneratedCodeAnalysis flags =
        RuleMetadata(this.Id, this.Severity, this.EnabledByDefault, this.Descriptor, flags)

[<Sealed>]
type internal AnalysisState
    (
        project: ProjectContext,
        file: SourceFile,
        compilation: Lazy<IFSharpProjectSignature>,
        cancellationToken: CancellationToken,
        emit: RuleMetadata -> Diagnostic -> unit,
        options: AnalyzerOptions,
        globalOptions: AnalyzerOptions,
        isEnabled: string -> bool -> string -> bool,
        isGeneratedCode: Lazy<bool>
    ) =
    member _.Project = project
    member _.File = file
    member _.Compilation = compilation.Value
    member _.CancellationToken = cancellationToken

    member _.Emit(rule: RuleMetadata, diagnostic: Diagnostic) =
        if isEnabled rule.Id rule.EnabledByDefault diagnostic.Span.FileName then
            emit rule diagnostic

    member _.Options = options
    member _.GlobalOptions = globalOptions
    member _.IsGeneratedCode = isGeneratedCode.Value

[<Struct; NoEquality; NoComparison>]
type Context<'Node when 'Node :> IAnalysisNode> =
    val private node: 'Node
    val private state: AnalysisState
    val private rule: RuleMetadata

    internal new(node, state, rule) =
        {
            node = node
            state = state
            rule = rule
        }

    member this.Node = this.node
    member this.Project = this.state.Project
    member this.Compilation = this.state.Compilation
    member this.File = this.state.File
    member this.Span = this.node.Span
    member this.CancellationToken = this.state.CancellationToken

    member this.Report(message) =
        this.state.Emit(this.rule, Diagnostic.create this.node.Span message)

    member this.Emit(diagnostic) = this.state.Emit(this.rule, diagnostic)
    member internal this.WithNode<'T when 'T :> IAnalysisNode>(node: 'T) = Context(node, this.state, this.rule)
    member this.Options = this.state.Options
    member this.GlobalOptions = this.state.GlobalOptions
    member this.IsGeneratedCode = this.state.IsGeneratedCode

type IRuleRegistration =
    abstract DiagnosticId: string
    abstract Descriptor: RuleDescriptor
    abstract Severity: Severity
    abstract EnabledByDefault: bool
    abstract View: AnalysisView
    abstract SyntaxKinds: SyntaxKind list
    abstract TypedKinds: ExprKind list
    abstract Invoke: Context<IAnalysisNode> -> unit

type IAnalyzerRegistration =
    abstract DiagnosticIds: string list
    abstract Rules: IRuleRegistration list
    abstract GeneratedCodeAnalysis: GeneratedCodeAnalysisFlags

type IConfiguredRegistration =
    inherit IAnalyzerRegistration
    abstract Configure: project: ProjectContext -> IRuleRegistration list

[<Sealed; AttributeUsage(AttributeTargets.Method)>]
type AnalyzerExportAttribute() =
    inherit Attribute()
