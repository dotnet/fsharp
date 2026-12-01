namespace FSharp.Compiler.LanguageServer

type FSharpLanguageServerFeatures =
    {
        Diagnostics: bool
        CodeActions: bool
        SemanticTokens: bool
        /// Gives documents that no registered project contains (scripts, loose files) a project of their own.
        SyntheticProjects: bool
    }

    static member Default =
        {
            Diagnostics = true
            CodeActions = false
            SemanticTokens = true
            SyntheticProjects = true
        }

type FSharpLanguageServerConfig =
    {
        EnabledFeatures: FSharpLanguageServerFeatures
    }

    static member Default =
        {
            EnabledFeatures = FSharpLanguageServerFeatures.Default
        }
