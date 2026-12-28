namespace FSharp.Compiler.LanguageServer.Handlers

open Microsoft.CommonLanguageServerProtocol.Framework
open Microsoft.VisualStudio.LanguageServer.Protocol
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks
open FSharp.Compiler.LanguageServer.Common
open FSharp.Compiler.LanguageServer
open System
open System.Threading.Tasks
open System.Threading

#nowarn "57"

type LanguageFeaturesHandler() =
    /// The diagnostics of the document with the header they were computed for, which an interaction can replace meanwhile.
    let rec getDiagnostics (context: FSharpRequestContext) projectContext uri =
        cancellableTask {
            let header = context.InteractiveSessions.HeaderOf uri
            let! report = context.Workspace.Query.GetDiagnosticsForFile(uri, ?context = projectContext)

            if String.Equals(context.InteractiveSessions.HeaderOf uri, header, StringComparison.Ordinal) then
                return struct (header, report)
            else
                return! getDiagnostics context projectContext uri
        }

    interface IMethodHandler with
        member _.MutatesSolutionState = false

    interface IRequestHandler<
        DocumentDiagnosticParams,
        SumType<RelatedFullDocumentDiagnosticReport, RelatedUnchangedDocumentDiagnosticReport>,
        FSharpRequestContext
     > with
        [<LanguageServerEndpoint(Methods.TextDocumentDiagnosticName, LanguageServerConstants.DefaultLanguageName)>]
        member _.HandleRequestAsync
            (request: DocumentDiagnosticParams, context: FSharpRequestContext, cancellationToken: CancellationToken)
            =
            cancellableTask {
                let telemetry = context.LspServices.GetRequiredService<ILspTelemetry>()
                let uri = request.TextDocument.Uri

                let projectContext =
                    tryGetProjectContext request.TextDocument |> Option.toValueOption

                use _scope =
                    telemetry.ReportEventWithDuration(TelemetryEvents.GetDiagnostics, [| "uri_hash", hash uri :> obj |])

                let! struct (header, fsharpDiagnosticReport) = getDiagnostics context projectContext uri

                let snapshots = context.Workspace.Query.GetProjectSnapshotsForFile(uri)
                let projects = snapshotsToProjectInfos snapshots

                return
                    SumType<RelatedFullDocumentDiagnosticReport, RelatedUnchangedDocumentDiagnosticReport>(
                        RelatedFullDocumentDiagnosticReport(
                            Items =
                                (fsharpDiagnosticReport.Diagnostics
                                 |> Seq.map (_.ToVsDiagnostic(projects))
                                 |> InteractiveInput.diagnostics header),
                            ResultId = fsharpDiagnosticReport.ResultId
                        )
                    )
            }
            |> CancellableTask.start cancellationToken
