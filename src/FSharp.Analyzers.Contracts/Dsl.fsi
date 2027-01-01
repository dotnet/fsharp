// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
namespace FSharp.Analyzers

[<AutoOpen>]
module Dsl =
    [<Sealed>]
    type RuleSpec

    [<Sealed>]
    type internal RuleAction =
        interface IRuleRegistration
        member Metadata: RuleMetadata
        member Callback: (Context<IAnalysisNode> -> unit)
        member ProjectFiles: bool

    /// Type-directed registration. Annotate the callback's Context node interface.
    type RuleBuilder =
        new: diagnosticId: string -> RuleBuilder
        member Yield: value: 'T -> RuleSpec
        member Run: spec: RuleSpec -> IRuleRegistration list

        [<CustomOperation("severity")>]
        member Severity: spec: RuleSpec * severity: Severity -> RuleSpec

        /// Opt-in rules are enabled by --warnon:ID or MSBuild WarnOn; true by default.
        [<CustomOperation("enabledByDefault")>]
        member EnabledByDefault: spec: RuleSpec * enabled: bool -> RuleSpec

        [<CustomOperation("title")>]
        member Title: spec: RuleSpec * value: string -> RuleSpec

        [<CustomOperation("category")>]
        member Category: spec: RuleSpec * value: string -> RuleSpec

        [<CustomOperation("description")>]
        member Description: spec: RuleSpec * value: string -> RuleSpec

        [<CustomOperation("helpLink")>]
        member HelpLink: spec: RuleSpec * value: string -> RuleSpec

        /// A category interface selects all its concrete kinds. Author-defined node interfaces are rejected.
        [<CustomOperation("onSyntax")>]
        member OnSyntax<'T when 'T :> ISyntaxNode> : spec: RuleSpec * callback: (Context<'T> -> unit) -> RuleSpec

        /// Visits checked nodes before optimization, without compiler witnesses.
        /// Declaration interfaces select the isolated file-declaration view without symbol-use capture.
        [<CustomOperation("onTyped")>]
        member OnTyped<'T when 'T :> IExprNode> : spec: RuleSpec * callback: (Context<'T> -> unit) -> RuleSpec

        [<CustomOperation("onSyntaxKinds")>]
        member OnSyntaxKinds:
            spec: RuleSpec * kinds: SyntaxKind list * callback: (Context<ISyntaxNode> -> unit) -> RuleSpec

        [<CustomOperation("onTypedKinds")>]
        /// Declaration and checked-expression kinds require separate callbacks.
        member OnTypedKinds: spec: RuleSpec * kinds: ExprKind list * callback: (Context<IExprNode> -> unit) -> RuleSpec

        [<CustomOperation("onProject")>]
        /// IFSharpProjectSignature captures only exported symbols; IFSharpProject also retains file contents and symbol uses.
        member OnProject<'T when 'T :> IFSharpProjectSignature> :
            spec: RuleSpec * callback: (Context<'T> -> unit) -> RuleSpec

        /// Observes the exported signature without capturing file trees or symbol uses.
        /// Runs once per project check. A file check supplies its partial signature and only that file in SourceFiles.
        [<CustomOperation("onSignature")>]
        member OnSignature: spec: RuleSpec * callback: (Context<IFSharpProjectSignature> -> unit) -> RuleSpec

    val rule: diagnosticId: string -> RuleBuilder
    val analyzer: rules: IRuleRegistration list seq -> IAnalyzerRegistration

    /// Declares all possible IDs without a project. The host rejects configured rules using any other ID.
    val configured:
        diagnosticIds: string list -> create: (ProjectContext -> IRuleRegistration list seq) -> IAnalyzerRegistration

    /// Registration-wide generated-code policy. The default is Analyze | ReportDiagnostics, as in Roslyn.
    val withGeneratedCodeAnalysis:
        flags: GeneratedCodeAnalysisFlags -> registration: IAnalyzerRegistration -> IAnalyzerRegistration
