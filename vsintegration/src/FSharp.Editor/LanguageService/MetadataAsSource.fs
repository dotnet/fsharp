// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Threading
open System.Collections.Immutable
open System.Diagnostics
open System.IO
open System.Linq
open System.Text
open System.Runtime.InteropServices
open System.Reflection.PortableExecutable
open System.ComponentModel.Composition

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.FindSymbols
open Microsoft.CodeAnalysis.Text
open Microsoft.CodeAnalysis.Navigation
open Microsoft.CodeAnalysis.ExternalAccess.FSharp
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.Navigation
open Microsoft.Internal.VisualStudio.Shell.Interop
open Microsoft.VisualStudio.ComponentModelHost
open Microsoft.VisualStudio.LanguageServices
open Microsoft.VisualStudio.LanguageServices.ProjectSystem

open Microsoft.VisualStudio
open Microsoft.VisualStudio.Debugger.Contracts.SourceLink
open Microsoft.VisualStudio.Debugger.Contracts.SymbolLocator
open Microsoft.VisualStudio.Editor
open Microsoft.VisualStudio.Settings
open Microsoft.VisualStudio.Threading
open Microsoft.VisualStudio.Shell
open Microsoft.VisualStudio.Text
open Microsoft.VisualStudio.Text.Editor
open Microsoft.VisualStudio.TextManager.Interop
open Microsoft.VisualStudio.Utilities

module internal MetadataAsSource =

    let generateTemporaryDocument (asmIdentity: AssemblyIdentity, fileName: string, metadataReferences) =
        let rootPath = Path.Combine(Path.GetTempPath(), "MetadataAsSource")
        let directoryName = Guid.NewGuid().ToString("N")
        let temporaryFilePath = Path.Combine(rootPath, directoryName, fileName)

        let projectId = ProjectId.CreateNewId()

        let generatedDocumentId = DocumentId.CreateNewId(projectId)

        let documentInfo =
            DocumentInfo.Create(
                generatedDocumentId,
                Path.GetFileName(temporaryFilePath),
                filePath = temporaryFilePath,
                loader = FileTextLoader(temporaryFilePath, Encoding.UTF8)
            )

        let projectInfo =
            ProjectInfo.Create(
                projectId,
                VersionStamp.Default,
                name = FSharpConstants.FSharpMetadataName + " - " + asmIdentity.Name,
                assemblyName = asmIdentity.Name,
                language = LanguageNames.FSharp,
                documents = [| documentInfo |],
                metadataReferences = metadataReferences
            )

        (projectInfo, documentInfo)

[<Sealed>]
[<Export(typeof<FSharpMetadataAsSourceService>); Composition.Shared>]
type FSharpMetadataAsSourceService
    [<ImportingConstructor>]
    (
        [<Import(AllowDefault = true)>] symbolLocator: Lazy<IDebuggerSymbolLocatorService>,
        [<Import(AllowDefault = true)>] sourceLink: Lazy<IDebuggerSourceLinkService>,
        [<Import(AllowDefault = true)>] serviceProvider: SVsServiceProvider
    ) =

    let settings =
        lazy
            match serviceProvider with
            | null -> null
            | _ -> serviceProvider.GetService typeof<SVsSettingsPersistenceManager> :?> ISettingsManager

    let isOn name =
        match settings.Value with
        | null -> true
        | settings -> settings.GetValueOrDefault(name, true)

    let projs =
        System.Collections.Concurrent.ConcurrentDictionary<string, IFSharpWorkspaceProjectContext>()

    let targets =
        System.Collections.Concurrent.ConcurrentDictionary<string, Text.TextSpan>()

    let createMetadataProjectContext (projFilePath: string) (projInfo: ProjectInfo) (docInfo: DocumentInfo) =
        let componentModel =
            Package.GetGlobalService(typeof<ComponentModelHost.SComponentModel>) :?> ComponentModelHost.IComponentModel

        let projectContextFactory =
            componentModel.GetService<FSharpWorkspaceProjectContextFactory>()

        let projectContext =
            projectContextFactory.CreateProjectContext(projFilePath, projInfo.Id.ToString())

        projectContext.DisplayName <- projInfo.Name
        projectContext.AddSourceFile(docInfo.FilePath, SourceCodeKind.Regular)

        for metaRef in projInfo.MetadataReferences do
            match metaRef with
            | :? PortableExecutableReference as peRef -> projectContext.AddMetadataReference(peRef.FilePath)
            | _ -> ()

        projectContext

    let clear filePath (projectContext: IFSharpWorkspaceProjectContext) =
        projs.TryRemove(filePath) |> ignore
        targets.TryRemove filePath |> ignore
        projectContext.Dispose()

        try
            File.Delete filePath |> ignore
        with _ ->
            ()

    member _.ClearGeneratedFiles() =
        let projsArr = projs.ToArray()
        projsArr |> Array.iter (fun pair -> clear pair.Key pair.Value)

    member internal _.TryFindSourceAsync symbol =
        PdbSourceDocument.tryFindAsync (PdbSourceDocument.readOptions isOn) symbolLocator sourceLink symbol

    member _.SetTarget(filePath, span) = targets[filePath] <- span

    member _.TryGetTarget filePath =
        match targets.TryGetValue filePath with
        | true, span -> ValueSome span
        | _ -> ValueNone

    /// The document is only added to the workspace, and the navigation opens it: a document that is opened takes the place of the preview tab,
    /// and a request that came from that tab is cancelled with it.
    member _.AddDocument(projInfo: ProjectInfo, filePath: string, text: Text.SourceText) =
        match projInfo.Documents |> Seq.tryFindV (fun doc -> doc.FilePath = filePath) with
        | ValueSome document ->
            let _ =
                let directoryName = Path.GetDirectoryName(filePath)

                if Directory.Exists(directoryName) |> not then
                    Directory.CreateDirectory(directoryName) |> ignore

                use fileStream = new FileStream(filePath, IO.FileMode.Create)
                use writer = new StreamWriter(fileStream)
                text.Write(writer)

            let projectFile = Path.ChangeExtension(filePath, "fsproj")
            let projectContext = createMetadataProjectContext projectFile projInfo document

            projs.[filePath] <- projectContext

            let componentModel =
                Package.GetGlobalService(typeof<SComponentModel>) :?> IComponentModel

            componentModel.GetService<VisualStudioWorkspace>().CurrentSolution.TryGetDocumentFromPath filePath
        | _ -> ValueNone

/// Visual Studio lets a file with the read-only attribute be edited in memory, so the buffer itself has to refuse.
/// Roslyn moves the caret only after the document is open, and by then the request is cancelled if it came from the preview tab
/// that the document has replaced, so the view starts at the symbol.
[<Export(typeof<IWpfTextViewCreationListener>)>]
[<ContentType(FSharpConstants.FSharpContentTypeName)>]
[<TextViewRole(PredefinedTextViewRoles.PrimaryDocument)>]
type internal FSharpMetadataAsSourceViewListener
    [<ImportingConstructor>]
    (
        metadataAsSource: FSharpMetadataAsSourceService,
        textDocumentFactoryService: ITextDocumentFactoryService,
        editorFactory: IVsEditorAdaptersFactoryService
    ) =
    interface IWpfTextViewCreationListener with
        member _.TextViewCreated textView =
            match textDocumentFactoryService.TryGetTextDocument textView.TextBuffer with
            | true, document ->
                metadataAsSource.TryGetTarget document.FilePath
                |> ValueOption.iter (fun target ->
                    editorFactory.GetBufferAdapter(textView.TextBuffer).SetStateFlags(uint32 BUFFERSTATEFLAGS.BSF_USER_READONLY)
                    |> ErrorHandler.ThrowOnFailure
                    |> ignore

                    let symbol = SnapshotSpan(textView.TextSnapshot, target.Start, target.Length)
                    textView.Caret.MoveTo symbol.Start |> ignore
                    textView.ViewScroller.EnsureSpanVisible(symbol, EnsureSpanVisibleOptions.AlwaysCenter))
            | _ -> ()
