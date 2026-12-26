namespace FSharp.Compiler.LanguageServer

open System

type FSharpLanguageServerFeatures =
    {
        Diagnostics: bool
        SemanticTokens: bool
        /// Gives documents that no registered project contains (scripts, loose files) a project of their own.
        SyntheticProjects: bool
        Completion: bool
        Hover: bool
        SignatureHelp: bool
    }

    static member Default =
        {
            Diagnostics = true
            SemanticTokens = true
            SyntheticProjects = true
            Completion = true
            Hover = true
            SignatureHelp = true
        }

/// How scripts outside any project are checked, matching the F# Interactive settings.
type FSharpScriptSettings =
    {
        /// Checks scripts with --langversion:preview.
        PreviewEnabled: bool
        /// Checks scripts against .NET Framework instead of .NET.
        AssumeDotNetFramework: bool
    }

    static member Default =
        {
            PreviewEnabled = false
            AssumeDotNetFramework = false
        }

/// The current script settings. A host replaces the registered instance to supply the user's
/// settings, and calls Update when they change.
type FSharpScriptSettingsSource(initial: FSharpScriptSettings) =
    let gate = obj ()
    let changed = Event<unit>()
    let mutable current = initial

    new() = FSharpScriptSettingsSource(FSharpScriptSettings.Default)

    member _.Current = lock gate (fun () -> current)

    /// Applies the change to the current settings atomically.
    member _.Update(change: Func<FSharpScriptSettings, FSharpScriptSettings>) =
        let isChanged =
            lock gate (fun () ->
                let next = change.Invoke current
                let isChanged = next <> current
                current <- next
                isChanged)

        if isChanged then
            changed.Trigger()

    member _.Changed = changed.Publish

type FSharpLanguageServerConfig =
    {
        EnabledFeatures: FSharpLanguageServerFeatures
    }

    static member Default =
        {
            EnabledFeatures = FSharpLanguageServerFeatures.Default
        }
