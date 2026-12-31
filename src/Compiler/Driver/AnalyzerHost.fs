// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal FSharp.Compiler.AnalyzerHost

open System
open System.Collections.Generic
open System.Reflection
open System.Threading
open FSharp.Analyzers
open FSharp.Compiler.CompilerConfig
open FSharp.Compiler.CompilerDiagnostics
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.IO
open FSharp.Compiler.NameResolution
open FSharp.Compiler.DiagnosticsLogger
open FSharp.Compiler.Symbols
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text
open FSharp.Compiler.TypedTree

let private failureId = "AD0001"

let private fullPath (directory: string) (path: string) =
    IO.Path.GetFullPath(
        if IO.Path.IsPathRooted path then
            path
        else
            IO.Path.Combine(directory, path)
    )

let private report id (message: string) m =
    warning (AnalyzerDiagnostic(id, RichText.mkText message, m, ValueNone))

/// Reports a rule's diagnostic, with the rule's severity unless the diagnostic sets one.
/// Fix edits may target analyzed source or an explicitly declared additional input.
let private emit (project: ProjectContext) sourceOf =
    let comparer = AnalyzerLoader.pathComparer
    let normalize = fullPath project.Directory

    let additional =
        lazy
            (let table = Dictionary<string, AdditionalText * AnalyzerTree.Source>(comparer)

             for input in project.AdditionalFiles do
                 let path = normalize input.Path

                 let source =
                     match sourceOf path with
                     | Some source -> source
                     | None -> AnalyzerTree.Source(path, lazy SourceText.ofString input.Text)

                 table[path] <- input, source

             table)

    let send
        (additional: Dictionary<string, AdditionalText * AnalyzerTree.Source>)
        emitterOf
        (rule: RuleMetadata)
        (diagnostic: FSharp.Analyzers.Diagnostic)
        =
        let id = rule.Id

        let fixes =
            [
                for index, (title, edits) in List.indexed diagnostic.Fixes ->
                    let mergeLines = diagnostic.LineInsertionFixes.Contains index

                    let edits =
                        [
                            for edit in edits ->
                                let path = normalize edit.Span.FileName

                                let source, isNewFile, isAdditional =
                                    match additional.TryGetValue path with
                                    | true, (input, source) -> source, not input.Exists, true
                                    | _ ->
                                        match emitterOf path with
                                        | Some source -> source, false, false
                                        | None -> invalidOp (FSComp.SR.analyzerInvalidFix title)

                                let m = AnalyzerTree.range edit.Span

                                let oldText =
                                    match source.TryText(Range.mkRange source.FileName m.Start m.End) with
                                    | ValueSome text -> text
                                    | ValueNone -> invalidOp (FSComp.SR.analyzerInvalidFix title)

                                if mergeLines && (not isAdditional || m.Start <> m.End) then
                                    invalidOp (FSComp.SR.analyzerInvalidFix title)

                                {
                                    Range = Range.mkRange path m.Start m.End
                                    OldText = oldText
                                    NewText = edit.NewText
                                    ContentHash = source.ContentHash
                                    IsNewFile = isNewFile
                                    MergeLines = mergeLines
                                }
                        ]
                        |> List.sortWith (fun a b ->
                            let file = comparer.Compare(a.Range.FileName, b.Range.FileName)

                            if file <> 0 then
                                file
                            else
                                compare
                                    (a.Range.StartLine, a.Range.StartColumn, a.Range.EndLine, a.Range.EndColumn)
                                    (b.Range.StartLine, b.Range.StartColumn, b.Range.EndLine, b.Range.EndColumn))

                    let overlaps =
                        edits
                        |> List.pairwise
                        |> List.exists (fun (a, b) ->
                            comparer.Equals(a.Range.FileName, b.Range.FileName)
                            && (Position.posGt a.Range.End b.Range.Start
                                || not mergeLines && a.Range.Start = a.Range.End && a.Range = b.Range))

                    if overlaps then
                        invalidOp (FSComp.SR.analyzerInvalidFix title)

                    title, edits
            ]

        let severity =
            match defaultArg diagnostic.ExplicitSeverity rule.Severity with
            | Severity.Hidden -> FSharpDiagnosticSeverity.Hidden
            | Severity.Info -> FSharpDiagnosticSeverity.Info
            | Severity.Warning -> FSharpDiagnosticSeverity.Warning
            | Severity.Error -> FSharpDiagnosticSeverity.Error
            | _ -> invalidArg (nameof diagnostic) "Invalid diagnostic severity."

        let exn =
            AnalyzerDiagnostic(
                id,
                RichText.mkText diagnostic.Message,
                AnalyzerTree.range diagnostic.Span,
                ValueSome(struct (rule.Descriptor, fixes))
            )

        diagnosticSink (PhasedDiagnostic.Create(exn, DiagnosticsThreadStatics.BuildPhase, severity))

    fun emitterOf -> send additional.Value emitterOf

let private isSupported (rule: IRuleRegistration) =
    DiagnosticId.isCustom rule.DiagnosticId
    && (match rule.Severity with
        | Severity.Hidden
        | Severity.Info
        | Severity.Warning
        | Severity.Error -> true
        | _ -> false)
    && (match rule.View with
        | AnalysisView.Syntax ->
            not rule.SyntaxKinds.IsEmpty
            && rule.TypedKinds.IsEmpty
            && rule.SyntaxKinds
               |> List.forall (fun kind ->
                   KindTable.syntaxTypes
                   |> Array.exists (fun (_, kinds) -> Array.contains kind kinds))
        | AnalysisView.Typed ->
            rule.SyntaxKinds.IsEmpty
            && not rule.TypedKinds.IsEmpty
            && rule.TypedKinds
               |> List.forall (fun kind ->
                   KindTable.typedTypes
                   |> Array.exists (fun (nodeType, kinds) -> nodeType = typeof<IExprNode> && Array.contains kind kinds))
        | AnalysisView.Declarations ->
            rule.SyntaxKinds.IsEmpty
            && not rule.TypedKinds.IsEmpty
            && rule.TypedKinds
               |> List.forall (fun kind -> Array.contains kind KindTable.declarationKinds)
        | AnalysisView.Project
        | AnalysisView.Signature -> rule.SyntaxKinds.IsEmpty && rule.TypedKinds = [ ExprKind.FSharpProject ]
        | _ -> false)

let private validated (ids: string list) (getRules: unit -> IRuleRegistration list) =
    let declared = HashSet<string>(ids, StringComparer.Ordinal)

    for id in declared do
        if not (DiagnosticId.isCustom id) then
            invalidOp (FSComp.SR.analyzerInvalidRule id)

    let rules = getRules ()

    for rule in rules do
        if not (declared.Contains rule.DiagnosticId) then
            invalidOp $"Analyzer returned undeclared diagnostic ID '{rule.DiagnosticId}'."

        if not (isSupported rule) then
            invalidOp (FSComp.SR.analyzerInvalidRule rule.DiagnosticId)

    rules

let private contracts =
    typeof<AnalyzerExportAttribute>.Assembly.GetName().Name |> nonNull

/// Whether the assembly references the contracts, read from its metadata without loading it, as Roslyn reads the
/// languages of analyzers. Other assemblies are dependencies of analyzers, or analyzers of other languages, which
/// the SDK passes because it passes every assembly of an analyzer folder.
let private referencesContracts (path: string) =
    use stream = FileSystem.OpenFileForReadShim path
    use reader = new System.Reflection.PortableExecutable.PEReader(stream)

    let metadata =
        System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader reader

    metadata.AssemblyReferences
    |> Seq.exists (fun handle -> metadata.StringComparer.Equals(metadata.GetAssemblyReference(handle).Name, contracts))

/// Missing and unreadable files stay candidates, so that loading reports them.
let private isAnalyzerCandidate path =
    try
        referencesContracts path
    with _ ->
        true

/// The registrations of the AnalyzerExport methods. As in Roslyn, an assembly without them adds no rules and no diagnostic,
/// because the SDK passes every assembly of a package's analyzer folder, including helpers that reference the contracts.
let private exportsOf (assembly: Assembly) =
    let exports =
        [
            for t in assembly.GetExportedTypes() do
                for export in t.GetMethods(BindingFlags.Public ||| BindingFlags.Static) do
                    if export.IsDefined(typeof<AnalyzerExportAttribute>, false) then
                        if
                            export.GetParameters().Length <> 0
                            || export.ContainsGenericParameters
                            || not (typeof<IAnalyzerRegistration>.IsAssignableFrom export.ReturnType)
                        then
                            invalidOp (FSComp.SR.analyzerInvalidExport $"{t.FullName}.{export.Name}")

                        yield export.Invoke(null, [||]) |> nonNull :?> IAnalyzerRegistration
        ]

    for export in exports do
        validated export.DiagnosticIds (fun () -> export.Rules) |> ignore

    exports

let private registrations =
    System.Runtime.CompilerServices.ConditionalWeakTable<Assembly, IAnalyzerRegistration list>()

let private load paths =
    [
        for path in paths ->
            path,
            try
                let assembly = AnalyzerLoader.load path

                // Only successful exports are cached; a failing export runs again on the next request.
                match registrations.TryGetValue assembly with
                | true, cached -> Ok cached
                | _ ->
                    let exported = exportsOf assembly

                    registrations.GetValue(assembly, fun _ -> exported) |> ignore
                    Ok exported
            with error ->
                Result.Error(error.GetBaseException().Message)
    ]

let declaredIds path =
    match load [ path ] with
    | [ _, Ok exports ] -> exports |> List.collect _.DiagnosticIds
    | _ -> []

let private additionalTexts =
    System.Collections.Concurrent.ConcurrentDictionary<string, DateTime * string>(StringComparer.OrdinalIgnoreCase)

let private additionalText path =
    let stamp = FileSystem.GetLastWriteTimeShim path

    let struct (text, exists) =
        match additionalTexts.TryGetValue path with
        | _ when not (FileSystem.FileExistsShim path) -> struct ("", false)
        | true, (cached, text) when cached = stamp -> struct (text, true)
        | _ ->
            use stream = FileSystem.OpenFileForReadShim path
            let text = stream.ReadAllText()
            additionalTexts[path] <- stamp, text
            struct (text, true)

    {
        Path = path
        Text = text
        Exists = exists
    }

let private projectOf (tcConfig: TcConfig) readInput =
    {
        Directory = tcConfig.implicitIncludeDir
        OutputFile = tcConfig.outputFile
        OutputKind = AnalyzerProjectFacts.outputKind tcConfig
        Defines = tcConfig.conditionalDefines
        LanguageVersion = tcConfig.langVersion.SpecifiedVersionString
        AdditionalFiles = tcConfig.analyzerAdditionalFiles |> List.map readInput
    }

let private configuredRules =
    System.Runtime.CompilerServices.ConditionalWeakTable<
        IConfiguredRegistration,
        (ProjectContext * Result<IRuleRegistration list, string>) option ref
     >()

let private configure (registration: IConfiguredRegistration) project =
    let last = configuredRules.GetValue(registration, (fun _ -> ref None))

    match lock last (fun () -> last.Value) with
    | Some(cached, rules) when cached = project -> rules
    | _ ->
        let rules =
            try
                Ok(validated registration.DiagnosticIds (fun () -> registration.Configure project))
            with error ->
                Result.Error(error.GetBaseException().Message)

        lock last (fun () -> last.Value <- Some(project, rules))
        rules

type private DispatchRule =
    {
        Registration: IRuleRegistration
        Metadata: RuleMetadata
        Invoke: Context<IAnalysisNode> -> unit
    }

    member this.FailureKey =
        if this.Metadata.GeneratedCodeAnalysis = AnalyzerGeneratedCode.all then
            this.Registration :> obj
        else
            this.Metadata :> obj

let private rulesFor (tcConfig: TcConfig) project =
    [
        for path, loaded in load (tcConfig.analyzerPaths |> List.filter isAnalyzerCandidate) ->
            path,
            loaded
            |> Result.bind (fun exports ->
                exports
                |> List.fold
                    (fun rules export ->
                        match rules with
                        | Ok rules ->
                            let more =
                                match export with
                                | :? IConfiguredRegistration as configured -> configure configured project
                                | _ -> Ok export.Rules

                            more
                            |> Result.map (fun more ->
                                [
                                    yield! rules
                                    for rule in more do
                                        let struct (metadata, invoke) =
                                            AnalyzerGeneratedCode.actionOf export.GeneratedCodeAnalysis rule

                                        yield
                                            {
                                                Registration = rule
                                                Metadata = metadata
                                                Invoke = invoke
                                            }
                                ])
                        | error -> error)
                    (Ok []))
    ]

type private DispatchPlan(rules: DispatchRule list, count: int, kindsOf: IRuleRegistration -> int list) =
    let buckets = Array.init count (fun _ -> ResizeArray<DispatchRule>())

    do
        for action in rules do
            for kind in kindsOf action.Registration do
                buckets[kind].Add action

    let dispatch = buckets |> Array.map _.ToArray()

    let filtersGenerated =
        rules
        |> List.exists (fun rule -> rule.Metadata.GeneratedCodeAnalysis <> AnalyzerGeneratedCode.all)

    member _.IsEmpty = dispatch.Length = 0
    member _.Dispatch = dispatch
    member val Wanted = dispatch |> Array.map (fun rules -> rules.Length > 0)
    member _.FiltersGenerated = filtersGenerated

    member _.DispatchForFile(generated: Lazy<AnalyzerGeneratedCode.FileClassification>) =
        if not filtersGenerated then
            dispatch
        else
            match generated.Value with
            | AnalyzerGeneratedCode.UserFile -> dispatch
            | AnalyzerGeneratedCode.GeneratedFile ->
                dispatch
                |> Array.map (
                    Array.filter (fun action ->
                        AnalyzerGeneratedCode.allows GeneratedCodeAnalysisFlags.Analyze action.Metadata.GeneratedCodeAnalysis)
                )
            | AnalyzerGeneratedCode.Declarations _ as generated ->
                dispatch
                |> Array.map (
                    Array.map (fun action ->
                        if AnalyzerGeneratedCode.allows GeneratedCodeAnalysisFlags.Analyze action.Metadata.GeneratedCodeAnalysis then
                            action
                        else
                            { action with
                                Invoke =
                                    fun context ->
                                        if not (generated.Contains context.Span) then
                                            action.Invoke context
                            })
                )

let private invokeRules (state: AnalysisState) (failed: HashSet<obj>) node (actions: DispatchRule[]) =
    for action in actions do
        state.CancellationToken.ThrowIfCancellationRequested()
        let key = action.FailureKey

        if not (failed.Contains key) then
            try
                action.Invoke(Context(node, state, action.Metadata))
            with
            | :? OperationCanceledException when state.CancellationToken.IsCancellationRequested -> reraise ()
            | error ->
                failed.Add key |> ignore
                let m = AnalyzerTree.range node.Span
                report failureId (FSComp.SR.analyzerRuleFailed (action.Registration.DiagnosticId, error.Message)) m

let private dispatch
    (plan: DispatchPlan)
    (state: AnalysisState)
    (failed: HashSet<obj>)
    (generated: Lazy<AnalyzerGeneratedCode.FileClassification>)
    (walk: bool[] -> (IAnalysisNode -> unit) -> unit)
    =
    let actions = plan.DispatchForFile generated

    let wanted =
        if obj.ReferenceEquals(actions, plan.Dispatch) then
            plan.Wanted
        else
            actions |> Array.map (fun actions -> actions.Length > 0)

    walk wanted (fun node ->
        let kind =
            match node with
            | :? ISyntaxNode as node -> int node.Kind
            | :? IExprNode as node -> int node.Kind
            | _ -> invalidOp "Unmapped analyzer node."

        invokeRules state failed node actions[kind])

type AnalyzedFile =
    {
        Input: ParsedInput
        Source: Lazy<ISourceText>
        Typed: Lazy<AnalyzerProjection.FileData option>
        Declarations: Lazy<AnalyzerProjection.DeclarationData option>
    }

let captured (sink: TcResultsSinkImpl) () =
    Seq.concat (sink.GetSymbolUses().AllUsesOfSymbols), sink.GetOpenDeclarations()

let typed
    (tcGlobals, tcImports, ccu, ccuSig)
    (input: ParsedInput)
    (implFile: CheckedImplFile option)
    (captured: unit -> TcSymbolUseData seq * OpenDeclaration[])
    : Lazy<AnalyzerProjection.FileData option> =
    lazy
        (let cenv = lazy (SymbolEnv(tcGlobals, ccu, Some ccuSig, tcImports))

         match input, implFile with
         | ParsedInput.SigFile _, _
         | ParsedInput.ImplFile _, Some _ -> Some()
         | ParsedInput.ImplFile _, None -> None
         |> Option.map (fun () ->
             let captured = lazy (captured ())

             {
                 IsSignature =
                     match input with
                     | ParsedInput.SigFile _ -> true
                     | ParsedInput.ImplFile _ -> false
                 Contents =
                     lazy
                         (implFile
                          |> Option.map (fun file -> FSharpImplementationFileContents(cenv.Value, file)))
                 Signature = lazy FSharpAssemblySignature(tcGlobals, ccu, ccuSig, tcImports, None, ccuSig)
                 SymbolUses =
                     lazy
                         [
                             let symbolUses, _ = captured.Value

                             // The checker can resolve one name twice, as for literal initializers; analyzers see each use once.
                             let seen =
                                 HashSet<struct (range * ItemOccurrence * Item)>(
                                     { new IEqualityComparer<struct (range * ItemOccurrence * Item)> with
                                         member _.GetHashCode(struct (m, _, _)) = hash m

                                         member _.Equals(struct (m1, occurrence1, item1), struct (m2, occurrence2, item2)) =
                                             Range.equals m1 m2
                                             && occurrence1 = occurrence2
                                             && ItemsAreEffectivelyEqual tcGlobals item1 item2
                                     }
                                 )

                             for u in symbolUses do
                                 if
                                     u.ItemOccurrence <> ItemOccurrence.RelatedText
                                     && seen.Add(struct (u.Range, u.ItemOccurrence, u.ItemWithInst.Item))
                                 then
                                     AnalyzerProjection.CapturedSymbolUseData(cenv, u.ItemWithInst.Item, u.ItemOccurrence, u.Range)
                                     :> AnalyzerProjection.SymbolUseData
                         ]
                 NameOfOperators =
                     lazy
                         [
                             let symbolUses, _ = captured.Value

                             for useInfo in symbolUses do
                                 match useInfo.ItemWithInst.Item with
                                 | Item.Value value when FSharp.Compiler.TypedTreeOps.AttributeHelpers.isNameOfValRef tcGlobals value ->
                                     yield useInfo.Range
                                 | _ -> ()
                         ]
                 OpenDeclarations =
                     lazy
                         [
                             let _, openDeclarations = captured.Value
                             for decl in openDeclarations -> FSharpOpenDeclaration(cenv.Value, decl)
                         ]
             }))

let declarations environment (input: ParsedInput) signature generatedAttributes =
    lazy
        (let tcGlobals, tcImports, ccu, ccuSig = environment

         signature
         |> Option.map (fun signature ->
             let environment = lazy (SymbolEnv(tcGlobals, ccu, Some ccuSig, tcImports))

             {
                 AnalyzerProjection.Symbols = fun ct -> AnalyzerDeclaredSymbols.create environment.Value input.FileName ct signature
                 AnalyzerProjection.GeneratedAttributes = generatedAttributes
             }))

let checkedFile
    environment
    (input: ParsedInput)
    source
    (implFile: CheckedImplFile option)
    (ownSignature: ModuleOrNamespaceType option)
    capture
    =
    let signature =
        match input with
        | ParsedInput.SigFile _ -> ownSignature
        | ParsedInput.ImplFile _ -> implFile |> Option.map _.Signature

    let generatedAttributes ct =
        let tcGlobals, tcImports, ccu, ccuSig = environment
        AnalyzerDeclaredSymbols.generatedAttributes (SymbolEnv(tcGlobals, ccu, Some ccuSig, tcImports)) signature implFile ct

    {
        Input = input
        Source = source
        Typed = typed environment input implFile capture
        Declarations = declarations environment input signature generatedAttributes
    }

let private explicitlyEnabled (tcConfig: TcConfig) id =
    let enabled, asError = tcConfig.diagnosticsOptions.CustomWarning id
    enabled = Some true || (enabled <> Some false && asError = Some true)

let private loadedRules (tcConfig: TcConfig) results =
    [
        for _, rules in results do
            match rules with
            | Ok(rules: DispatchRule list) ->
                for action in rules do
                    let rule = action.Registration

                    if
                        rule.EnabledByDefault
                        || explicitlyEnabled tcConfig rule.DiagnosticId
                        || (match tcConfig.diagnosticsOptions.AnalyzerConfig with
                            | ValueSome config -> config.MayConfigureDiagnostic rule.DiagnosticId
                            | ValueNone -> false)
                    then
                        yield action
            | Result.Error _ -> ()
    ]

let private enabledForFile (tcConfig: TcConfig) fileName id enabledByDefault =
    enabledByDefault
    || explicitlyEnabled tcConfig id
    || (match tcConfig.diagnosticsOptions.AnalyzerConfig with
        | ValueSome config -> config.ExplicitlyEnabled(fileName, id)
        | ValueNone -> false)

let private ruleEnabled (tcConfig: TcConfig) fileName (warnon: Set<string>) (action: DispatchRule) =
    let rule = action.Registration
    let options = tcConfig.diagnosticsOptions
    let enabled, asError = options.CustomWarning rule.DiagnosticId

    enabledForFile tcConfig fileName rule.DiagnosticId rule.EnabledByDefault
    && (enabled <> Some false || warnon.Contains rule.DiagnosticId)
    && (match options.AnalyzerConfig with
        | ValueSome config ->
            asError = Some true
            || config.Severity(fileName, rule.DiagnosticId, enabled.IsNone && asError.IsNone, action.Metadata.Descriptor.Category)
               <> ValueSome AnalyzerConfig.Report.Suppress
        | ValueNone -> true)

type private FilePlans =
    {
        Syntax: DispatchPlan
        Typed: DispatchPlan
        Declarations: DispatchPlan
        Project: DispatchRule[]
        SignatureProject: DispatchRule[]
        Signature: DispatchRule[]
        FiltersGenerated: bool
    }

let private emptyDispatch = DispatchPlan([], 0, fun _ -> [])

let private usesProjectFiles (action: DispatchRule) =
    match action.Registration with
    | :? RuleAction as action -> action.ProjectFiles
    | _ -> true

let private createPlans (rules: DispatchRule list) =
    let select view =
        rules |> List.filter (fun rule -> rule.Registration.View = view)

    let plan view count kindsOf =
        match select view with
        | [] -> emptyDispatch
        | selected -> DispatchPlan(selected, count, kindsOf)

    let projectPlan view = select view |> List.toArray

    {
        Syntax = plan AnalysisView.Syntax KindTable.syntaxCount (fun rule -> List.map int rule.SyntaxKinds)
        Typed = plan AnalysisView.Typed KindTable.typedCount (fun rule -> List.map int rule.TypedKinds)
        Declarations = plan AnalysisView.Declarations KindTable.typedCount (fun rule -> List.map int rule.TypedKinds)
        Project = projectPlan AnalysisView.Project |> Array.filter usesProjectFiles
        SignatureProject = projectPlan AnalysisView.Project |> Array.filter (usesProjectFiles >> not)
        Signature = projectPlan AnalysisView.Signature
        FiltersGenerated =
            rules
            |> List.exists (fun rule -> rule.Metadata.GeneratedCodeAnalysis <> AnalyzerGeneratedCode.all)
    }

let private emptyPlans = createPlans []

type private PlanCache(tcConfig: TcConfig, rules: DispatchRule list) =
    let allPlans = createPlans rules

    let files =
        System.Collections.Concurrent.ConcurrentDictionary<string, struct (Set<string> * FilePlans)>(StringComparer.Ordinal)

    member _.ForFile fileName =
        let warnon =
            if String.IsNullOrEmpty fileName then
                Set.empty
            else
                WarnScopes.WarnonIdsForFile tcConfig.diagnosticsOptions fileName

        match files.TryGetValue fileName with
        | true, struct (cached, plans) when cached = warnon -> plans
        | _ ->
            let active = rules |> List.filter (ruleEnabled tcConfig fileName warnon)

            let plans =
                if active.IsEmpty then emptyPlans
                elif active.Length = rules.Length then allPlans
                else createPlans active

            files[fileName] <- struct (warnon, plans)
            plans

    member this.ForProject fileNames =
        if
            allPlans.Project.Length = 0
            && allPlans.SignatureProject.Length = 0
            && allPlans.Signature.Length = 0
        then
            emptyPlans
        else
            let enabled = HashSet<obj>(HashIdentity.Reference)

            for fileName in "" :: fileNames do
                let plans = this.ForFile fileName

                for action in plans.Project do
                    enabled.Add action.FailureKey |> ignore

                for action in plans.SignatureProject do
                    enabled.Add action.FailureKey |> ignore

                for action in plans.Signature do
                    enabled.Add action.FailureKey |> ignore

            rules
            |> List.filter (fun rule -> enabled.Contains rule.FailureKey)
            |> createPlans

    member _.MayNeedProjectFiles = allPlans.Project.Length > 0
    member _.MayFilterGenerated = allPlans.FiltersGenerated

    member this.NeedsTypedFile(fileName, projectFiles) =
        let plans = this.ForFile fileName

        not plans.Typed.IsEmpty || projectFiles

    member this.NeedsDeclarations fileName =
        not (this.ForFile fileName).Declarations.IsEmpty || allPlans.FiltersGenerated

type private ProjectAnalysis =
    {
        Project: ProjectContext
        Rules: (string * Result<DispatchRule list, string>) list
        Plans: Lazy<PlanCache>
    }

let private analyses =
    System.Runtime.CompilerServices.ConditionalWeakTable<TcConfig, ProjectAnalysis>()

let private createAnalysis tcConfig project =
    let rules = rulesFor tcConfig project

    {
        Project = project
        Rules = rules
        Plans = Lazy<PlanCache>((fun () -> PlanCache(tcConfig, loadedRules tcConfig rules)), LazyThreadSafetyMode.PublicationOnly)
    }

/// Hosts create a new TcConfig when analyzers or additional files change.
let private analysisOf tcConfig =
    analyses.GetValue(tcConfig, fun tcConfig -> createAnalysis tcConfig (projectOf tcConfig additionalText))

let needsTypedFiles (tcConfig: TcConfig) fileName =
    not tcConfig.analyzerPaths.IsEmpty
    && (let plans = (analysisOf tcConfig).Plans.Value
        // Incremental checks may not have parsed a later file whose #warnon enables a project callback.
        plans.NeedsTypedFile(fileName, plans.MayNeedProjectFiles))

let needsDeclarations (tcConfig: TcConfig) fileName =
    not tcConfig.analyzerPaths.IsEmpty
    && (analysisOf tcConfig).Plans.Value.NeedsDeclarations fileName

let needsGeneratedAttributes (tcConfig: TcConfig) =
    not tcConfig.analyzerPaths.IsEmpty
    && (analysisOf tcConfig).Plans.Value.MayFilterGenerated

let private withAnalyzerLogger (tcConfig: TcConfig) =
    UseTransformedDiagnosticsLogger(fun logger -> GetDiagnosticsLoggerFilteringByScopedNowarn(tcConfig.diagnosticsOptions, logger))

let validate (tcConfig: TcConfig) =
    if not tcConfig.analyzerPaths.IsEmpty then
        use _ = withAnalyzerLogger tcConfig

        for path, rules in (analysisOf tcConfig).Rules do
            match rules with
            | Result.Error message -> warning (Error(FSComp.SR.analyzerLoadFailed (path, message), Range.rangeCmdArgs))
            | Ok _ -> ()

let readSource (tcConfig: TcConfig) fileName =
    lazy
        (use stream = FileSystem.OpenFileForReadShim fileName
         use reader = stream.GetReader(tcConfig.inputCodePage, false)
         SourceText.ofString (reader.ReadToEnd()))

let private configuredState
    (tcConfig: TcConfig)
    project
    (file: SourceFile)
    compilation
    ct
    generated
    isGenerated
    (emit: RuleMetadata -> FSharp.Analyzers.Diagnostic -> unit)
    =
    let emit (rule: RuleMetadata) (diagnostic: FSharp.Analyzers.Diagnostic) =
        if
            AnalyzerGeneratedCode.allows GeneratedCodeAnalysisFlags.ReportDiagnostics rule.GeneratedCodeAnalysis
            || not (generated diagnostic.Span)
        then
            emit rule diagnostic

    match tcConfig.diagnosticsOptions.AnalyzerConfig with
    | ValueNone ->
        AnalysisState(project, file, compilation, ct, emit, AnalyzerOptions.Empty, AnalyzerOptions.Empty, (fun _ _ _ -> true), isGenerated)
    | ValueSome config ->
        AnalysisState(
            project,
            file,
            compilation,
            ct,
            emit,
            AnalyzerOptions(config.OptionsForFile file.Path),
            AnalyzerOptions(config.GlobalOptions),
            (fun id enabled fileName -> enabledForFile tcConfig fileName id enabled),
            isGenerated
        )

let private analyze fileCheck (tcConfig: TcConfig) (tcGlobals, tcImports, ccu, ccuSig) (files: AnalyzedFile list) ct =
    if not tcConfig.analyzerPaths.IsEmpty then
        use _ = withAnalyzerLogger tcConfig

        let normalize = fullPath tcConfig.implicitIncludeDir
        let comparer = AnalyzerLoader.pathComparer

        let fileTable =
            Dictionary<string, struct (AnalyzerTree.Source * Lazy<AnalyzerGeneratedCode.FilePolicy>)>(comparer)

        for file in files do
            let source = AnalyzerTree.Source(file.Input.FileName, file.Source)

            let policy =
                lazy AnalyzerGeneratedCode.FilePolicy(tcConfig, file.Input, source, file.Declarations)

            fileTable[normalize file.Input.FileName] <- struct (source, policy)

        let sourceOf path =
            match fileTable.TryGetValue path with
            | true, struct (source, _) -> Some source
            | _ -> None

        let analysis =
            if
                tcConfig.analyzerAdditionalFiles
                |> List.exists (normalize >> fileTable.ContainsKey)
            then
                let readInput path =
                    match sourceOf (normalize path) with
                    | Some source ->
                        {
                            Path = path
                            Text = source.File.SourceText
                            Exists = true
                        }
                    | None -> additionalText path

                createAnalysis tcConfig (projectOf tcConfig readInput)
            else
                analysisOf tcConfig

        let project = analysis.Project
        let emit = emit project sourceOf

        let generated (span: SourceSpan) =
            if String.IsNullOrEmpty span.FileName then
                false
            else
                match fileTable.TryGetValue(normalize span.FileName) with
                | true, struct (source, policy) -> policy.Value.Contains({ span with FileName = source.FileName }, ct)
                | _ -> false

        let plans = analysis.Plans.Value

        let views =
            [
                for file in files do
                    let path = normalize file.Input.FileName
                    let struct (source, policy) = fileTable[path]

                    let typed =
                        lazy
                            (file.Typed.Value
                             |> Option.map (fun file ->
                                 AnalyzerGeneratedProjection.fileView file source (lazy policy.Value.Syntax.Value.Root)))

                    let declarations =
                        lazy
                            (file.Declarations.Value
                             |> Option.map (fun data ->
                                 AnalyzerGeneratedProjection.declarationView data source (lazy policy.Value.Syntax.Value.Root)))

                    yield struct (path, source, policy, typed, declarations, plans.ForFile file.Input.FileName)
            ]

        let signatureData =
            lazy
                (let assembly =
                    lazy FSharpAssemblySignature(tcGlobals, ccu, ccuSig, tcImports, None, ccuSig)

                 let references =
                     lazy
                         [
                             for a in tcImports.GetImportedAssemblies() -> FSharpAssembly(tcGlobals, tcImports, a.FSharpViewOfMetadata)
                         ]

                 {
                     AnalyzerProjection.Assembly = assembly
                     AnalyzerProjection.SourceFiles = [ for file in files -> file.Input.FileName ]
                     AnalyzerProjection.ReferencedAssemblies = references
                 })

        let compilation =
            lazy (AnalyzerGeneratedProjection.signatureView signatureData.Value)

        let fullProject =
            lazy
                (let roots =
                    lazy
                        [
                            for struct (_, _, _, typed, _, _) in views do
                                match typed.Value with
                                | Some view -> yield view.Root :?> IFSharpFile
                                | None -> ()
                        ]

                 let coreLibrary =
                     lazy
                         (tcGlobals.tryFindSysTypeCcuHelper [ "System" ] "Object" false
                          |> Option.map _.AssemblyName)

                 AnalyzerProjectFacts.create
                     project.OutputKind
                     roots
                     signatureData.Value.Assembly.Value
                     signatureData.Value.SourceFiles
                     coreLibrary
                     signatureData.Value.ReferencedAssemblies
                     ct
                 |> AnalyzerGeneratedProjection.projectView)

        for struct (path, source, policy, typed, declarations, filePlans) in views do
            if
                not (
                    filePlans.Syntax.IsEmpty
                    && filePlans.Typed.IsEmpty
                    && filePlans.Declarations.IsEmpty
                )
            then
                let failed = HashSet<obj>(HashIdentity.Reference)

                let emitterOf fileName =
                    if comparer.Equals(fileName, path) then
                        Some source
                    else
                        None

                let isGenerated = lazy policy.Value.IsGeneratedCode.Value

                let state =
                    configuredState tcConfig project source.File compilation ct generated isGenerated (emit emitterOf)

                let generatedFilter = lazy (policy.Value.Classify ct)

                if not filePlans.Syntax.IsEmpty then
                    dispatch filePlans.Syntax state failed generatedFilter (fun wanted visit ->
                        policy.Value.Syntax.Value.Visit(wanted, (fun node -> visit (node :> IAnalysisNode)), cancellationToken = ct))

                if not filePlans.Typed.IsEmpty then
                    typed.Value
                    |> Option.iter (fun view ->
                        dispatch filePlans.Typed state failed generatedFilter (fun wanted visit ->
                            view.Visit(wanted, (fun node -> visit (node :> IAnalysisNode)), cancellationToken = ct)))

                if not filePlans.Declarations.IsEmpty then
                    declarations.Value
                    |> Option.iter (fun view ->
                        dispatch filePlans.Declarations state failed generatedFilter (fun wanted visit ->
                            view.Visit(wanted, (fun node -> visit (node :> IAnalysisNode)), cancellationToken = ct)))

        let projectPlans = plans.ForProject [ for file in files -> file.Input.FileName ]

        if
            projectPlans.Signature.Length > 0
            || not fileCheck
               && (projectPlans.Project.Length > 0 || projectPlans.SignatureProject.Length > 0)
        then
            let state =
                configuredState tcConfig project (SourceFile("", lazy "")) compilation ct generated (lazy false) (emit sourceOf)

            let failed = HashSet<obj>(HashIdentity.Reference)

            if projectPlans.Signature.Length > 0 then
                ct.ThrowIfCancellationRequested()
                invokeRules state failed (compilation.Value :> IAnalysisNode) projectPlans.Signature

            if not fileCheck then
                if projectPlans.SignatureProject.Length > 0 then
                    ct.ThrowIfCancellationRequested()
                    invokeRules state failed (compilation.Value :> IAnalysisNode) projectPlans.SignatureProject

                if projectPlans.Project.Length > 0 then
                    ct.ThrowIfCancellationRequested()
                    invokeRules state failed (fullProject.Value :> IAnalysisNode) projectPlans.Project

let run tcConfig environment files ct =
    analyze false tcConfig environment files ct

let runFile (tcConfig: TcConfig) environment input source implFile ownSignature sink ct =
    if not tcConfig.analyzerPaths.IsEmpty then
        analyze
            true
            tcConfig
            environment
            [
                checkedFile environment input (lazy source) implFile (Some ownSignature) (captured sink)
            ]
            ct

[<Sealed>]
type CompilationAnalysis(tcConfig: TcConfig, tcGlobals, inputs: ParsedInput list) =
    let needsCapture =
        if tcConfig.analyzerPaths.IsEmpty then
            fun _ -> false
        else
            let plans = (analysisOf tcConfig).Plans.Value
            let projectPlans = plans.ForProject [ for input in inputs -> input.FileName ]
            fun fileName -> plans.NeedsTypedFile(fileName, projectPlans.Project.Length > 0)

    let sinks =
        if inputs |> List.exists (fun input -> needsCapture input.FileName) then
            Some(System.Collections.Concurrent.ConcurrentDictionary<string, TcResultsSinkImpl>())
        else
            None

    member _.SinkOf(input: ParsedInput) =
        match sinks with
        | Some sinks when needsCapture input.FileName ->
            TcResultsSink.WithSink(sinks.GetOrAdd(input.FileName, fun _ -> TcResultsSinkImpl tcGlobals))
        | _ -> TcResultsSink.NoSink

    member _.Run(tcImports, tcState: ParseAndCheckInputs.TcState, implFiles: CheckedImplFile list, ct) =
        if not tcConfig.analyzerPaths.IsEmpty then
            let implFiles =
                implFiles
                |> List.map (fun implFile -> implFile.QualifiedNameOfFile.Text, implFile)
                |> dict

            let environment = tcGlobals, tcImports, tcState.Ccu, tcState.CcuSig

            let files =
                [
                    for input in inputs ->
                        checkedFile
                            environment
                            input
                            (readSource tcConfig input.FileName)
                            (match implFiles.TryGetValue input.QualifiedName.Text with
                             | true, implFile -> Some implFile
                             | _ -> None)
                            (tcState.TryGetSignatureForFile input.QualifiedName)
                            (fun () ->
                                match sinks |> Option.map (fun sinks -> sinks.TryGetValue input.FileName) with
                                | Some(true, sink) -> captured sink ()
                                | _ -> Seq.empty, [||])
                ]

            run tcConfig environment files ct
