using Microsoft.VisualStudio.Extensibility;
using Microsoft.VisualStudio.Extensibility.Settings;

namespace FSharp.VisualStudio.Extension
{
    internal static class FSharpExtensionSettings
    {
        public const string OLD = "old";
        public const string LSP = "lsp";
        public const string UNSET = "unset";

        // Semantic classification can only come from one source at a time
        // (the two would fight over the same spans), so there is no "both".
        public static EnumSettingEntry[] ExtensionEitherChoice { get; } =
        [
            new(OLD, "%FSharpSettings.Old%"),
            new(LSP, "%FSharpSettings.LSP%"),
            new(UNSET, "%FSharpSettings.Unset%"),
        ];


        [VisualStudioContribution]
        public static SettingCategory FSharpCategory { get; } = new("fsharp", "%F#%");

        [VisualStudioContribution]
        public static Setting.Enum SemanticClassificationProvider { get; } = new(
            "semanticClassificationProvider",
            "%FSharpSettings.SemanticClassificationProvider%",
            FSharpCategory,
            ExtensionEitherChoice,
            defaultValue: UNSET)
        {
            Description = "%FSharpSettings.SemanticClassificationProvider.Description%",
        };

        // Resolve UNSET at read time only; do not persist the fallback.
        // Semantic classification defaults to OLD so the in-proc classifier
        // stays in charge until the user opts in
        // (or is flipped into the LSP path by a controlled rollout).
        public static (Setting<string> Setting, string DefaultIfUnset)[] AllSettingsWithDefaults { get; } =
        [
            (SemanticClassificationProvider, OLD),
        ];

        // Registered by F# Interactive (FSharp.Editor's Unified Settings registration) and only read here,
        // so scripts outside any project are checked like the legacy editor checks them.
        public static SettingIdentifier<bool> InteractiveUseNetCore { get; } =
            SettingIdentifier.Custom<bool>("languages.fsharp.interactive.useNetCore");

        public static SettingIdentifier<bool> InteractivePreview { get; } =
            SettingIdentifier.Custom<bool>("languages.fsharp.interactive.preview");
    }
}
