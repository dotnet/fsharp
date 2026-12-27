// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace rec Microsoft.VisualStudio.FSharp.Editor

open System
open System.Collections.Generic
open System.ComponentModel.Design
open System.Runtime.InteropServices
open System.Threading
open System.Threading.Tasks
open System.IO
open System.Collections.Immutable
open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Options
open Microsoft.ServiceHub.Framework
open Microsoft.VisualStudio.Copilot
open FSharp.Compiler
open FSharp.Compiler.CodeAnalysis
open FSharp.NativeInterop
open Microsoft.VisualStudio
open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.LanguageServices
open Microsoft.VisualStudio.LanguageServices.Implementation.LanguageService
open Microsoft.VisualStudio.LanguageServices.Implementation.ProjectSystem
open Microsoft.VisualStudio.Shell
open Microsoft.VisualStudio.Shell.Interop
open Microsoft.VisualStudio.Shell.ServiceBroker
open Microsoft.VisualStudio.Text.Outlining
open Microsoft.CodeAnalysis.ExternalAccess.FSharp
open Microsoft.CodeAnalysis.Host.Mef
open Microsoft.VisualStudio.FSharp.Editor.Telemetry
open CancellableTasks
open FSharp.Compiler.Text
open Microsoft.VisualStudio.Editor

#nowarn "9" // NativePtr.toNativeInt
#nowarn "57" // Experimental stuff

type internal RoamingProfileStorageLocation(keyName: string) =
    inherit OptionStorageLocation()

    member _.GetKeyNameForLanguage(languageName: string) =
        let unsubstitutedKeyName = keyName

        match languageName with
        | null -> unsubstitutedKeyName
        | _ ->
            let substituteLanguageName =
                if languageName = FSharpConstants.FSharpLanguageName then
                    "FSharp"
                else
                    languageName

            unsubstitutedKeyName.Replace("%LANGUAGE%", substituteLanguageName)

[<Composition.Shared>]
[<ExportWorkspaceServiceFactory(typeof<IFSharpWorkspaceService>, ServiceLayer.Default)>]
type internal FSharpWorkspaceServiceFactory
    [<Composition.ImportingConstructor>]
    (editorOptions: EditorOptions, metadataAsSourceService: FSharpMetadataAsSourceService) =

    static do
        FSharp.Compiler.Caches.EvictionProcessor.Error.Add(fun ex ->
            ThreadHelper.JoinableTaskFactory.RunAsync(fun () ->
                task {
                    do! ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync()
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex).Throw()
                })
            |> ignore)

    let tryGetMetadataSnapshot (workspace: VisualStudioWorkspace) (path, timeStamp) =
        try
            let md =
                LanguageServices.FSharpVisualStudioWorkspaceExtensions.GetMetadata(workspace, path, timeStamp)

            let amd = (md :?> AssemblyMetadata)
            let mmd = amd.GetModules().[0]
            let mmr = mmd.GetMetadataReader()

            // "lifetime is timed to Metadata you got from the GetMetadata(...). As long as you hold it strongly, raw
            // memory we got from metadata reader will be alive. Once you are done, just let everything go and
            // let finalizer handle resource rather than calling Dispose from Metadata directly. It is shared metadata.
            // You shouldn't dispose it directly."

            let objToHold = box md

            // We don't expect any ilread WeakByteFile to be created when working in Visual Studio
            // Debug.Assert((FSharp.Compiler.AbstractIL.ILBinaryReader.GetStatistics().weakByteFileCount = 0), "Expected weakByteFileCount to be zero when using F# in Visual Studio. Was there a problem reading a .NET binary?")

            Some(objToHold, NativePtr.toNativeInt mmr.MetadataPointer, mmr.MetadataLength)
        with ex ->
            // We catch all and let the backup routines in the F# compiler find the error
            Assert.Exception(ex)
            None

    let getSource (workspace: Workspace) filename =
        async {
            let! ct = Async.CancellationToken

            match workspace.CurrentSolution.TryGetDocumentFromPath filename with
            | ValueSome document ->
                let! text = document.GetTextAsync(ct) |> Async.AwaitTask
                return Some(text.ToFSharpSourceText())
            | ValueNone -> return None
        }

    let enableParallelReferenceResolution =
        editorOptions.LanguageServicePerformance.EnableParallelReferenceResolution

    let enableLiveBuffers = editorOptions.Advanced.IsUseLiveBuffersEnabled

    let enableInMemoryCrossProjectReferences =
        editorOptions.LanguageServicePerformance.EnableInMemoryCrossProjectReferences

    let enableFastFindReferences =
        editorOptions.LanguageServicePerformance.EnableFastFindReferencesAndRename

    let isInlayParameterNameHintsEnabled =
        editorOptions.Advanced.IsInlayParameterNameHintsEnabled

    let isInlayTypeHintsEnabled = editorOptions.Advanced.IsInlayTypeHintsEnabled

    let isInlayReturnTypeHintsEnabled =
        editorOptions.Advanced.IsInlayReturnTypeHintsEnabled

    let enablePartialTypeChecking =
        editorOptions.LanguageServicePerformance.EnablePartialTypeChecking

    // Default should be false
    let keepAllBackgroundResolutions =
        editorOptions.LanguageServicePerformance.KeepAllBackgroundResolutions

    // Default should be false
    let keepAllBackgroundSymbolUses =
        editorOptions.LanguageServicePerformance.KeepAllBackgroundSymbolUses

    // Default should be true
    let enableBackgroundItemKeyStoreAndSemanticClassification =
        editorOptions.LanguageServicePerformance.EnableBackgroundItemKeyStoreAndSemanticClassification

    let useTransparentCompiler = editorOptions.Advanced.UseTransparentCompiler

    // Default is false here
    let solutionCrawler = editorOptions.Advanced.SolutionBackgroundAnalysis

    let create getSource tryGetMetadataSnapshot =

        use _eventDuration =
            TelemetryReporter.ReportSingleEventWithDuration(
                TelemetryEvents.LanguageServiceStarted,
                [|
                    nameof enableLiveBuffers, enableLiveBuffers
                    nameof enableParallelReferenceResolution, enableParallelReferenceResolution
                    nameof enableInMemoryCrossProjectReferences, enableInMemoryCrossProjectReferences
                    nameof enableFastFindReferences, enableFastFindReferences
                    nameof isInlayParameterNameHintsEnabled, isInlayParameterNameHintsEnabled
                    nameof isInlayTypeHintsEnabled, isInlayTypeHintsEnabled
                    nameof isInlayReturnTypeHintsEnabled, isInlayReturnTypeHintsEnabled
                    nameof enablePartialTypeChecking, enablePartialTypeChecking
                    nameof keepAllBackgroundResolutions, keepAllBackgroundResolutions
                    nameof keepAllBackgroundSymbolUses, keepAllBackgroundSymbolUses
                    nameof enableBackgroundItemKeyStoreAndSemanticClassification, enableBackgroundItemKeyStoreAndSemanticClassification
                    "captureIdentifiersWhenParsing", enableFastFindReferences
                    nameof useTransparentCompiler, useTransparentCompiler
                    nameof solutionCrawler, solutionCrawler
                |],
                TelemetryThrottlingStrategy.NoThrottling
            )

        let checker =
            FSharpChecker.Create(
                projectCacheSize = 5000, // We do not care how big the cache is. VS will actually tell FCS to clear caches, so this is fine.
                keepAllBackgroundResolutions = keepAllBackgroundResolutions,
                legacyReferenceResolver = LegacyMSBuildReferenceResolver.getResolver (),
                tryGetMetadataSnapshot = tryGetMetadataSnapshot,
                keepAllBackgroundSymbolUses = keepAllBackgroundSymbolUses,
                enableBackgroundItemKeyStoreAndSemanticClassification = enableBackgroundItemKeyStoreAndSemanticClassification,
                enablePartialTypeChecking = enablePartialTypeChecking,
                parallelReferenceResolution = enableParallelReferenceResolution,
                captureIdentifiersWhenParsing = enableFastFindReferences,
                documentSource =
                    (if enableLiveBuffers then
                         (DocumentSource.Custom(fun filename ->
                             async {
                                 match! getSource filename with
                                 | Some source -> return Some(source :> ISourceText)
                                 | None -> return None
                             }))
                     else
                         DocumentSource.FileSystem),
                useTransparentCompiler = useTransparentCompiler
            )

        checker

    interface IWorkspaceServiceFactory with

        member _.CreateService(workspaceServices) =
            let workspace = workspaceServices.Workspace
            let getSource = getSource workspace

            let tryGetMetadataSnapshot =
                match workspace with
                | :? VisualStudioWorkspace as workspace -> tryGetMetadataSnapshot workspace
                | _ -> fun _ -> None

            let checker = create getSource tryGetMetadataSnapshot

            if enableLiveBuffers && not useTransparentCompiler then
                workspace.WorkspaceChanged.Add(fun args ->
                    if args.DocumentId <> null then
                        cancellableTask {
                            let document = args.NewSolution.GetDocument(args.DocumentId)

                            let! _, _, _, options = document.GetFSharpCompilationOptionsAsync(nameof (workspace.WorkspaceChanged))

                            do! checker.NotifyFileChanged(document.FilePath, options)
                        }
                        |> CancellableTask.startAsTask CancellationToken.None
                        |> ignore)

            let fileChangeWatcher =
                new FSharpFileChangeWatcher(FSharpFileChangeWatcher.CreateDefaultServiceTask())

            let optionsManager =
                FSharpProjectOptionsManager(checker, workspace, fileChangeWatcher)

            { new IFSharpWorkspaceService with
                member _.Checker = checker
                member _.FSharpProjectOptionsManager = optionsManager
                member _.MetadataAsSource = metadataAsSourceService
            }

[<Sealed>]
type private FSharpSolutionEvents(projectManager: FSharpProjectOptionsManager, metadataAsSource: FSharpMetadataAsSourceService) =

    interface IVsSolutionEvents with

        member _.OnAfterCloseSolution(_) =
            projectManager.Checker.ClearLanguageServiceRootCachesAndCollectAndFinalizeAllTransients()
            metadataAsSource.ClearGeneratedFiles()
            projectManager.ClearAllCaches()
            VSConstants.S_OK

        member _.OnAfterLoadProject(_, _) = VSConstants.E_NOTIMPL

        member _.OnAfterOpenProject(_, _) = VSConstants.E_NOTIMPL

        member _.OnAfterOpenSolution(_, _) = VSConstants.E_NOTIMPL

        member _.OnBeforeCloseProject(_, _) = VSConstants.E_NOTIMPL

        member _.OnBeforeCloseSolution(_) = VSConstants.E_NOTIMPL

        member _.OnBeforeUnloadProject(_, _) = VSConstants.E_NOTIMPL

        member _.OnQueryCloseProject(_, _, _) = VSConstants.E_NOTIMPL

        member _.OnQueryCloseSolution(_, _) = VSConstants.E_NOTIMPL

        member _.OnQueryUnloadProject(_, _) = VSConstants.E_NOTIMPL

[<ExportWorkspaceServiceFactory(typeof<EditorOptions>, ServiceLayer.Default)>]
type internal FSharpSettingsFactory [<Composition.ImportingConstructor>] (settings: EditorOptions) =
    interface Host.Mef.IWorkspaceServiceFactory with
        member _.CreateService(_) = upcast settings

// Without AllowsBackgroundLoading the shell ignores the background ProvideAutoLoad below.
[<PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)>]
[<Guid(FSharpConstants.packageGuidString)>]
[<ProvideSettingsManifest(PackageRelativeManifestFile = "fsharpSettings.registration.json")>]
[<ProvideService(typeof<FSharpSettingsProvider>, IsAsyncQueryable = true)>]
[<ProvideKeyBindingTable("{dee22b65-9761-4a26-8fb2-759b971d6dfc}", 6001s)>] // <-- resource ID for localised name

[<ProvideToolWindow(typeof<FSharp.Interactive.FsiToolWindow>,
                    Orientation = ToolWindowOrientation.Bottom,
                    Style = VsDockStyle.Tabbed,
                    PositionX = 0,
                    PositionY = 0,
                    Width = 360,
                    Height = 120,
                    Window = "34E76E81-EE4A-11D0-AE2E-00A0C90FFFC3")
// The following should place the ToolWindow with the OutputWindow by default.
>]
[<ProvideFSharpVersionRegistration(FSharpConstants.projectPackageGuidString, "Microsoft Visual F#")>]
// 64 represents a hex number. It needs to be greater than 37 so the TextMate editor will not be chosen as higher priority.
[<ProvideEditorExtension(typeof<FSharpEditorFactory>, ".fs", 64)>]
[<ProvideEditorExtension(typeof<FSharpEditorFactory>, ".fsi", 64)>]
[<ProvideEditorExtension(typeof<FSharpEditorFactory>, ".fsscript", 64)>]
[<ProvideEditorExtension(typeof<FSharpEditorFactory>, ".fsx", 64)>]
[<ProvideEditorFactory(typeof<FSharpEditorFactory>, 101s, CommonPhysicalViewAttributes = Constants.FSharpEditorFactoryPhysicalViewAttributes)>]
[<ProvideLanguageExtension(typeof<FSharpLanguageService>, ".fs")>]
[<ProvideLanguageExtension(typeof<FSharpLanguageService>, ".fsi")>]
[<ProvideLanguageExtension(typeof<FSharpLanguageService>, ".fsx")>]
[<ProvideLanguageExtension(typeof<FSharpLanguageService>, ".fsscript")>]
[<ProvideBraceCompletion(FSharpConstants.FSharpLanguageName)>]
// Load the package as soon as a solution contains an F# project, so Object Browser and Class View
// list F# projects even when only C# files have been opened.
[<ProvideUIContextRule(Guids.solutionHasFSharpProjectIdString,
                       name = "F# project in solution",
                       expression = "FSharpProject",
                       termNames = [| "FSharpProject" |],
                       termValues = [| "SolutionHasProjectCapability:FSharp" |])>]
[<ProvideAutoLoad(Guids.solutionHasFSharpProjectIdString, PackageAutoLoadFlags.BackgroundLoad)>]
[<ProvideLanguageService(languageService = typeof<FSharpLanguageService>,
                         strLanguageName = FSharpConstants.FSharpLanguageName,
                         languageResourceID = 100,
                         MatchBraces = true,
                         MatchBracesAtCaret = true,
                         ShowCompletion = true,
                         ShowMatchingBrace = true,
                         ShowSmartIndent = true,
                         EnableAsyncCompletion = true,
                         QuickInfo = true,
                         DefaultToInsertSpaces = true,
                         CodeSense = true,
                         DefaultToNonHotURLs = true,
                         RequestStockColors = true,
                         EnableCommenting = true,
                         CodeSenseDelay = 100,
                         ShowDropDownOptions = true)>]
type internal FSharpPackage() as this =
    inherit AbstractPackage<FSharpPackage, FSharpLanguageService>()

    let mutable vfsiToolWindow = Unchecked.defaultof<FSharp.Interactive.FsiToolWindow>

    let GetToolWindowAsITestVFSI () =
        if vfsiToolWindow = Unchecked.defaultof<_> then
            vfsiToolWindow <- this.FindToolWindow(typeof<FSharp.Interactive.FsiToolWindow>, 0, true) :?> FSharp.Interactive.FsiToolWindow

        vfsiToolWindow :> FSharp.Interactive.ITestVFSI

    let mutable solutionEventsOpt = None

    let mutable objectBrowserLibrary = ValueNone
    let mutable objectBrowserCookie = 0u

    let loadedSiblingLanguages = HashSet<string>(StringComparer.Ordinal)
    let mutable siblingLoadSubscription: IDisposable voption = ValueNone

    let mutable settingsLifetime = None

    let initializeSettings =
        lazy
            (task {
                let! native = this.GetServiceAsync(typeof<Microsoft.Internal.VisualStudio.Shell.Interop.SVsUnifiedSettingsManager>)

                let native =
                    native :?> Microsoft.VisualStudio.Utilities.UnifiedSettings.ISettingsManager

                let! legacy = this.GetServiceAsync(typeof<Microsoft.Internal.VisualStudio.Shell.Interop.SVsSettingsPersistenceManager>)
                let! metadata = this.GetServiceAsync(typeof<Microsoft.Internal.VisualStudio.Shell.Interop.SVsUnifiedSettingsMetadata>)

                let migration =
                    UnifiedSettingsMigration.start
                        this.JoinableTaskFactory
                        native
                        (legacy :?> Microsoft.VisualStudio.Settings.ISettingsManager5)
                        (metadata :?> Microsoft.Internal.VisualStudio.Services.UnifiedSettings.IUnifiedSettingsMetadata)
                        this.DisposalToken

                try
                    let interactive = UnifiedSettings.subscribeToInteractive (native.GetReader())

                    settingsLifetime <-
                        Some
                            { new IDisposable with
                                member _.Dispose() =
                                    interactive.Dispose()
                                    migration.Dispose()
                            }
                with error ->
                    migration.Dispose()
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw()
            })

    // FSI-LINKAGE-POINT: unsited init
    do FSharp.Interactive.Hooks.fsiConsoleWindowPackageCtorUnsited (this :> Package)

    do
        this.AddService(
            typeof<FSharpSettingsProvider>,
            AsyncServiceCreatorCallback(fun _ cancellationToken _ ->
                cancellationToken.ThrowIfCancellationRequested()

                Task.FromResult<obj>(
                    new FSharpSettingsProvider(
                        (fun () -> FSharp.Interactive.FSharpCompilerSettings.UseNetSdkCompiler),
                        (fun value -> FSharp.Interactive.FSharpCompilerSettings.UseNetSdkCompiler <- value),
                        (fun error -> ActivityLog.LogError("F# Unified Settings", error.ToString()))
                    )
                )),
            true
        )

#if DEBUG
    let flushTelemetry = DebugHelpers.FSharpServiceTelemetry.otelExport ()
#endif

    override this.Dispose(disposing: bool) =
        if disposing then
            settingsLifetime |> Option.iter _.Dispose()
#if DEBUG
            flushTelemetry ()
#endif
        base.Dispose(disposing: bool)

    override this.RegisterInitializeAsyncWork(packageRegistrationTasks: PackageLoadTasks) : unit =
        base.RegisterInitializeAsyncWork(packageRegistrationTasks)

        packageRegistrationTasks.AddTask(
            true,
            (fun _tasks cancellationToken ->
                foregroundCancellableTask {
                    do! initializeSettings.Value
                    let exportProvider = this.ComponentModel.DefaultExportProvider

                    let theme = exportProvider.GetExport<ISetThemeColors>().Value
                    theme.SetColors()

                    let! commandService = this.GetServiceAsync(typeof<IMenuCommandService>)
                    let commandService = commandService :?> OleMenuCommandService

                    let interactiveWindow =
                        exportProvider.GetExport<FSharp.Interactive.FSharpVsInteractiveWindowProvider>()

                    let openInteractiveWindow sender args =
                        if FSharp.Interactive.Session.SessionsProperties.fsiUseInteractiveWindow then
                            interactiveWindow.Value.Open(0, focus = true) |> ignore
                        else
                            FSharp.Interactive.Hooks.ShowToolWindow (this :> Package) sender args

                    commandService.AddCommand(
                        MenuCommand(
                            EventHandler openInteractiveWindow,
                            CommandID(FSharp.Interactive.Guids.guidFsiPackageCmdSet, int FSharp.Interactive.Guids.cmdIDLaunchFsiToolWindow)
                        )
                    )
                }
                |> CancellableTask.startAsTask cancellationToken)
        )

        packageRegistrationTasks.AddTask(
            false,
            (fun _tasks cancellationToken ->
                cancellableTask {
                    do! initializeSettings.Value
                    let exportProvider = this.ComponentModel.DefaultExportProvider

                    let workspace = exportProvider.GetExportedValue<VisualStudioWorkspace>()

                    let fsharpWorkspaceService =
                        workspace.Services.GetService<IFSharpWorkspaceService>()

                    let optionsManager = fsharpWorkspaceService.FSharpProjectOptionsManager

                    let metadataAsSource = fsharpWorkspaceService.MetadataAsSource

                    let! solution = this.GetServiceAsync(typeof<SVsSolution>)
                    let solution = solution :?> IVsSolution

                    let solutionEvents = FSharpSolutionEvents(optionsManager, metadataAsSource)

                    let! rdt = this.GetServiceAsync(typeof<SVsRunningDocumentTable>)
                    let rdt = rdt :?> IVsRunningDocumentTable

                    solutionEventsOpt <- Some(solutionEvents)
                    solution.AdviseSolutionEvents(solutionEvents) |> ignore

                    let projectContextFactory =
                        this.ComponentModel.GetService<FSharpWorkspaceProjectContextFactory>()

                    let _ =
                        this.ComponentModel.DefaultExportProvider.GetExport<HackCpsCommandLineChanges>()

                    let miscFilesWorkspace =
                        this.ComponentModel.GetService<MiscellaneousFilesWorkspace>()

                    do
                        SingleFileWorkspaceMap(FSharpMiscellaneousFileService(workspace, miscFilesWorkspace, projectContextFactory), rdt)
                        |> ignore

                    do
                        LegacyProjectWorkspaceMap(solution, optionsManager, projectContextFactory)
                        |> ignore

                    let globalOptions = exportProvider.GetExport<FSharpGlobalOptions>().Value

                    let solutionAnalysis =
                        workspace.Services.GetService<EditorOptions>().Advanced.SolutionBackgroundAnalysis

                    globalOptions.SetBackgroundAnalysisScope(openFilesOnly = not solutionAnalysis)

                    globalOptions.BlockForCompletionItems <- false

                }
                |> CancellableTask.startAsTask cancellationToken)
        )

#if DEBUG
    override this.RegisterOnAfterPackageLoadedAsyncWork(afterPackageLoadedTasks: PackageLoadTasks) =
        // The base schedules LoadComponentsInBackgroundAfterSolutionFullyLoadedAsync, which registers Copilot and
        // calls RegisterObjectBrowserLibraryManager; without it Debug builds would silently have no Object Browser.
        base.RegisterOnAfterPackageLoadedAsyncWork(afterPackageLoadedTasks)

        afterPackageLoadedTasks.AddTask(
            false,
            fun _ _ ->
                task {
                    DebugHelpers.FSharpServiceTelemetry.periodicallyDisplayMetrics
                    |> CancellableTask.start this.DisposalToken
                    |> ignore
                }
        )
#endif

    member private this.RegisterCopilotContextProviderAsync(cancellationToken: CancellationToken) : Task =
        task {
            try
                // Copilot's registration part blocks on the main thread while MEF constructs it, so a background
                // request deadlocks against the Git provider's request for it on the main thread at solution open.
                do! this.JoinableTaskFactory.SwitchToMainThreadAsync(alwaysYield = true, cancellationToken = cancellationToken)

                let! container = this.GetServiceAsync(typeof<SVsBrokeredServiceContainer>)

                match container with
                | :? IBrokeredServiceContainer as container ->
                    // The Interactions service also serves ICopilotRegistrationService.
                    let! registration =
                        container
                            .GetFullAccessServiceBroker()
                            .GetProxyAsync<ICopilotRegistrationService>(CopilotDescriptors.InteractionService, cancellationToken)

                    use registration = registration

                    match registration with
                    | null -> ()
                    | registration ->
                        let moniker =
                            ServiceMoniker(
                                FSharpConstants.copilotSymbolProviderName,
                                Version CopilotDescriptors.CurrentContextProviderVersion
                            )

                        do! registration.RegisterContextProviderAsync(moniker, cancellationToken)
                | _ -> ()
            with ex when not (ex :? OperationCanceledException) ->
                DebugHelpers.FSharpOutputPane.logExceptionWithContext (ex, "Registering the Copilot context provider")
        }

    override this.LoadComponentsInBackgroundAfterSolutionFullyLoadedAsync(cancellationToken) : Task =
        let baseComponents =
            base.LoadComponentsInBackgroundAfterSolutionFullyLoadedAsync(cancellationToken)

        task {
            do! baseComponents
            do! this.RegisterCopilotContextProviderAsync(cancellationToken)
        }

    /// The other managed languages register their Object Browser libraries when their packages
    /// load, which normally takes opening one of their files. Nudge those packages awake for the
    /// languages present in the solution, so a browse from an F# session lists C#/VB projects too.
    /// Must be called on the main thread.
    member private this.LoadSiblingLanguagePackages(workspace: VisualStudioWorkspace) =
        match this.GetService(typeof<SVsShell>) with
        | :? IVsShell as shell ->
            let loadIfPresent (language: string) (packageIdString: string) =
                if
                    not (loadedSiblingLanguages.Contains language)
                    && workspace.CurrentSolution.Projects
                       |> Seq.exists (fun project -> project.Language = language)
                then
                    let mutable packageGuid = Guid packageIdString
                    let mutable package = Unchecked.defaultof<IVsPackage>

                    if ErrorHandler.Succeeded(shell.LoadPackage(&packageGuid, &package)) then
                        loadedSiblingLanguages.Add language |> ignore

            loadIfPresent LanguageNames.CSharp Guids.roslynCSharpPackageIdString
            loadIfPresent LanguageNames.VisualBasic Guids.roslynVisualBasicPackageIdString
        | _ -> ()

    /// Object Browser and Class View. The base package calls these on the main thread after load,
    /// and skips them in command line mode.
    override this.RegisterObjectBrowserLibraryManager() =
        match this.GetService(typeof<SVsObjectManager>) with
        | :? IVsObjectManager2 as objectManager ->
            let workspace =
                this.ComponentModel.DefaultExportProvider.GetExportedValue<VisualStudioWorkspace>()

            let library = new FSharpObjectBrowserLibrary(workspace, Guids.fsharpLibraryId)
            let mutable cookie = 0u

            if ErrorHandler.Succeeded(objectManager.RegisterSimpleLibrary(library, &cookie)) then
                objectBrowserLibrary <- ValueSome library
                objectBrowserCookie <- cookie
            else
                (library :> IDisposable).Dispose()

            this.LoadSiblingLanguagePackages workspace

            // This package can auto-load before the solution's C#/VB projects reach the workspace;
            // catch the ones that arrive later.
            siblingLoadSubscription <-
                ValueSome(
                    workspace.WorkspaceChanged.Subscribe(fun args ->
                        match args.Kind with
                        | WorkspaceChangeKind.SolutionAdded
                        | WorkspaceChangeKind.ProjectAdded ->
                            ThreadHelper.JoinableTaskFactory.RunAsync(fun () ->
                                task {
                                    do! ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync()
                                    this.LoadSiblingLanguagePackages workspace
                                }
                                :> Task)
                            |> ignore
                        | _ -> ())
                )
        | _ -> ()

    override this.UnregisterObjectBrowserLibraryManager() =
        match siblingLoadSubscription with
        | ValueSome subscription -> subscription.Dispose()
        | ValueNone -> ()

        siblingLoadSubscription <- ValueNone

        if objectBrowserCookie <> 0u then
            match this.GetService(typeof<SVsObjectManager>) with
            | :? IVsObjectManager2 as objectManager -> objectManager.UnregisterLibrary objectBrowserCookie |> ignore
            | _ -> ()

        match objectBrowserLibrary with
        | ValueSome library -> (library :> IDisposable).Dispose()
        | ValueNone -> ()

        objectBrowserLibrary <- ValueNone
        objectBrowserCookie <- 0u

    override _.RoslynLanguageName = FSharpConstants.FSharpLanguageName
    (*override this.CreateWorkspace() = this.ComponentModel.GetService<VisualStudioWorkspaceImpl>() *)
    override this.CreateLanguageService() = FSharpLanguageService(this)

    override this.CreateEditorFactories() =
        seq { yield FSharpEditorFactory(this) :> IVsEditorFactory }

    override _.RegisterMiscellaneousFilesWorkspaceInformation(miscFilesWorkspace) =
        miscFilesWorkspace.RegisterLanguage(Guid(FSharpConstants.languageServiceGuidString), FSharpConstants.FSharpLanguageName, ".fsx")

    interface FSharp.Interactive.ITestVFSI with
        member _.SendTextInteraction(s: string) =
            GetToolWindowAsITestVFSI().SendTextInteraction(s)

        member _.GetMostRecentLines(n: int) : string[] =
            GetToolWindowAsITestVFSI().GetMostRecentLines(n)

[<Guid(FSharpConstants.languageServiceGuidString)>]
type internal FSharpLanguageService(package: FSharpPackage) =
    inherit AbstractLanguageService<FSharpPackage, FSharpLanguageService>(package)

    override _.ContentTypeName = FSharpConstants.FSharpContentTypeName
    override _.LanguageName = FSharpConstants.FSharpLanguageName
    override _.RoslynLanguageName = FSharpConstants.FSharpLanguageName

    override _.LanguageServiceId = new Guid(FSharpConstants.languageServiceGuidString)
    override _.DebuggerLanguageId = CompilerEnvironment.GetDebuggerLanguageID()

    override _.CreateContext(_, _, _, _, _) = raise (NotImplementedException())

    override this.SetupNewTextView(textView) =
        base.SetupNewTextView(textView)

        // Toggles outlining (or code folding) based on settings
        let outliningManagerService =
            this.Package.ComponentModel.GetService<IOutliningManagerService>()

        let wpfTextView =
            this.Package.ComponentModel.GetService<IVsEditorAdaptersFactoryService>().GetWpfTextView(textView)

        let outliningManager = outliningManagerService.GetOutliningManager(wpfTextView)

        if not (isNull outliningManager) then
            let settings = this.Workspace.Value.Services.GetService<EditorOptions>()
            outliningManager.Enabled <- settings.Advanced.IsOutliningEnabled

[<Composition.Shared>]
[<ComponentModel.Composition.Export(typeof<HackCpsCommandLineChanges>)>]
type internal HackCpsCommandLineChanges
    [<ComponentModel.Composition.ImportingConstructor>]
    ([<ComponentModel.Composition.Import(typeof<VisualStudioWorkspace>)>] workspace: VisualStudioWorkspace) =

    static let projectDisplayNameOf projectFileName =
        if String.IsNullOrWhiteSpace projectFileName then
            projectFileName
        else
            Path.GetFileNameWithoutExtension projectFileName

    /// This handles commandline change notifications from the Dotnet Project-system
    /// Prior to VS 15.7 path contained path to project file, post 15.7 contains target binpath
    /// binpath is more accurate because a project file can have multiple in memory projects based on configuration
    [<ComponentModel.Composition.Export>]
    member _.HandleCommandLineChanges
        (
            path: string,
            sources: ImmutableArray<CommandLineSourceFile>,
            references: ImmutableArray<CommandLineReference>,
            options: ImmutableArray<string>
        ) =
        use _logBlock =
            Logger.LogBlock(LogEditorFunctionId.LanguageService_HandleCommandLineArgs)

        let projectId =
            match
                Microsoft.CodeAnalysis.ExternalAccess.FSharp.LanguageServices.FSharpVisualStudioWorkspaceExtensions.TryGetProjectIdByBinPath(
                    workspace,
                    path
                )
            with
            | true, projectId -> projectId
            | false, _ ->
                LanguageServices.FSharpVisualStudioWorkspaceExtensions.GetOrCreateProjectIdForPath(
                    workspace,
                    path,
                    projectDisplayNameOf path
                )

        let path =
            Microsoft.CodeAnalysis.ExternalAccess.FSharp.LanguageServices.FSharpVisualStudioWorkspaceExtensions.GetProjectFilePath(
                workspace,
                projectId
            )

        let getFullPath p =
            let p' =
                if Path.IsPathRooted(p) || path = null then
                    p
                else
                    Path.Combine(Path.GetDirectoryName(path), p)

            Path.GetFullPathSafe(p')

        let sourcePaths = sources |> Seq.map (fun s -> getFullPath s.Path) |> Seq.toArray

        // Due to an issue in project system, when we close and reopen solution, it sends the CommandLineChanges twice for every project.
        // First time it sends a correct path, sources, references and options.
        // Second time it sends a correct path, empty sources, empty references and empty options, and we rewrite our cache, and fail to colourize the document later.
        // As a workaround, until we have a fix from PS or will move to Roslyn as a source of truth, we will not overwrite the cache in case of empty lists.

        if not (sources.IsEmpty && references.IsEmpty && options.IsEmpty) then
            let workspaceService =
                workspace.Services.GetRequiredService<IFSharpWorkspaceService>()

            workspaceService.FSharpProjectOptionsManager.SetCommandLineOptions(projectId, sourcePaths, options)
