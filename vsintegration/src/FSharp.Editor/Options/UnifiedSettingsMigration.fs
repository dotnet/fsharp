namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Threading
open System.Threading.Tasks

open Microsoft.Internal.VisualStudio.Services.UnifiedSettings
open Microsoft.VisualStudio.Settings
open Microsoft.VisualStudio.Shell
open Microsoft.VisualStudio.Threading
open Microsoft.VisualStudio.Utilities.UnifiedSettings

open Newtonsoft.Json.Linq

module internal UnifiedSettingsMigration =
    let editorGroups =
        [|
            "intelliSense",
            "IntelliSenseOptions",
            [|
                "ShowAfterCharIsTyped"
                "ShowAfterCharIsDeleted"
                "IncludeSymbolsFromUnopenedNamespacesOrModules"
                "EnterKeySetting"
                "GenerateBodyForOverriddenMethod"
            |]
            "quickInfo", "QuickInfoOptions", [| "DisplayLinks"; "UnderlineStyle"; "DescriptionWidth"; "ShowRemarks" |]
            "codeFixes",
            "CodeFixesOptions",
            [|
                "SimplifyName"
                "AlwaysPlaceOpensAtTopLevel"
                "UnusedOpens"
                "UnusedDeclarations"
                "SuggestNamesForErrors"
                "RemoveParens"
            |]
            "performance",
            "LanguageServicePerformanceOptions",
            [|
                "EnableInMemoryCrossProjectReferences"
                "TransparentCompilerCacheFactor"
                "EnableParallelReferenceResolution"
                "EnableFastFindReferencesAndRename"
                "EnablePartialTypeChecking"
                "KeepAllBackgroundResolutions"
                "KeepAllBackgroundSymbolUses"
                "EnableBackgroundItemKeyStoreAndSemanticClassification"
            |]
            "advanced",
            "AdvancedOptions",
            [|
                "IsBlockStructureEnabled"
                "IsOutliningEnabled"
                "IsInlayTypeHintsEnabled"
                "IsInlayParameterNameHintsEnabled"
                "IsInlayReturnTypeHintsEnabled"
                "IsUseLiveBuffersEnabled"
                "UseTransparentCompiler"
                "TransparentCompilerSnapshotReuse"
                "SendAdditionalTelemetry"
                "SolutionBackgroundAnalysis"
            |]
            "formatting", "FormattingOptions", [| "FormatOnPaste" |]
        |]

    let interactiveSettings =
        [|
            "preferAnyCpuVersion", "FsiPreferAnyCPUVersion"
            "commandLineArgs", "FsiCommandLineArgs"
            "shadowCopy", "FsiShadowCopy"
            "useNetCore", "FsiUseNetCore"
            "debugMode", "FsiDebugMode"
            "preview", "FsiPreview"
        |]

    /// Roslyn keeps one value for all languages under a key of its own, and Visual Studio copies it both ways.
    let sharedSettings =
        [|
            "languages.fsharp.advanced.navigateToSourceLinkAndEmbeddedSources"
            "languages.fsharp.advanced.alwaysUseDefaultSymbolServers"
        |]

    /// A shared value that is customized can come from C#, so it does not say that the user has edited the F# settings.
    let private isOwnSetting moniker =
        not (Array.contains moniker sharedSettings)

    let editorKey name =
        $"TextEditor.FSharp.Microsoft.VisualStudio.FSharp.Editor.{name}"

    let interactiveKey name =
        $"Microsoft.VisualStudio.FSharp.Interactive.FsiPropertyPage.{name}"

    [<Literal>]
    let CompletionKey = "FSharp.UnifiedSettingsMigration.v1.Completed"

    let private enqueue (writer: ISettingsWriter) moniker (value: JToken) =
        let options = SettingWriteOptions.CustomizeUnconditionally

        let result =
            match value.Type with
            | JTokenType.Boolean -> writer.EnqueueChange(moniker, value.Value<bool>(), options)
            | JTokenType.Integer -> writer.EnqueueChange(moniker, value.Value<int>(), options)
            | JTokenType.String -> writer.EnqueueChange(moniker, value.Value<string>(), options)
            | _ -> invalidOp $"Invalid legacy value for {moniker}."

        if result.Outcome <> SettingChangeOutcome.PendingCommit then
            invalidOp $"Cannot import {moniker}: {result.Outcome}. {result.Message}"

    let importEditor (writer: ISettingsWriter) category (fields: string[]) (json: string) =
        let source =
            JObject.Parse(json, JsonLoadSettings(DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error))

        for field in fields do
            let moniker =
                $"languages.fsharp.{category}.{Char.ToLowerInvariant field[0]}{field.Substring(1)}"

            let value = source.GetValue(field, StringComparison.Ordinal)

            if not (isNull value) then
                if category = "quickInfo" && field = "DescriptionWidth" then
                    let widthMoniker = moniker + "InCharacters"

                    match value.Type with
                    | JTokenType.Null -> enqueue writer moniker (JValue(false))
                    | JTokenType.Object when value["Case"].Value<string>() = "Some" ->
                        let values = value["Fields"] :?> JArray

                        if
                            values.Count <> 1
                            || values[0].Type <> JTokenType.Integer
                            || values[0].Value<int>() < 20
                        then
                            invalidOp "Invalid legacy F# description width."

                        enqueue writer widthMoniker values[0]
                        enqueue writer moniker (JValue(true))
                    | _ -> invalidOp "Invalid legacy F# description width."
                else
                    let value =
                        if value.Type = JTokenType.Object then
                            value["Case"]
                        else
                            value

                    enqueue writer moniker value

    type ImportSession
        (
            manager: Microsoft.VisualStudio.Utilities.UnifiedSettings.ISettingsManager,
            tryRead: string -> obj voption,
            saveCompleted: unit -> Task,
            hasNativeCustomizations: unit -> bool,
            logError: exn -> unit
        ) =
        let eventSource = Guid.NewGuid()
        let mutable nativeRevision = 0
        let mutable importedRevision = 0
        let mutable importedBeforeSync = false

        let subscription =
            manager
                .GetReader()
                .SubscribeToChanges(
                    (fun update ->
                        if
                            update.EventSource <> eventSource
                            && update.ChangedSettingMonikers |> Seq.exists isOwnSetting
                        then
                            Interlocked.Increment(&nativeRevision) |> ignore),
                    "languages.fsharp.*"
                )

        member _.RunAsync(roamingSyncComplete, cancellationToken: CancellationToken) : Task =
            task {
                cancellationToken.ThrowIfCancellationRequested()

                try
                    let revision = Volatile.Read(&nativeRevision)

                    match tryRead CompletionKey with
                    | ValueSome(:? bool as completed) when completed -> ()
                    | _ when
                        (importedBeforeSync && revision <> importedRevision)
                        || (not importedBeforeSync && hasNativeCustomizations ())
                        ->
                        do! saveCompleted ()
                    | _ ->
                        let writer = manager.GetWriter("F# settings migration", eventSource)
                        let mutable hasLegacyValues = false

                        for category, legacyType, fields in editorGroups do
                            match tryRead (editorKey legacyType) with
                            | ValueNone -> ()
                            | ValueSome(:? string as json) ->
                                hasLegacyValues <- true
                                importEditor writer category fields json
                            | _ -> invalidOp $"Invalid legacy F# settings record: {legacyType}."

                        for suffix, legacyName in interactiveSettings do
                            match tryRead (interactiveKey legacyName) with
                            | ValueNone -> ()
                            | ValueSome value ->
                                hasLegacyValues <- true
                                enqueue writer $"languages.fsharp.interactive.{suffix}" (JToken.FromObject value)

                        if revision <> Volatile.Read(&nativeRevision) then
                            do! saveCompleted ()
                        elif hasLegacyValues then
                            cancellationToken.ThrowIfCancellationRequested()
                            let result = writer.RequestCommit(SR.UnifiedSettingsMigrationDescription())

                            match result.Outcome with
                            | SettingCommitOutcome.Success
                            | SettingCommitOutcome.NoChangesQueued ->
                                importedRevision <- revision
                                importedBeforeSync <- not roamingSyncComplete

                                if roamingSyncComplete then
                                    do! saveCompleted ()
                            | _ -> invalidOp $"Cannot complete F# settings import: {result.Outcome}. {result.Message}"
                with
                | :? OperationCanceledException as error when cancellationToken.IsCancellationRequested ->
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw()
                | error -> logError error
            }

        interface IDisposable with
            member _.Dispose() = subscription.Dispose()

    #nowarn "57"

    let start
        (joinableTaskFactory: JoinableTaskFactory)
        (manager: Microsoft.VisualStudio.Utilities.UnifiedSettings.ISettingsManager)
        (legacy: ISettingsManager5)
        (metadata: IUnifiedSettingsMetadata)
        (cancellationToken: CancellationToken)
        : IDisposable =
        let legacyBase = legacy :> Microsoft.VisualStudio.Settings.ISettingsManager
        let gate = new SemaphoreSlim(1, 1)

        let logError (error: exn) =
            ActivityLog.LogError("F# Unified Settings migration", error.ToString())

        let tryRead name =
            match legacyBase.TryGetValue<obj>(name) with
            | GetValueResult.Success, value -> ValueSome value
            | GetValueResult.Missing, _ -> ValueNone
            | result, _ -> invalidOp $"Cannot read legacy F# setting {name}: {result}."

        let hasNativeCustomizations () =
            legacyBase.NamesStartingWith("UnifiedSettings.languages.fsharp.").Length > 0
            || metadata.GetMonikersMatchingPattern("languages.fsharp.*")
               |> Seq.exists (fun moniker ->
                   isOwnSetting moniker
                   && metadata.GetProvenance(moniker).Source = SettingValueSource.UserCustomization)

        let migration =
            new ImportSession(
                manager,
                tryRead,
                (fun () -> legacyBase.SetValueAsync(CompletionKey, true, true)),
                hasNativeCustomizations,
                logError
            )

        let run roamingSyncComplete : Task =
            task {
                try
                    do! gate.WaitAsync(cancellationToken)

                    try
                        do! metadata.WaitForRefreshAsync(cancellationToken)

                        do! migration.RunAsync(roamingSyncComplete, cancellationToken)
                    finally
                        gate.Release() |> ignore
                with
                | :? OperationCanceledException when cancellationToken.IsCancellationRequested -> ()
                | error -> logError error
            }

        let mutable handler = Unchecked.defaultof<EventHandler>

        handler <-
            EventHandler(fun _ _ ->
                legacy.RoamingSyncComplete.RemoveHandler handler
                joinableTaskFactory.RunAsync(fun () -> run true) |> ignore)

        legacy.RoamingSyncComplete.AddHandler handler

        // Not awaited: the refresh can wait for a package load on the UI thread,
        // which a synchronous load of the F# package keeps blocked.
        joinableTaskFactory.RunAsync(fun () -> run false) |> ignore

        { new IDisposable with
            member _.Dispose() =
                legacy.RoamingSyncComplete.RemoveHandler handler
                (migration :> IDisposable).Dispose()
        }

    #warnon "57"
