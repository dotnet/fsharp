// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
namespace FSharp.Analyzers

open System
open System.Collections.Generic

[<AutoOpen>]
module Dsl =
    type internal RuleTarget =
        {
            View: AnalysisView
            SyntaxKinds: SyntaxKind list
            TypedKinds: ExprKind list
            ProjectFiles: bool
            Callback: Context<IAnalysisNode> -> unit
        }

    [<Sealed>]
    type RuleSpec internal (severity: Severity, enabledByDefault: bool, actions: RuleTarget list, descriptor: RuleDescriptor) =
        member internal _.Severity = severity
        member internal _.EnabledByDefault = enabledByDefault
        member internal _.Actions = actions
        member internal _.Descriptor = descriptor

    [<Sealed>]
    type internal RuleAction(id: string, severity: Severity, enabledByDefault: bool, target: RuleTarget, descriptor: RuleDescriptor) =
        let metadata = RuleMetadata(id, severity, enabledByDefault, descriptor)
        member _.Metadata = metadata
        member _.Callback = target.Callback
        member _.ProjectFiles = target.ProjectFiles

        interface IRuleRegistration with
            member _.DiagnosticId = id
            member _.Descriptor = descriptor
            member _.Severity = severity
            member _.EnabledByDefault = enabledByDefault
            member _.View = target.View
            member _.SyntaxKinds = target.SyntaxKinds
            member _.TypedKinds = target.TypedKinds
            member _.Invoke context = target.Callback context

    let private indexKinds (groups: (Type * 'Kind[])[]) =
        let types = Dictionary<Type, 'Kind list>(groups.Length)

        for nodeType, kinds in groups do
            types.Add(nodeType, List.ofArray kinds)

        types

    let private syntaxTypes = indexKinds KindTable.syntaxTypes
    let private typedTypes = indexKinds KindTable.typedTypes

    let private allTypedKinds =
        [ yield! typedTypes[typeof<IExprNode>]; yield! KindTable.declarationKinds ]

    let private typedView kinds =
        let declaration kind =
            Array.contains kind KindTable.declarationKinds

        if List.forall declaration kinds then
            AnalysisView.Declarations
        elif List.exists declaration kinds then
            invalidArg (nameof kinds) "Register declarations and checked nodes in separate callbacks."
        else
            AnalysisView.Typed

    let private kindsOf (types: Dictionary<Type, 'Kind list>) nodeType =
        match types.TryGetValue nodeType with
        | true, kinds -> kinds
        | _ -> invalidArg (nameof nodeType) "Only generated host-implemented node interfaces can be registered."

    let private checkedKinds message all kinds =
        if
            List.isEmpty kinds
            || List.exists (fun kind -> not (List.contains kind all)) kinds
        then
            invalidArg (nameof kinds) message

        List.distinct kinds

    let private add (spec: RuleSpec) view syntaxKinds typedKinds projectFiles (callback: Context<'T> -> unit) =
        RuleSpec(
            spec.Severity,
            spec.EnabledByDefault,
            spec.Actions
            @ [
                {
                    View = view
                    SyntaxKinds = syntaxKinds
                    TypedKinds = typedKinds
                    ProjectFiles = projectFiles
                    Callback = fun context -> callback (context.WithNode(unbox<'T> context.Node))
                }
            ],
            spec.Descriptor
        )

    let private describe (spec: RuleSpec) descriptor =
        RuleSpec(spec.Severity, spec.EnabledByDefault, spec.Actions, descriptor)

    type RuleBuilder(diagnosticId: string) =
        member _.Yield(_: 'T) =
            RuleSpec(Severity.Warning, true, [], RuleDescriptor.Default diagnosticId)

        member _.Run(spec: RuleSpec) =
            [
                for target in spec.Actions ->
                    RuleAction(diagnosticId, spec.Severity, spec.EnabledByDefault, target, spec.Descriptor) :> IRuleRegistration
            ]

        [<CustomOperation("severity")>]
        member _.Severity(spec: RuleSpec, severity) =
            RuleSpec(severity, spec.EnabledByDefault, spec.Actions, spec.Descriptor)

        [<CustomOperation("enabledByDefault")>]
        member _.EnabledByDefault(spec: RuleSpec, enabled) =
            RuleSpec(spec.Severity, enabled, spec.Actions, spec.Descriptor)

        [<CustomOperation("title")>]
        member _.Title(spec: RuleSpec, value) =
            describe spec (RuleDescriptor(value, spec.Descriptor.Category, spec.Descriptor.Description, spec.Descriptor.HelpLink))

        [<CustomOperation("category")>]
        member _.Category(spec: RuleSpec, value) =
            describe spec (RuleDescriptor(spec.Descriptor.Title, value, spec.Descriptor.Description, spec.Descriptor.HelpLink))

        [<CustomOperation("description")>]
        member _.Description(spec: RuleSpec, value) =
            describe spec (RuleDescriptor(spec.Descriptor.Title, spec.Descriptor.Category, value, spec.Descriptor.HelpLink))

        [<CustomOperation("helpLink")>]
        member _.HelpLink(spec: RuleSpec, value) =
            describe spec (RuleDescriptor(spec.Descriptor.Title, spec.Descriptor.Category, spec.Descriptor.Description, value))

        [<CustomOperation("onSyntax")>]
        member _.OnSyntax<'T when 'T :> ISyntaxNode>(spec: RuleSpec, callback: Context<'T> -> unit) =
            add spec AnalysisView.Syntax (kindsOf syntaxTypes typeof<'T>) [] false callback

        [<CustomOperation("onTyped")>]
        member _.OnTyped<'T when 'T :> IExprNode>(spec: RuleSpec, callback: Context<'T> -> unit) =
            let kinds = kindsOf typedTypes typeof<'T>
            add spec (typedView kinds) [] kinds false callback

        [<CustomOperation("onSyntaxKinds")>]
        member _.OnSyntaxKinds(spec: RuleSpec, kinds: SyntaxKind list, callback: Context<ISyntaxNode> -> unit) =
            let kinds =
                checkedKinds "Only concrete generated syntax kinds can be registered." syntaxTypes[typeof<ISyntaxNode>] kinds

            add spec AnalysisView.Syntax kinds [] false callback

        [<CustomOperation("onTypedKinds")>]
        member _.OnTypedKinds(spec: RuleSpec, kinds: ExprKind list, callback: Context<IExprNode> -> unit) =
            let kinds =
                checkedKinds "Only concrete generated typed kinds can be registered." allTypedKinds kinds

            add spec (typedView kinds) [] kinds false callback

        [<CustomOperation("onProject")>]
        member _.OnProject<'T when 'T :> IFSharpProjectSignature>(spec: RuleSpec, callback: Context<'T> -> unit) =
            if
                typeof<'T> <> typeof<IFSharpProject>
                && typeof<'T> <> typeof<IFSharpProjectSignature>
            then
                invalidArg "nodeType" "Only IFSharpProject and IFSharpProjectSignature can be registered."

            add spec AnalysisView.Project [] [ ExprKind.FSharpProject ] (typeof<'T> = typeof<IFSharpProject>) callback

        [<CustomOperation("onSignature")>]
        member _.OnSignature(spec: RuleSpec, callback: Context<IFSharpProjectSignature> -> unit) =
            add spec AnalysisView.Signature [] [ ExprKind.FSharpProject ] false callback

    let rule diagnosticId = RuleBuilder(diagnosticId)

    let private defaultGeneratedCodeAnalysis =
        GeneratedCodeAnalysisFlags.Analyze
        ||| GeneratedCodeAnalysisFlags.ReportDiagnostics

    let analyzer (rules: IRuleRegistration list seq) =
        let registrations = rules |> Seq.concat |> Seq.toList
        let ids = registrations |> List.map _.DiagnosticId |> List.distinct

        { new IAnalyzerRegistration with
            member _.DiagnosticIds = ids
            member _.Rules = registrations
            member _.GeneratedCodeAnalysis = defaultGeneratedCodeAnalysis
        }

    let configured diagnosticIds (create: ProjectContext -> IRuleRegistration list seq) =
        { new IConfiguredRegistration with
            member _.DiagnosticIds = List.distinct diagnosticIds
            member _.Rules = []
            member _.GeneratedCodeAnalysis = defaultGeneratedCodeAnalysis

            member _.Configure project =
                create project |> Seq.concat |> Seq.toList
        }
        :> IAnalyzerRegistration

    let withGeneratedCodeAnalysis flags (registration: IAnalyzerRegistration) =
        match registration with
        | :? IConfiguredRegistration as configured ->
            { new IConfiguredRegistration with
                member _.Configure project = configured.Configure project
                member _.DiagnosticIds = registration.DiagnosticIds
                member _.Rules = registration.Rules
                member _.GeneratedCodeAnalysis = flags
            }
            :> IAnalyzerRegistration
        | _ ->
            { new IAnalyzerRegistration with
                member _.DiagnosticIds = registration.DiagnosticIds
                member _.Rules = registration.Rules
                member _.GeneratedCodeAnalysis = flags
            }
