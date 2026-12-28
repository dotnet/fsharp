namespace FSharp.Editor.Tests

open System
open System.Collections.Generic
open System.IO
open System.Reflection
open System.Reflection.Metadata
open System.Reflection.PortableExecutable
open System.Resources
open System.Threading
open System.Threading.Tasks

open Microsoft.Internal.VisualStudio.Services.UnifiedSettings
open Microsoft.VisualStudio
open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.FSharp.Interactive
open Microsoft.VisualStudio.OLE.Interop
open Microsoft.VisualStudio.Settings
open Microsoft.VisualStudio.Threading
open Microsoft.VisualStudio.Utilities.UnifiedSettings

open Newtonsoft.Json
open Newtonsoft.Json.Linq
open Xunit

module UnifiedSettingsTests =
    let private editorRecords =
        [|
            "intelliSense", box IntelliSenseOptions.Default
            "quickInfo", box QuickInfoOptions.Default
            "codeFixes", box CodeFixesOptions.Default
            "performance", box LanguageServicePerformanceOptions.Default
            "advanced", box AdvancedOptions.Default
            "formatting", box FormattingOptions.Default
        |]

    let private manifest () =
        JObject.Parse(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fsharpSettings.registration.json")),
            JsonLoadSettings(DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error)
        )

    let private registrations () =
        (manifest ()).["properties"] :?> JObject

    let private localizedString (resource: string) =
        let separator = resource.IndexOf(";", StringComparison.Ordinal)
        let colon = resource.IndexOf(":", StringComparison.Ordinal)

        let assembly =
            match resource.Substring(separator + 1) with
            | "FSharp.Editor.dll" -> typeof<EditorOptions>.Assembly
            | "{871d2a70-12a2-4e42-9440-425dd92a4116}" -> typeof<EditorOptions>.Assembly
            | "FSharp.VS.FSI.dll" -> typeof<FSharpCompilerSettings>.Assembly
            | "FSharp.UIResources.dll" -> Assembly.Load("FSharp.UIResources")
            | name -> invalidOp $"Unexpected settings resource assembly: {name}."

        let manager = ResourceManager(resource.Substring(1, colon - 1), assembly)
        manager.GetString(resource.Substring(colon + 1, separator - colon - 1))

    let private editorSettings () =
        [|
            for category, defaults in editorRecords do
                for property in defaults.GetType().GetProperties(BindingFlags.Instance ||| BindingFlags.Public) do
                    let name = property.Name
                    yield $"languages.fsharp.{category}.{Char.ToLowerInvariant name[0]}{name.Substring(1)}", defaults, property
        |]

    type private NativeHost(?onRead: string -> obj -> unit) =
        let definitions = registrations ()
        let defaults = Dictionary<string, obj>(StringComparer.Ordinal)
        let values = Dictionary<string, obj>(StringComparer.Ordinal)
        let subscriptions = ResizeArray<Action<SettingsUpdate> * string[]>()
        let onRead = defaultArg onRead (fun _ _ -> ())
        let mutable reads = 0
        let mutable commits = 0
        let mutable commitOutcome = SettingCommitOutcome.Success
        let mutable rejectChanges = false

        do
            for property in definitions.Properties() do
                let setting = property.Value

                match setting["type"].Value<string>() with
                | "boolean" -> defaults.Add(property.Name, box (setting["default"].Value<bool>()))
                | "integer" -> defaults.Add(property.Name, box (setting["default"].Value<int>()))
                | "string" -> defaults.Add(property.Name, box (setting["default"].Value<string>()))
                | _ -> ()

        let get name =
            reads <- reads + 1

            let value =
                match values.TryGetValue name with
                | true, value -> value
                | _ -> defaults[name]

            onRead name value
            value

        let notify eventSource (names: seq<string>) =
            let update =
                SettingsUpdate(eventSource, HashSet<string>(names, StringComparer.Ordinal))

            for callback, patterns in subscriptions.ToArray() do
                if
                    patterns
                    |> Array.exists (fun pattern ->
                        update.ChangedSettingMonikers
                        |> Seq.exists (fun name ->
                            if pattern.EndsWith("*", StringComparison.Ordinal) then
                                name.StartsWith(pattern.TrimEnd('*'), StringComparison.Ordinal)
                            else
                                name = pattern))
                then
                    callback.Invoke update

        let writer eventSource =
            let pending = Dictionary<string, obj>(StringComparer.Ordinal)

            let enqueue name (value: obj) =
                let setting = definitions[name]
                let token = JToken.FromObject value

                let validType =
                    match setting["type"].Value<string>() with
                    | "boolean" -> value :? bool
                    | "integer" -> value :? int
                    | "string" -> value :? string
                    | _ -> false

                let valid =
                    validType
                    && (isNull setting["minimum"]
                        || token.Value<int>() >= setting["minimum"].Value<int>())
                    && (isNull setting["maximum"]
                        || token.Value<int>() <= setting["maximum"].Value<int>())
                    && (isNull setting["enum"]
                        || setting["enum"].Values<string>() |> Seq.contains (string value))

                if rejectChanges then
                    SettingChangeResult(SettingChangeOutcome.Denied, false, "Denied for test")
                elif not valid then
                    SettingChangeResult(SettingChangeOutcome.InvalidValue, false, "Invalid for test")
                else
                    pending[name] <- value
                    SettingChangeResult(SettingChangeOutcome.PendingCommit, true, null)

            let commit () =
                if pending.Count = 0 then
                    SettingCommitResult(SettingCommitOutcome.NoChangesQueued, null)
                elif commitOutcome <> SettingCommitOutcome.Success then
                    SettingCommitResult(commitOutcome, "Commit failed for test")
                else
                    for KeyValue(name, value) in pending do
                        values[name] <- value

                    commits <- commits + 1
                    notify eventSource pending.Keys
                    pending.Clear()
                    SettingCommitResult(SettingCommitOutcome.Success, null)

            { new ISettingsWriter with
                member _.SubscribeToChanges(callback, patterns) =
                    let subscription = callback, patterns
                    subscriptions.Add subscription

                    { new IDisposable with
                        member _.Dispose() =
                            subscriptions.Remove subscription |> ignore
                    }

                member _.GetValueOrThrow<'T>(name) = unbox<'T> (get name)
                member _.GetValueOrThrow(name, _) = get name

                member _.GetValue<'T>(name, _) =
                    SettingRetrieval<'T>(SettingRetrievalOutcome.Success, null, unbox<'T> (get name))

                member _.GetValue(name, _, _) =
                    SettingRetrieval<obj>(SettingRetrievalOutcome.Success, null, get name)

                member _.GetArray<'T>(_, _) : SettingRetrieval<IReadOnlyList<'T>> = invalidOp "Unexpected array read."
                member _.GetArrayOrThrow<'T>(_) : IReadOnlyList<'T> = invalidOp "Unexpected array read."
                member _.EnqueueChange<'T>(name, value: 'T) = enqueue name (box value)
                member _.EnqueueChange<'T>(name, value: 'T, _) = enqueue name (box value)
                member _.EnqueueArrayChange<'T>(_, _: IReadOnlyList<'T>) = invalidOp "Unexpected array write."
                member _.RequestCommit _ = commit ()
                member _.Commit _ = commit ()
            }

        let manager =
            { new ISettingsManager with
                member _.GetReader() = writer Guid.Empty :> ISettingsReader
                member _.GetWriter _ = writer Guid.Empty
                member _.GetWriter(_, eventSource) = writer eventSource
            }

        member _.Manager = manager
        member _.Reader = manager.GetReader()
        member _.Values = values
        member _.ReadCount = reads
        member _.CommitCount = commits
        member _.SubscriptionCount = subscriptions.Count

        member _.CommitOutcome
            with get () = commitOutcome
            and set value = commitOutcome <- value

        member _.RejectChanges
            with get () = rejectChanges
            and set value = rejectChanges <- value

        member _.Set(name, value: obj) =
            values[name] <- value
            notify Guid.Empty [| name |]

        member _.Reset name =
            values.Remove name |> ignore
            notify Guid.Empty [| name |]

    type private ImportFixture() =
        let native = NativeHost()
        let legacy = Dictionary<string, obj>(StringComparer.Ordinal)
        let errors = ResizeArray<exn>()
        let checkpoints = ResizeArray<string>()
        let mutable failCheckpoint = false

        let migration =
            new UnifiedSettingsMigration.ImportSession(
                native.Manager,
                (fun name ->
                    match legacy.TryGetValue name with
                    | true, value -> ValueSome value
                    | _ -> ValueNone),
                (fun () ->
                    if failCheckpoint then
                        Task.FromException(IOException("Checkpoint failed for test"))
                    else
                        legacy[UnifiedSettingsMigration.CompletionKey] <- true
                        checkpoints.Add UnifiedSettingsMigration.CompletionKey
                        Task.CompletedTask),
                (fun () ->
                    native.Values.Count > 0
                    || legacy.Keys
                       |> Seq.exists (fun name -> name.StartsWith("UnifiedSettings.languages.fsharp.", StringComparison.Ordinal))),
                errors.Add
            )

        member _.Native = native
        member _.Legacy = legacy
        member _.Errors = errors
        member _.Checkpoints = checkpoints

        member _.FailCheckpoint
            with get () = failCheckpoint
            and set value = failCheckpoint <- value

        member _.Run(?cancellationToken, ?roamingSyncComplete) =
            migration.RunAsync(defaultArg roamingSyncComplete true, defaultArg cancellationToken CancellationToken.None)

        interface IDisposable with
            member _.Dispose() = (migration :> IDisposable).Dispose()

    let private unexpected () = invalidOp "Unexpected call."

    #nowarn "57"

    let private legacySettings (values: Dictionary<string, obj>) (roamingSyncComplete: Event<EventHandler, EventArgs>) =
        { new ISettingsManager5 with
            [<CLIEvent>]
            member _.RoamingSyncComplete = roamingSyncComplete.Publish

            member _.TryGetValue<'T>(name: string, value: byref<'T>) =
                match values.TryGetValue name with
                | true, stored ->
                    value <- unbox<'T> stored
                    GetValueResult.Success
                | _ -> GetValueResult.Missing

            member _.NamesStartingWith prefix =
                values.Keys
                |> Seq.filter (fun name -> name.StartsWith(prefix, StringComparison.Ordinal))
                |> Seq.toArray

            member _.SetValueAsync(name: string, value: obj, _: bool) =
                values[name] <- value
                Task.CompletedTask

            member _.SetValueAsync(_: string, _: obj, _: bool, _: Nullable<bool>) : Task = unexpected ()

            member _.TryGetValue<'T>(_: string, _: byref<'T>, _: byref<Nullable<bool>>) : GetValueResult = unexpected ()
            member _.TryGetValue<'T>(_: ReadOnlySpan<char>, _: byref<'T>, _: byref<Nullable<bool>>) : GetValueResult = unexpected ()

            member _.GetValueOrDefault<'T>(_: string, _: 'T) : 'T = unexpected ()
            member _.GetOrCreateList(_, _) = unexpected ()
            member _.GetSubset _ = unexpected ()
            member _.SetSharedStore _ = unexpected ()
            member _.SetOnlineStore _ = unexpected ()
            member _.StoreUpdateLogger = unexpected ()
            member _.GetRevision _ = unexpected ()
            member _.ChangeSuppressor = unexpected ()
            member _.DownloadOnlineSettings() = unexpected ()
        }

    #warnon "57"

    let private refreshingMetadata (refresh: Task) (customized: string[]) =
        { new IUnifiedSettingsMetadata with
            member _.WaitForRefreshAsync _ = refresh
            member _.GetMonikersMatchingPattern _ = customized
            member _.GetMonikersMatchingPatterns(_: string[]) = unexpected ()
            member _.GetSettingMonikerFromString _ = unexpected ()
            member _.GetValueMonikerFromString _ = unexpected ()
            member _.GetAdditionalSearchKeywords _ = unexpected ()
            member _.GetEnumSettingChoicesAsync(_, _) = unexpected ()

            member _.GetProvenance _ =
                SettingProvenance(SettingValueSource.UserCustomization, "User", true)
        }

    [<Fact>]
    let ``All 42 native settings roam individually and only Compiler is external`` () =
        let settings = registrations ()
        Assert.Equal(45, settings.Count)

        let native =
            settings.Properties()
            |> Seq.filter (fun p ->
                let setting = p.Value

                setting["type"].Value<string>() <> "external"
                && not (Array.contains p.Name UnifiedSettingsMigration.sharedSettings))
            |> Seq.toArray

        Assert.Equal(42, native.Length)

        for property in native do
            let setting = property.Value
            Assert.True(setting.SelectToken("migration.roamingOnly").Value<bool>(), property.Name)
            Assert.False(setting["transientScopesSupported"].Value<bool>())
            Assert.Equal(1, (setting["migration"] :?> JObject).Count)

        let compiler = settings["languages.fsharp.compiler.settings"]
        Assert.Equal("external", compiler["type"].Value<string>())
        Assert.Null(compiler["migration"])
        Assert.Equal(UnifiedSettings.ServiceId, compiler.SelectToken("callback.serviceId").Value<string>())
        Assert.Equal("UseNetSdkCompiler", (Assert.Single((compiler["properties"] :?> JObject).Properties())).Name)

        for category in ((manifest ()).["categories"] :?> JObject).Properties() do
            let category = category.Value
            Assert.Null(category["legacyOptionPageId"])

    [<Fact>]
    let ``The settings shared with C# are kept where Go To Definition reads them`` () =
        let settings = registrations ()
        let keys = ResizeArray()

        PdbSourceDocument.readOptions (fun key ->
            keys.Add key
            true)
        |> ignore

        Assert.Equal(UnifiedSettingsMigration.sharedSettings.Length, keys.Count)

        for name, key in Seq.zip UnifiedSettingsMigration.sharedSettings keys do
            let setting = settings[name]
            Assert.True(setting["default"].Value<bool>())
            Assert.Equal("SettingsManager", setting.SelectToken("migration.pass.input.store").Value<string>())
            Assert.Equal(key, setting.SelectToken("migration.pass.input.path").Value<string>())

    [<Fact>]
    let ``Legacy page groups are ordered and hidden from navigation`` () =
        let categories = (manifest ()).["categories"] :?> JObject

        let pages =
            [|
                "intelliSense", [| "completionLists"; "enterKey" |]
                "quickInfo", [| "navigationLinks"; "formatting" |]
                "codeFixes", [| "fixes" |]
                "performance",
                [|
                    "projectAndCaching"
                    "parallelization"
                    "findReferences"
                    "languageService"
                |]
                "advanced",
                [|
                    "blockStructure"
                    "outlining"
                    "inlayHints"
                    "liveBuffers"
                    "transparentCompiler"
                    "additionalTelemetry"
                    "backgroundAnalysis"
                    "goToDefinition"
                |]
                "interactive", [| "debugging"; "fsiPreview"; "misc" |]
            |]

        Assert.Equal(29, categories.Count)

        for page, groups in pages do
            for order, group in Array.indexed groups do
                let category = categories[$"languages.fsharp.{page}.{group}"]
                Assert.True(category["hideFromNavigation"].Value<bool>())
                Assert.Equal(order, category["order"].Value<int>())

        for property in (registrations ()).Properties() do
            let setting = property.Value

            if not (isNull setting["placements"]) then
                let placement = Assert.Single(setting["placements"].Values<JObject>())
                let category = categories[placement["category"].Value<string>()]
                Assert.True(category["hideFromNavigation"].Value<bool>())
                Assert.Null(setting["enableWhen"])

    [<Fact>]
    let ``Interactive groups and settings retain the legacy window order`` () =
        let settings = registrations ()
        let categories = (manifest ()).["categories"] :?> JObject

        let groups =
            [|
                "debugging", "Debugging", [| "debugMode" |]
                "fsiPreview", "FSI Preview", [| "preview"; "useInteractiveWindow" |]
                "misc", "Misc", [| "commandLineArgs"; "shadowCopy"; "useNetCore"; "preferAnyCpuVersion" |]
            |]

        for group, title, members in groups do
            let categoryName = $"languages.fsharp.interactive.{group}"
            let category = categories[categoryName]
            Assert.Equal(title, localizedString (category["title"].Value<string>()))

            for order, name in Array.indexed members do
                let setting = settings[$"languages.fsharp.interactive.{name}"]
                let placement = Assert.Single(setting["placements"].Values<JObject>())
                Assert.Equal(categoryName, placement["category"].Value<string>())
                Assert.Equal(order, setting["order"].Value<int>())

    [<Theory>]
    [<InlineData("performance.transparentCompilerCacheFactor",
                 "performance.enableInMemoryCrossProjectReferences",
                 "performance.projectAndCaching")>]
    [<InlineData("quickInfo.underlineStyle", "quickInfo.displayLinks", "quickInfo.navigationLinks")>]
    [<InlineData("quickInfo.descriptionWidthInCharacters", "quickInfo.descriptionWidth", "quickInfo.formatting")>]
    let ``Dependent settings follow their parent into the legacy group`` (child: string, parent: string, group: string) =
        let settings = registrations ()
        let child = settings[$"languages.fsharp.{child}"]
        Assert.Equal($"${{config:languages.fsharp.{parent}}} == 'true'", child["enableWhen"].Value<string>())
        Assert.Null(child["placements"])
        let parent = settings[$"languages.fsharp.{parent}"]
        let placement = Assert.Single(parent["placements"].Values<JObject>())
        Assert.Equal($"languages.fsharp.{group}", placement["category"].Value<string>())

    [<Fact>]
    let ``Restart requirements use metadata rather than labels or descriptions`` () =
        let expected =
            [|
                "languages.fsharp.advanced.isUseLiveBuffersEnabled"
                "languages.fsharp.advanced.solutionBackgroundAnalysis"
                "languages.fsharp.advanced.useTransparentCompiler"
                "languages.fsharp.performance.enableParallelReferenceResolution"
            |]

        let actual =
            (registrations ()).Properties()
            |> Seq.filter (fun property ->
                let setting = property.Value

                not (isNull setting["requiresRestart"])
                && setting["requiresRestart"].Value<bool>())
            |> Seq.map _.Name
            |> Seq.sort
            |> Seq.toArray

        Assert.Equal<string>(expected, actual)

        for property in
            (manifest ()).Descendants()
            |> Seq.choose (function
                | :? JProperty as property -> Some property
                | _ -> None) do
            if property.Name = "title" || property.Name = "description" then
                let value = property.Value.Value<string>()

                let text =
                    if value.StartsWith("@", StringComparison.Ordinal) then
                        localizedString value
                    else
                        value

                Assert.Equal(-1, text.IndexOf("restart", StringComparison.OrdinalIgnoreCase))

    [<Fact>]
    let ``Native defaults match the typed editor defaults`` () =
        let host = NativeHost()
        use options = new EditorOptions(host.Reader)
        Assert.Equal(IntelliSenseOptions.Default, options.IntelliSense)
        Assert.Equal(QuickInfoOptions.Default, options.QuickInfo)
        Assert.Equal(CodeFixesOptions.Default, options.CodeFixes)
        Assert.Equal(LanguageServicePerformanceOptions.Default, options.LanguageServicePerformance)
        Assert.Equal(AdvancedOptions.Default, options.Advanced)
        Assert.Equal(FormattingOptions.Default, options.Formatting)
        Assert.Equal(1, host.SubscriptionCount)
        let reads = host.ReadCount
        options.QuickInfo |> ignore
        options.IntelliSense |> ignore
        Assert.Equal(reads, host.ReadCount)

    [<Fact>]
    let ``Native changes and resets update cached records without legacy storage`` () =
        let host = NativeHost()
        use options = new EditorOptions(host.Reader)
        host.Set("languages.fsharp.codeFixes.simplifyName", true)
        host.Set("languages.fsharp.intelliSense.enterKeySetting", "AlwaysNewline")
        host.Set("languages.fsharp.advanced.solutionBackgroundAnalysis", true)
        host.Set("languages.fsharp.performance.transparentCompilerCacheFactor", 123)
        host.Set("languages.fsharp.formatting.formatOnPaste", true)
        Assert.True(options.CodeFixes.SimplifyName)
        Assert.Equal(AlwaysNewline, options.IntelliSense.EnterKeySetting)
        Assert.True(options.Advanced.SolutionBackgroundAnalysis)
        Assert.Equal(123, options.LanguageServicePerformance.TransparentCompilerCacheFactor)
        Assert.True(options.Formatting.FormatOnPaste)
        host.Reset "languages.fsharp.codeFixes.simplifyName"
        Assert.False(options.CodeFixes.SimplifyName)
        (options :> IDisposable).Dispose()
        Assert.Equal(0, host.SubscriptionCount)
        host.Set("languages.fsharp.formatting.formatOnPaste", false)
        Assert.True(options.Formatting.FormatOnPaste)

    [<Theory>]
    [<InlineData(false, false)>]
    [<InlineData(false, true)>]
    [<InlineData(true, false)>]
    [<InlineData(true, true)>]
    let ``Refreshes serialize initialization and concurrent notifications`` (interactive: bool, initializing: bool) =
        let timeout = TimeSpan.FromSeconds 10.
        use firstRead = new ManualResetEventSlim()
        use releaseRead = new ManualResetEventSlim()
        let mutable blockNextRead = 0

        let moniker =
            if interactive then
                "languages.fsharp.interactive.preferAnyCpuVersion"
            else
                "languages.fsharp.intelliSense.showAfterCharIsTyped"

        let host =
            NativeHost(fun name value ->
                if name = moniker && Interlocked.CompareExchange(&blockNextRead, 0, 1) = 1 then
                    Assert.Equal(box true, value)
                    firstRead.Set()
                    Assert.True(releaseRead.Wait timeout, "The first refresh was not released."))

        let original = Session.SessionsProperties.Current
        let mutable subscription = None

        let mutable currentValue =
            fun () -> Session.SessionsProperties.Current.PreferAnyCpuVersion

        let initialize () =
            if interactive then
                UnifiedSettings.subscribeToInteractive host.Reader
            else
                let options = new EditorOptions(host.Reader)
                currentValue <- fun () -> options.IntelliSense.ShowAfterCharIsTyped
                options :> IDisposable

        try
            if not initializing then
                subscription <- Some(initialize ())

            Volatile.Write(&blockNextRead, 1)

            let first =
                Task.Run(
                    Action(fun () ->
                        if initializing then
                            subscription <- Some(initialize ())
                        else
                            host.Set(moniker, true))
                )

            let mutable second = Task.CompletedTask

            try
                Assert.True(firstRead.Wait timeout, "The first refresh did not read the old value.")
                let callbackThread = TaskCompletionSource<Thread>()

                second <-
                    Task.Factory.StartNew(
                        Action(fun () ->
                            callbackThread.SetResult Thread.CurrentThread
                            host.Set(moniker, false)),
                        CancellationToken.None,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default
                    )

                Assert.True(callbackThread.Task.Wait timeout, "The second refresh did not start.")

                Assert.True(
                    SpinWait.SpinUntil(
                        (fun () ->
                            second.IsCompleted
                            || callbackThread.Task.Result.ThreadState.HasFlag ThreadState.WaitSleepJoin),
                        timeout
                    ),
                    "The second refresh neither completed nor waited for the first refresh."
                )
            finally
                releaseRead.Set()
                Assert.True(Task.WaitAll([| first; second |], timeout), "The refreshes did not complete.")

            Assert.False(currentValue (), "The older refresh overwrote the latest setting value.")
        finally
            subscription |> Option.iter _.Dispose()
            Session.SessionsProperties.Update original

    [<Fact>]
    let ``Headless options remain isolated and support typed overrides`` () =
        use first = new EditorOptions()
        use second = new EditorOptions()

        first.With
            { QuickInfoOptions.Default with
                DescriptionWidth = Some 80
            }

        Assert.Equal(Some 80, first.QuickInfo.DescriptionWidth)
        Assert.Equal(None, second.QuickInfo.DescriptionWidth)

    [<Fact>]
    let ``Every editor field reads changes from its own native setting`` () =
        let host = NativeHost()
        use options = new EditorOptions(host.Reader)

        for name, defaults, property in editorSettings () do
            let value = property.GetValue defaults

            if property.PropertyType = typeof<bool> then
                host.Set(name, not (unbox<bool> value))
            elif property.PropertyType = typeof<int> then
                host.Set(name, unbox<int> value + 1)
            elif property.PropertyType = typeof<EnterKeySetting> then
                host.Set(name, "NewlineOnCompleteWord")
            elif property.PropertyType = typeof<QuickInfoUnderlineStyle> then
                host.Set(name, "Dash")
            else
                host.Set(name + "InCharacters", 91)
                host.Set(name, true)

        let actual =
            dict
                [
                    "intelliSense", box options.IntelliSense
                    "quickInfo", box options.QuickInfo
                    "codeFixes", box options.CodeFixes
                    "performance", box options.LanguageServicePerformance
                    "advanced", box options.Advanced
                    "formatting", box options.Formatting
                ]

        for category, defaults in editorRecords do
            for property in defaults.GetType().GetProperties(BindingFlags.Instance ||| BindingFlags.Public) do
                let name =
                    $"languages.fsharp.{category}.{Char.ToLowerInvariant property.Name[0]}{property.Name.Substring(1)}"

                let value = property.GetValue actual[category]

                if property.PropertyType = typeof<int option> then
                    Assert.Equal(box (Some 91), value)
                elif property.PropertyType = typeof<bool> || property.PropertyType = typeof<int> then
                    Assert.Equal(host.Values[name], value)
                else
                    Assert.Equal(host.Values[name], box (string value))

    [<Fact>]
    let ``Description width is a Boolean with a dependent integer and remembers the integer`` () =
        let settings = registrations ()
        let width = settings["languages.fsharp.quickInfo.descriptionWidth"]
        let characters = settings["languages.fsharp.quickInfo.descriptionWidthInCharacters"]
        Assert.Equal("boolean", width["type"].Value<string>())
        Assert.False(width["default"].Value<bool>())
        Assert.Equal("integer", characters["type"].Value<string>())
        Assert.Equal(120, characters["default"].Value<int>())
        Assert.Equal(20, characters["minimum"].Value<int>())
        Assert.Equal(Int32.MaxValue, characters["maximum"].Value<int>())
        Assert.Equal("${config:languages.fsharp.quickInfo.descriptionWidth} == 'true'", characters["enableWhen"].Value<string>())
        let host = NativeHost()
        use options = new EditorOptions(host.Reader)
        host.Set("languages.fsharp.quickInfo.descriptionWidthInCharacters", 140)
        Assert.Equal(None, options.QuickInfo.DescriptionWidth)
        host.Set("languages.fsharp.quickInfo.descriptionWidth", true)
        Assert.Equal(Some 140, options.QuickInfo.DescriptionWidth)
        host.Set("languages.fsharp.quickInfo.descriptionWidth", false)
        Assert.Equal(None, options.QuickInfo.DescriptionWidth)
        host.Set("languages.fsharp.quickInfo.descriptionWidth", true)
        Assert.Equal(Some 140, options.QuickInfo.DescriptionWidth)

    [<Fact>]
    let ``Interactive configuration reads all seven native settings`` () =
        let host = NativeHost()
        let defaults = UnifiedSettings.readInteractive host.Reader
        Assert.True(defaults.PreferAnyCpuVersion)
        Assert.True(defaults.UseNetCore)
        Assert.Equal("--optimize", defaults.CommandLineArgs)
        Assert.True(defaults.ShadowCopy)
        Assert.False(defaults.DebugMode)
        Assert.False(defaults.Preview)
        Assert.False(defaults.UseInteractiveWindow)
        host.Set("languages.fsharp.interactive.preferAnyCpuVersion", false)
        host.Set("languages.fsharp.interactive.useNetCore", false)
        host.Set("languages.fsharp.interactive.commandLineArgs", "--warn:5")
        host.Set("languages.fsharp.interactive.shadowCopy", false)
        host.Set("languages.fsharp.interactive.debugMode", true)
        host.Set("languages.fsharp.interactive.preview", true)
        host.Set("languages.fsharp.interactive.useInteractiveWindow", true)
        let changed = UnifiedSettings.readInteractive host.Reader
        Assert.False(changed.PreferAnyCpuVersion)
        Assert.False(changed.UseNetCore)
        Assert.Equal("--warn:5", changed.CommandLineArgs)
        Assert.False(changed.ShadowCopy)
        Assert.True(changed.DebugMode)
        Assert.True(changed.Preview)
        Assert.True(changed.UseInteractiveWindow)

    [<Theory>]
    [<InlineData(false, false)>]
    [<InlineData(false, true)>]
    [<InlineData(true, false)>]
    [<InlineData(true, true)>]
    let ``Interactive launches use one snapshot despite later settings changes`` (useNetCore: bool, debugMode: bool) =
        let original = Session.SessionsProperties.Current

        try
            let options =
                { Session.InteractiveOptions.Default with
                    UseNetCore = useNetCore
                    PreferAnyCpuVersion = false
                    ShadowCopy = false
                    DebugMode = debugMode
                    Preview = true
                }

            Session.SessionsProperties.Update options
            let snapshot = Session.SessionsProperties.Current

            Session.SessionsProperties.Update
                { options with
                    UseNetCore = not useNetCore
                    PreferAnyCpuVersion = true
                    CommandLineArgs = "--warn:5"
                    ShadowCopy = true
                    DebugMode = not debugMode
                    Preview = false
                }

            let executable = "fsi-test.exe", (if useNetCore then "fsi" else ""), not useNetCore
            let startInfo = Session.fsiStartInfo snapshot executable "snapshot-test" null

            Assert.Contains(" --optimize", startInfo.Arguments)
            Assert.DoesNotContain("--warn:5", startInfo.Arguments)
            Assert.Contains(" --langversion:preview", startInfo.Arguments)

            if useNetCore then
                Assert.StartsWith("fsi ", startInfo.Arguments)
                Assert.DoesNotContain("--shadowcopyreferences", startInfo.Arguments)
            else
                Assert.Contains(" --shadowcopyreferences-", startInfo.Arguments)

            if debugMode then
                Assert.Contains(" --optimize- --debug+", startInfo.Arguments)
            else
                Assert.DoesNotContain(" --optimize-", startInfo.Arguments)
                Assert.DoesNotContain(" --debug+", startInfo.Arguments)
        finally
            Session.SessionsProperties.Update original

    [<Fact>]
    let ``Fresh profiles remain uncustomized and can import data arriving after startup`` () =
        task {
            use fixture = new ImportFixture()
            use options = new EditorOptions(fixture.Native.Reader)
            do! fixture.Run()
            Assert.Empty fixture.Native.Values
            Assert.Empty fixture.Checkpoints
            fixture.Legacy[UnifiedSettingsMigration.editorKey "FormattingOptions"] <- "{\"FormatOnPaste\":true}"
            do! fixture.Run()
            Assert.Equal(box true, fixture.Native.Values["languages.fsharp.formatting.formatOnPaste"])
            Assert.True(options.Formatting.FormatOnPaste)
            Assert.Single(fixture.Checkpoints) |> ignore
            Assert.Empty fixture.Errors
        }

    [<Theory>]
    [<InlineData(false)>]
    [<InlineData(true)>]
    let ``Late roaming joins the startup import before the single completion flag is saved`` interactive =
        task {
            use fixture = new ImportFixture()

            if interactive then
                fixture.Legacy[UnifiedSettingsMigration.interactiveKey "FsiCommandLineArgs"] <- "--warn:5"
            else
                fixture.Legacy[UnifiedSettingsMigration.editorKey "QuickInfoOptions"] <- "{\"ShowRemarks\":false}"

            do! fixture.Run(roamingSyncComplete = false)
            Assert.Single(fixture.Native.Values) |> ignore
            Assert.Empty fixture.Checkpoints

            for KeyValue(name, value) in fixture.Native.Values do
                fixture.Legacy["UnifiedSettings." + name] <- value

            if not interactive then
                fixture.Legacy[UnifiedSettingsMigration.editorKey "QuickInfoOptions"] <- "{\"ShowRemarks\":true}"

            fixture.Legacy[UnifiedSettingsMigration.editorKey "FormattingOptions"] <- "{\"FormatOnPaste\":true}"
            do! fixture.Run(roamingSyncComplete = true)
            Assert.Equal(box true, fixture.Native.Values["languages.fsharp.formatting.formatOnPaste"])

            if interactive then
                Assert.Equal(box "--warn:5", fixture.Native.Values["languages.fsharp.interactive.commandLineArgs"])
            else
                Assert.Equal(box true, fixture.Native.Values["languages.fsharp.quickInfo.showRemarks"])

            Assert.Equal(2, fixture.Native.Values.Count)
            Assert.Equal(UnifiedSettingsMigration.CompletionKey, Assert.Single fixture.Checkpoints)
            Assert.Empty fixture.Errors
        }

    [<Theory>]
    [<InlineData(false)>]
    [<InlineData(true)>]
    let ``Native edits and resets between startup and roaming prevent reimport`` reset =
        task {
            use fixture = new ImportFixture()
            let moniker = "languages.fsharp.quickInfo.showRemarks"
            fixture.Legacy[UnifiedSettingsMigration.editorKey "QuickInfoOptions"] <- "{\"ShowRemarks\":false}"
            do! fixture.Run(roamingSyncComplete = false)
            Assert.Equal(box false, fixture.Native.Values[moniker])
            Assert.Empty fixture.Checkpoints

            if reset then
                fixture.Native.Reset moniker
            else
                fixture.Native.Set(moniker, true)

            fixture.Legacy[UnifiedSettingsMigration.editorKey "FormattingOptions"] <- "{\"FormatOnPaste\":true}"
            do! fixture.Run(roamingSyncComplete = true)
            Assert.Equal(1, fixture.Native.CommitCount)
            Assert.False(fixture.Native.Values.ContainsKey "languages.fsharp.formatting.formatOnPaste")

            if reset then
                Assert.False(fixture.Native.Values.ContainsKey moniker)
            else
                Assert.Equal(box true, fixture.Native.Values[moniker])

            Assert.Equal(UnifiedSettingsMigration.CompletionKey, Assert.Single fixture.Checkpoints)
            Assert.Empty fixture.Errors
        }

    [<Fact>]
    let ``A shared setting that changes between startup and roaming does not prevent reimport`` () =
        task {
            use fixture = new ImportFixture()
            fixture.Legacy[UnifiedSettingsMigration.editorKey "QuickInfoOptions"] <- "{\"ShowRemarks\":false}"
            do! fixture.Run(roamingSyncComplete = false)

            for name in UnifiedSettingsMigration.sharedSettings do
                fixture.Native.Set(name, false)

            fixture.Legacy[UnifiedSettingsMigration.editorKey "FormattingOptions"] <- "{\"FormatOnPaste\":true}"
            do! fixture.Run(roamingSyncComplete = true)
            Assert.Equal(box true, fixture.Native.Values["languages.fsharp.formatting.formatOnPaste"])
            Assert.Empty fixture.Errors
        }

    [<Fact>]
    let ``Pending import releases its native change subscription on disposal`` () =
        let fixture = new ImportFixture()
        Assert.Equal(1, fixture.Native.SubscriptionCount)
        (fixture :> IDisposable).Dispose()
        Assert.Equal(0, fixture.Native.SubscriptionCount)

    [<Fact>]
    let ``Interactive sessions receive native changes and release their subscription`` () =
        let host = NativeHost()
        let original = Session.SessionsProperties.Current

        try
            use subscription = UnifiedSettings.subscribeToInteractive host.Reader
            host.Set("languages.fsharp.interactive.preferAnyCpuVersion", false)
            host.Set("languages.fsharp.interactive.useNetCore", false)
            host.Set("languages.fsharp.interactive.commandLineArgs", "--warn:5")
            host.Set("languages.fsharp.interactive.shadowCopy", false)
            host.Set("languages.fsharp.interactive.debugMode", true)
            host.Set("languages.fsharp.interactive.preview", true)
            host.Set("languages.fsharp.interactive.useInteractiveWindow", true)
            Assert.False(Session.SessionsProperties.useAnyCpuVersion)
            Assert.False(Session.SessionsProperties.fsiUseNetCore)
            Assert.Equal("--warn:5", Session.SessionsProperties.fsiArgs)
            Assert.False(Session.SessionsProperties.fsiShadowCopy)
            Assert.True(Session.SessionsProperties.fsiDebugMode)
            Assert.True(Session.SessionsProperties.fsiPreview)
            Assert.True(Session.SessionsProperties.fsiUseInteractiveWindow)
            subscription.Dispose()
            Assert.Equal(0, host.SubscriptionCount)
            host.Reset "languages.fsharp.interactive.preview"
            Assert.True(Session.SessionsProperties.fsiPreview)
        finally
            Session.SessionsProperties.Update original

    [<Theory>]
    [<InlineData(false, true)>]
    [<InlineData(true, false)>]
    let ``The classic window claims Alt+Enter only while the Interactive Window setting is off``
        (useInteractiveWindow: bool, claimed: bool)
        =
        let original = Session.SessionsProperties.Current

        try
            Session.SessionsProperties.Update
                { original with
                    UseInteractiveWindow = useInteractiveWindow
                }

            let mutable group = VSConstants.VsStd11

            let commands =
                [|
                    OLECMD(cmdID = uint32 VSConstants.VSStd11CmdID.ExecuteSelectionInInteractive)
                |]

            (FsiCommandFilter null :> IOleCommandTarget).QueryStatus(&group, 1u, commands, IntPtr.Zero)
            |> ignore

            Assert.Equal(claimed, commands[0].cmdf <> 0u)
        finally
            Session.SessionsProperties.Update original

    [<Fact>]
    let ``Every legacy editor and Interactive field imports once without rewriting its source`` () =
        task {
            use fixture = new ImportFixture()

            for _, defaults in editorRecords do
                fixture.Legacy[UnifiedSettingsMigration.editorKey (defaults.GetType().Name)] <- JsonConvert.SerializeObject defaults

            for suffix, legacyName in UnifiedSettingsMigration.interactiveSettings do
                fixture.Legacy[UnifiedSettingsMigration.interactiveKey legacyName] <-
                    if suffix = "commandLineArgs" then
                        box "--warn:5"
                    else
                        box false

            let source = fixture.Legacy |> Seq.map (fun (KeyValue(k, v)) -> k, v) |> Seq.toArray
            do! fixture.Run()
            Assert.Empty fixture.Errors
            Assert.Equal(40, fixture.Native.Values.Count)
            Assert.Equal(UnifiedSettingsMigration.CompletionKey, Assert.Single fixture.Checkpoints)
            Assert.Equal(1, fixture.Native.CommitCount)

            for name, defaults, property in editorSettings () do
                if property.PropertyType = typeof<int option> then
                    Assert.Equal(box false, fixture.Native.Values[name])
                else
                    let expected = property.GetValue defaults

                    Assert.Equal(
                        (if property.PropertyType = typeof<bool> || property.PropertyType = typeof<int> then
                             expected
                         else
                             box (string expected)),
                        fixture.Native.Values[name]
                    )

            for suffix, _ in UnifiedSettingsMigration.interactiveSettings do
                Assert.Equal(
                    (if suffix = "commandLineArgs" then
                         box "--warn:5"
                     else
                         box false),
                    fixture.Native.Values[$"languages.fsharp.interactive.{suffix}"]
                )

            for key, value in source do
                Assert.Equal(value, fixture.Legacy[key])

            fixture.Native.Reset "languages.fsharp.quickInfo.showRemarks"
            let commits = fixture.Native.CommitCount
            do! fixture.Run()
            Assert.Equal(commits, fixture.Native.CommitCount)
            Assert.False(fixture.Native.Values.ContainsKey "languages.fsharp.quickInfo.showRemarks")
            Assert.Single(fixture.Checkpoints) |> ignore
        }

    [<Theory>]
    [<InlineData("null", false, 0)>]
    [<InlineData("{\"Case\":\"Some\",\"Fields\":[20]}", true, 20)>]
    [<InlineData("{\"Case\":\"Some\",\"Fields\":[120]}", true, 120)>]
    [<InlineData("{\"Case\":\"Some\",\"Fields\":[2147483647]}", true, Int32.MaxValue)>]
    let ``Optional width imports as a Boolean and integer`` value enabled width =
        task {
            use fixture = new ImportFixture()
            fixture.Legacy[UnifiedSettingsMigration.editorKey "QuickInfoOptions"] <- $"{{\"DescriptionWidth\":{value}}}"
            do! fixture.Run()
            Assert.Empty fixture.Errors
            Assert.Equal(box enabled, fixture.Native.Values["languages.fsharp.quickInfo.descriptionWidth"])

            if enabled then
                Assert.Equal(box width, fixture.Native.Values["languages.fsharp.quickInfo.descriptionWidthInCharacters"])
            else
                Assert.False(fixture.Native.Values.ContainsKey "languages.fsharp.quickInfo.descriptionWidthInCharacters")
        }

    [<Theory>]
    [<InlineData("languages.fsharp.quickInfo.descriptionWidth", false)>]
    [<InlineData("languages.fsharp.quickInfo.descriptionWidthInCharacters", 80)>]
    let ``A customized width pair is not partially overwritten`` protectedName (value: obj) =
        task {
            use fixture = new ImportFixture()
            fixture.Native.Set(protectedName, value)

            fixture.Legacy[UnifiedSettingsMigration.editorKey "QuickInfoOptions"] <-
                "{\"DescriptionWidth\":{\"Case\":\"Some\",\"Fields\":[120]}}"

            do! fixture.Run()
            Assert.Empty fixture.Errors
            Assert.Equal(value, fixture.Native.Values[protectedName])
            Assert.Single(fixture.Native.Values) |> ignore
        }

    [<Fact>]
    let ``Existing native customizations including explicit defaults and roamed keys win`` () =
        task {
            use fixture = new ImportFixture()
            fixture.Native.Set("languages.fsharp.quickInfo.showRemarks", true)
            fixture.Legacy["UnifiedSettings.languages.fsharp.quickInfo.displayLinks"] <- false
            fixture.Legacy[UnifiedSettingsMigration.editorKey "QuickInfoOptions"] <- "{\"ShowRemarks\":false,\"DisplayLinks\":true}"
            do! fixture.Run()
            Assert.Empty fixture.Errors
            Assert.Equal(box true, fixture.Native.Values["languages.fsharp.quickInfo.showRemarks"])
            Assert.False(fixture.Native.Values.ContainsKey "languages.fsharp.quickInfo.displayLinks")
        }

    [<Theory>]
    [<InlineData("intelliSense.showAfterCharIsTyped")>]
    [<InlineData("quickInfo.showRemarks")>]
    [<InlineData("codeFixes.simplifyName")>]
    [<InlineData("performance.enableInMemoryCrossProjectReferences")>]
    [<InlineData("advanced.solutionBackgroundAnalysis")>]
    [<InlineData("formatting.formatOnPaste")>]
    [<InlineData("interactive.debugMode")>]
    let ``Any saved FSharp customization completes migration without importing any legacy values`` suffix =
        task {
            for roamed in [ false; true ] do
                use fixture = new ImportFixture()
                let moniker = $"languages.fsharp.{suffix}"

                if roamed then
                    fixture.Legacy["UnifiedSettings." + moniker] <- false
                else
                    fixture.Native.Set(moniker, false)

                fixture.Legacy[UnifiedSettingsMigration.editorKey "QuickInfoOptions"] <- "{\"DisplayLinks\":false}"
                fixture.Legacy[UnifiedSettingsMigration.interactiveKey "FsiCommandLineArgs"] <- "--warn:5"
                do! fixture.Run()
                Assert.Empty fixture.Errors
                Assert.Equal(0, fixture.Native.CommitCount)
                Assert.Equal(UnifiedSettingsMigration.CompletionKey, Assert.Single fixture.Checkpoints)
                Assert.False(fixture.Native.Values.ContainsKey "languages.fsharp.quickInfo.displayLinks")
                Assert.False(fixture.Native.Values.ContainsKey "languages.fsharp.interactive.commandLineArgs")

                if roamed then
                    Assert.Empty fixture.Native.Values
                else
                    Assert.Single(fixture.Native.Values) |> ignore
                    Assert.Equal(box false, fixture.Native.Values[moniker])
        }

    [<Fact>]
    let ``Unrelated saved settings do not prevent the FSharp import`` () =
        task {
            use fixture = new ImportFixture()
            fixture.Legacy["UnifiedSettings.languages.csharp.formatting.formatOnPaste"] <- true
            fixture.Legacy[UnifiedSettingsMigration.editorKey "FormattingOptions"] <- "{\"FormatOnPaste\":true}"
            do! fixture.Run()
            Assert.Empty fixture.Errors
            Assert.Equal(box true, fixture.Native.Values["languages.fsharp.formatting.formatOnPaste"])
            Assert.Single(fixture.Checkpoints) |> ignore
        }

    [<Fact>]
    let ``A legacy record with no fields still completes migration`` () =
        task {
            use fixture = new ImportFixture()
            fixture.Legacy[UnifiedSettingsMigration.editorKey "FormattingOptions"] <- "{}"
            do! fixture.Run()
            Assert.Empty fixture.Errors
            Assert.Empty fixture.Native.Values
            Assert.Equal(0, fixture.Native.CommitCount)
            Assert.Equal(UnifiedSettingsMigration.CompletionKey, Assert.Single fixture.Checkpoints)
        }

    [<Theory>]
    [<InlineData("not json")>]
    [<InlineData("{\"DescriptionWidth\":{\"Case\":\"Some\",\"Fields\":[19]}}")>]
    [<InlineData("{\"DescriptionWidth\":{\"Case\":\"Some\",\"Fields\":[2147483648]}}")>]
    [<InlineData("{\"UnderlineStyle\":{\"Case\":\"Unknown\"}}")>]
    [<InlineData("{\"ShowRemarks\":\"false\"}")>]
    [<InlineData("{\"ShowRemarks\":true,\"ShowRemarks\":false}")>]
    let ``Invalid legacy values prevent the single import from committing`` json =
        task {
            use fixture = new ImportFixture()
            fixture.Legacy[UnifiedSettingsMigration.editorKey "QuickInfoOptions"] <- json
            fixture.Legacy[UnifiedSettingsMigration.editorKey "FormattingOptions"] <- "{\"FormatOnPaste\":true}"
            do! fixture.Run()
            Assert.Single(fixture.Errors) |> ignore
            Assert.Empty fixture.Native.Values
            Assert.Empty fixture.Checkpoints
            fixture.Legacy[UnifiedSettingsMigration.editorKey "QuickInfoOptions"] <- "{\"ShowRemarks\":false}"
            do! fixture.Run()
            Assert.Equal(box false, fixture.Native.Values["languages.fsharp.quickInfo.showRemarks"])
            Assert.Equal(box true, fixture.Native.Values["languages.fsharp.formatting.formatOnPaste"])
            Assert.Single(fixture.Checkpoints) |> ignore
        }

    [<Theory>]
    [<InlineData(SettingCommitOutcome.InternalError)>]
    [<InlineData(SettingCommitOutcome.PendingApproval)>]
    let ``Unsuccessful commits never mark migration complete and can be retried`` outcome =
        task {
            use fixture = new ImportFixture()
            fixture.Legacy[UnifiedSettingsMigration.editorKey "FormattingOptions"] <- "{\"FormatOnPaste\":true}"
            fixture.Native.CommitOutcome <- outcome
            do! fixture.Run()
            Assert.Empty fixture.Native.Values
            Assert.Empty fixture.Checkpoints
            Assert.Single(fixture.Errors) |> ignore
            fixture.Native.CommitOutcome <- SettingCommitOutcome.Success
            do! fixture.Run()
            Assert.Equal(box true, fixture.Native.Values["languages.fsharp.formatting.formatOnPaste"])
            Assert.Single(fixture.Checkpoints) |> ignore
        }

    [<Fact>]
    let ``Denied writes and failed checkpoint persistence remain retryable`` () =
        task {
            use fixture = new ImportFixture()
            fixture.Legacy[UnifiedSettingsMigration.editorKey "FormattingOptions"] <- "{\"FormatOnPaste\":true}"
            fixture.Native.RejectChanges <- true
            do! fixture.Run()
            Assert.Empty fixture.Native.Values
            Assert.Empty fixture.Checkpoints
            fixture.Native.RejectChanges <- false
            fixture.FailCheckpoint <- true
            do! fixture.Run()
            Assert.Equal(box true, fixture.Native.Values["languages.fsharp.formatting.formatOnPaste"])
            Assert.Empty fixture.Checkpoints
            fixture.FailCheckpoint <- false
            do! fixture.Run()
            Assert.Single(fixture.Checkpoints) |> ignore
            Assert.Equal(1, fixture.Native.CommitCount)
            Assert.Equal(2, fixture.Errors.Count)
        }

    [<Fact>]
    let ``Cancellation does not import or checkpoint values`` () =
        task {
            use fixture = new ImportFixture()
            fixture.Legacy[UnifiedSettingsMigration.editorKey "FormattingOptions"] <- "{\"FormatOnPaste\":true}"
            use cancellation = new CancellationTokenSource()
            cancellation.Cancel()
            let! _ = Assert.ThrowsAnyAsync<OperationCanceledException>(fun () -> fixture.Run(cancellation.Token))
            Assert.Empty fixture.Native.Values
            Assert.Empty fixture.Checkpoints
        }

    [<Fact(Timeout = 60000)>]
    let ``Starting the migration does not wait for the settings refresh`` () =
        task {
            let refresh =
                TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)

            let roamingSyncComplete = Event<EventHandler, EventArgs>()
            let legacy = Dictionary<string, obj>(StringComparer.Ordinal)
            legacy[UnifiedSettingsMigration.editorKey "FormattingOptions"] <- "{\"FormatOnPaste\":true}"
            let native = NativeHost()
            use context = new JoinableTaskContext()
            let pending = context.CreateCollection()

            use _ =
                UnifiedSettingsMigration.start
                    (context.CreateFactory pending)
                    native.Manager
                    (legacySettings legacy roamingSyncComplete)
                    (refreshingMetadata refresh.Task [||])
                    CancellationToken.None

            Assert.Empty native.Values
            refresh.SetResult()
            do! pending.JoinTillEmptyAsync()
            Assert.Equal(box true, native.Values["languages.fsharp.formatting.formatOnPaste"])
            Assert.DoesNotContain(UnifiedSettingsMigration.CompletionKey, legacy)
            roamingSyncComplete.Trigger(null, EventArgs.Empty)
            do! pending.JoinTillEmptyAsync()
            Assert.Equal(box true, legacy[UnifiedSettingsMigration.CompletionKey])
        }

    [<Theory>]
    [<InlineData("languages.fsharp.advanced.navigateToSourceLinkAndEmbeddedSources", true)>]
    [<InlineData("languages.fsharp.advanced.alwaysUseDefaultSymbolServers", true)>]
    [<InlineData("languages.fsharp.advanced.isOutliningEnabled", false)>]
    let ``Only a customized setting that is not shared with C# prevents the import`` (customized: string, imported: bool) =
        task {
            let legacy = Dictionary<string, obj>(StringComparer.Ordinal)
            legacy[UnifiedSettingsMigration.editorKey "FormattingOptions"] <- "{\"FormatOnPaste\":true}"
            let native = NativeHost()
            use context = new JoinableTaskContext()
            let pending = context.CreateCollection()

            use _ =
                UnifiedSettingsMigration.start
                    (context.CreateFactory pending)
                    native.Manager
                    (legacySettings legacy (Event<EventHandler, EventArgs>()))
                    (refreshingMetadata Task.CompletedTask [| customized |])
                    CancellationToken.None

            do! pending.JoinTillEmptyAsync()
            Assert.Equal(imported, native.Values.ContainsKey "languages.fsharp.formatting.formatOnPaste")
        }

    [<Fact>]
    let ``Native settings no longer share a legacy record writer`` () =
        task {
            use fixture = new ImportFixture()
            fixture.Legacy[UnifiedSettingsMigration.editorKey "QuickInfoOptions"] <- "{\"ShowRemarks\":false,\"DisplayLinks\":false}"
            do! fixture.Run()
            fixture.Native.Set("languages.fsharp.quickInfo.showRemarks", true)
            Assert.Equal(box false, fixture.Native.Values["languages.fsharp.quickInfo.displayLinks"])

            Assert.Equal(
                "{\"ShowRemarks\":false,\"DisplayLinks\":false}",
                unbox<string> fixture.Legacy[UnifiedSettingsMigration.editorKey "QuickInfoOptions"]
            )
        }

    [<Fact>]
    let ``Compiler provider registration is asynchronously queryable with package qualified resources`` () =
        let package =
            typeof<EditorOptions>.Assembly.GetType("Microsoft.VisualStudio.FSharp.Editor.FSharpPackage", true)

        let setting = (registrations ()).["languages.fsharp.compiler.settings"]
        let category = (manifest ()).["categories"].["languages.fsharp.compiler"]
        Assert.Equal(category["title"].Value<string>(), setting["title"].Value<string>())

        let compilerChildren =
            (registrations ()).Properties()
            |> Seq.filter (fun property -> property.Name.StartsWith("languages.fsharp.compiler.", StringComparison.Ordinal))

        Assert.Equal("languages.fsharp.compiler.settings", (Assert.Single compilerChildren).Name)
        let packageId = setting.SelectToken("callback.packageId").Value<string>()
        Assert.Equal(Guid packageId, package.GUID)
        Assert.Equal(Guid(setting.SelectToken("callback.serviceId").Value<string>()), typeof<FSharpSettingsProvider>.GUID)

        let registration =
            package.CustomAttributes
            |> Seq.find (fun attribute -> attribute.AttributeType.FullName = "Microsoft.VisualStudio.Shell.ProvideServiceAttribute")

        Assert.Equal(box typeof<FSharpSettingsProvider>, registration.ConstructorArguments[0].Value)

        let asyncQueryable =
            registration.NamedArguments
            |> Seq.find (fun argument -> argument.MemberName = "IsAsyncQueryable")

        Assert.True(Assert.IsType<bool>(asyncQueryable.TypedValue.Value))

        for resource in
            [|
                setting["backingStoreDescription"].Value<string>()
                setting.SelectToken("properties.UseNetSdkCompiler.title").Value<string>()
                setting.SelectToken("properties.UseNetSdkCompiler.description").Value<string>()
            |] do
            Assert.EndsWith($";{{{packageId}}}", resource)
            Assert.False(String.IsNullOrEmpty(localizedString resource))

        let legacyResources =
            ResourceManager("Properties", typeof<FSharpCompilerSettings>.Assembly)

        Assert.Equal(
            legacyResources.GetString("FSharpCompilerUseNetSdk"),
            localizedString (setting.SelectToken("properties.UseNetSdkCompiler.title").Value<string>())
        )

        Assert.Equal(
            legacyResources.GetString("FSharpCompilerUseNetSdkDescr"),
            localizedString (setting.SelectToken("properties.UseNetSdkCompiler.description").Value<string>())
        )

    [<Fact>]
    let ``Compiler provider reads writes notifies and rejects migrated settings`` () =
        task {
            let mutable compiler = true
            let errors = ResizeArray<exn>()

            let provider =
                FSharpSettingsProvider((fun () -> compiler), (fun value -> compiler <- value), errors.Add)
                :> ICachingExternalSettingsProvider

            let mutable notifications = 0
            provider.SettingValuesChanged.Add(fun _ -> notifications <- notifications + 1)
            let! read = provider.GetValueAsync<bool>("UseNetSdkCompiler", CancellationToken.None)
            Assert.True(Assert.IsType<ExternalSettingOperationResult<bool>.Success>(read).Value)
            let! write = provider.SetValueAsync("UseNetSdkCompiler", false, CancellationToken.None)
            Assert.IsType<ExternalSettingOperationResult.Success>(write) |> ignore
            Assert.False compiler
            Assert.Equal(1, notifications)
            let! rejected = provider.SetValueAsync("UseNetSdkCompiler", "false", CancellationToken.None)
            Assert.IsType<ExternalSettingOperationResult.Failure>(rejected) |> ignore

            for name, _, _ in editorSettings () do
                let! rejected = provider.GetValueAsync<obj>(name, CancellationToken.None)
                Assert.IsType<ExternalSettingOperationResult<obj>.Failure>(rejected) |> ignore

            Assert.Equal(35, errors.Count)
            use cancellation = new CancellationTokenSource()
            cancellation.Cancel()

            let! _ =
                Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                    provider.SetValueAsync("UseNetSdkCompiler", true, cancellation.Token) :> Task)

            Assert.False compiler
        }

    [<Fact>]
    let ``The package has no remaining legacy options page registrations`` () =
        use stream = File.OpenRead(typeof<EditorOptions>.Assembly.Location)
        use pe = new PEReader(stream)
        let reader = pe.GetMetadataReader()

        let package =
            reader.TypeDefinitions
            |> Seq.map reader.GetTypeDefinition
            |> Seq.find (fun definition -> reader.GetString(definition.Name) = "FSharpPackage")

        for handle in package.GetCustomAttributes() do
            let attribute = reader.GetCustomAttribute handle

            if attribute.Constructor.Kind = HandleKind.MemberReference then
                let constructor =
                    reader.GetMemberReference(MemberReferenceHandle.op_Explicit attribute.Constructor)

                let owner =
                    reader.GetTypeReference(TypeReferenceHandle.op_Explicit constructor.Parent)

                Assert.DoesNotContain(
                    reader.GetString(owner.Name),
                    [| "ProvideOptionPageAttribute"; "ProvideLanguageEditorOptionPageAttribute" |]
                )

    [<Fact>]
    let ``Localized resources resolve in their owning shipped assembly`` () =
        for value in (manifest ()).Descendants() do
            if value.Type = JTokenType.String then
                let resource = value.Value<string>()

                if resource.StartsWith("@", StringComparison.Ordinal) then
                    Assert.False(String.IsNullOrEmpty(localizedString resource), resource)
