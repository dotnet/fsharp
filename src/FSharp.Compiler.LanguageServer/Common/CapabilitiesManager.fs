namespace FSharp.Compiler.LanguageServer.Common

open Microsoft.VisualStudio.LanguageServer.Protocol
open Microsoft.CommonLanguageServerProtocol.Framework
open FSharp.Compiler.LanguageServer

type IServerCapabilitiesOverride =
    abstract member OverrideServerCapabilities: FSharpLanguageServerConfig * ServerCapabilities * ClientCapabilities -> ServerCapabilities

type CapabilitiesManager(config: FSharpLanguageServerConfig, scOverrides: IServerCapabilitiesOverride seq) =

    let mutable initializeParams = None

    let getInitializeParams () =
        match initializeParams with
        | Some params' -> params'
        | None -> failwith "InitializeParams is null"

    let addIf (enabled: bool) (capability: 'a) =
        if enabled then capability |> withNull else null

    let defaultCapabilities (_clientCapabilities: ClientCapabilities) =
        // TODO: don't register if dynamic registraion is supported
        ServerCapabilities(
            TextDocumentSync =
                TextDocumentSyncOptions(OpenClose = true, Change = TextDocumentSyncKind.Full, Save = SumType<bool, SaveOptions>(true)),
            DiagnosticOptions =
                addIf
                    config.EnabledFeatures.Diagnostics
                    (DiagnosticOptions(
                        WorkDoneProgress = true,
                        InterFileDependencies = true,
                        Identifier = "potato",
                        WorkspaceDiagnostics = true
                    )),
            CodeActionProvider =
                (if config.EnabledFeatures.CodeActions then
                     System.Nullable(
                         SumType<bool, CodeActionOptions>(
                             CodeActionOptions(CodeActionKinds = [| CodeActionKind.QuickFix |], ResolveProvider = false)
                         )
                     )
                 else
                     System.Nullable()),
            SemanticTokensOptions =
                addIf
                    config.EnabledFeatures.SemanticTokens
                    (SemanticTokensOptions(
                        Legend = LspSemanticTokens.legend (),
                        Full = System.Nullable(SumType<bool, SemanticTokensFullOptions>(SemanticTokensFullOptions(Delta = true))),
                        Range = System.Nullable(SumType<bool, obj>(true))
                    ))
        //CompletionProvider = CompletionOptions(TriggerCharacters = [| "."; " " |], ResolveProvider = true, WorkDoneProgress = true),
        //HoverProvider = SumType<bool, HoverOptions>(HoverOptions(WorkDoneProgress = true))
        )

    interface IInitializeManager<InitializeParams, InitializeResult> with
        member this.SetInitializeParams(request) = initializeParams <- Some request

        member this.GetInitializeParams() = getInitializeParams ()

        member this.GetInitializeResult() =
            let clientCapabilities = getInitializeParams().Capabilities

            let serverCapabilities =
                (defaultCapabilities clientCapabilities, scOverrides)
                ||> Seq.fold (fun acc (x: IServerCapabilitiesOverride) -> x.OverrideServerCapabilities(config, acc, clientCapabilities))

            InitializeResult(Capabilities = serverCapabilities)
