// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

/// The source file that a symbol of a referenced F# assembly was compiled from, found through the PDB of the assembly.
module internal Microsoft.VisualStudio.FSharp.Editor.PdbSourceDocument

open System
open System.Collections.Immutable
open System.IO
open System.IO.Compression
open System.Reflection.Metadata
open System.Reflection.PortableExecutable
open System.Text.Json
open System.Text.RegularExpressions
open System.Threading
open System.Threading.Tasks

open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.Debugger.Contracts.SourceLink
open Microsoft.VisualStudio.Debugger.Contracts.SymbolLocator
open Microsoft.VisualStudio.FSharp.Editor.Telemetry
open Microsoft.VisualStudio.Telemetry

open FSharp.Compiler.IO
open FSharp.Compiler.Symbols
open FSharp.Compiler.Text
open FSharp.Compiler.Text.Range

open CancellableTasks

/// The compiler recorded `Range` against exactly this `Text`.
[<Struct; NoComparison; NoEquality>]
type PdbSource =
    {
        FileName: string
        Text: SourceText
        Range: range
    }

[<Struct>]
type PdbSourceOptions =
    {
        IsEnabled: bool
        UseDefaultSymbolServers: bool
    }

[<Struct; NoComparison; NoEquality>]
type private SourceDocument =
    {
        Name: string
        HashAlgorithm: SourceHashAlgorithm
        Hash: ImmutableArray<byte>
        EmbeddedText: byte[] voption
        Url: string voption
    }

let private sourceLinkKind = Guid "CC110556-A091-4D38-9FEC-25AB9A351A6A"
let private embeddedSourceKind = Guid "0E8A571B-6926-466E-B4AD-8AB04611F5FE"
let private sha1 = Guid "FF1816EC-AA5E-4D10-87F7-6F4963833460"
let private sha256 = Guid "8829D00F-11B8-4213-878B-770E8597AC16"

let private symbolSearchTimeout = TimeSpan.FromSeconds 2.

/// The debugger needs 2 seconds for most files and 4 for some, and the user can cancel the wait.
let private downloadTimeout = TimeSpan.FromSeconds 15.

/// Roslyn keeps one value for all languages, and the Advanced pages of C# and F# show it.
let readOptions (isOn: string -> bool) =
    {
        IsEnabled = isOn "TextEditor.NavigateToSourceLinkAndEmbeddedSources"
        UseDefaultSymbolServers = isOn "TextEditor.AlwaysUseDefaultSymbolServers"
    }

/// `work` goes on after the wait is over: its result is in the debugger's cache the next time.
let private waitAtMost (timeout: TimeSpan) (work: CancellationToken -> Task<'T>) =
    cancellableTask {
        let! cancellationToken = CancellableTask.getCancellationToken ()
        let task = work cancellationToken
        let! finished = Task.WhenAny(task, Task.Delay(timeout, cancellationToken))

        if obj.ReferenceEquals(finished, task) then
            let! result = task
            return ValueSome result
        else
            return ValueNone
    }

/// The blob starts with the length of the text, zero for a text that is not compressed.
let private decodeEmbeddedText (blob: byte[]) =
    use content = new MemoryStream(blob, sizeof<int>, blob.Length - sizeof<int>)

    match BitConverter.ToInt32(blob, 0) with
    | 0 -> content.ToArray()
    | _ ->
        use text = new MemoryStream()
        use deflate = new DeflateStream(content, CompressionMode.Decompress)
        deflate.CopyTo text
        text.ToArray()

let private withCrLf (content: byte[]) =
    [|
        for i in 0 .. content.Length - 1 do
            if content[i] = '\n'B && (i = 0 || content[i - 1] <> '\r'B) then
                '\r'B

            content[i]
    |]

/// A repository keeps LF where the checkout that was compiled could have CRLF.
let private tryGetCompiledText (document: SourceDocument) (content: byte[]) =
    seq {
        content
        withCrLf content
    }
    |> Seq.map (fun content -> SourceText.From(content, content.Length, checksumAlgorithm = document.HashAlgorithm))
    |> Seq.tryFindV (fun text -> text.GetChecksum().AsSpan().SequenceEqual(document.Hash.AsSpan()))

let private pathSegment = Regex @"[^/\\]+"

/// A key is a file name, or a prefix of file names that ends with `*`; the most specific one wins.
/// The compiler writes a mapped path with a double slash, `/_//src/a.fs`, and not every host accepts that in an address.
let private tryGetUrl (name: string) (sourceLink: byte[]) =
    use map =
        JsonDocument.Parse(ReadOnlyMemory sourceLink, JsonDocumentOptions(AllowTrailingCommas = true))

    map.RootElement.GetProperty("documents").EnumerateObject()
    |> Seq.sortByDescending _.Name.Length
    |> Seq.tryPickV (fun entry ->
        let prefix = entry.Name.AsSpan().TrimEnd('*')

        if name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase) then
            ValueSome(entry.Value.GetString())
        elif
            prefix.Length < entry.Name.Length
            && name.AsSpan().StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        then
            let path =
                pathSegment.Matches(name, prefix.Length)
                |> Seq.cast<Match>
                |> Seq.map (fun segment -> Uri.EscapeDataString segment.Value)
                |> String.concat "/"

            ValueSome(entry.Value.GetString().Replace("*", path))
        else
            ValueNone)

let private tryGetHashAlgorithm kind =
    if kind = sha256 then ValueSome SourceHashAlgorithm.Sha256
    elif kind = sha1 then ValueSome SourceHashAlgorithm.Sha1
    else ValueNone

let private tryGetDebugInformation (reader: MetadataReader) kind (handles: CustomDebugInformationHandleCollection) =
    handles
    |> Seq.map reader.GetCustomDebugInformation
    |> Seq.tryFindV (fun information -> reader.GetGuid information.Kind = kind)
    |> ValueOption.map (fun information -> reader.GetBlobBytes information.Value)

/// A range names its file by a full path on the drive that was current at the import: `C:\_\a.fs` for the `/_//a.fs` of the PDB.
let private withoutDrive (path: string) =
    if path.IndexOf ':' = 1 then
        path.AsSpan 2
    else
        path.AsSpan()

let private tryReadDocument (fileName: string) (reader: MetadataReader) =
    let path = FileSystem.NormalizePathShim fileName

    reader.Documents
    |> Seq.map (fun handle -> struct (handle, reader.GetDocument handle))
    |> Seq.tryFindV (fun struct (_, document) ->
        let documentPath = FileSystem.NormalizePathShim(reader.GetString document.Name)
        (withoutDrive documentPath).Equals(withoutDrive path, StringComparison.Ordinal))
    |> ValueOption.bind (fun struct (handle, document) ->
        tryGetHashAlgorithm (reader.GetGuid document.HashAlgorithm)
        |> ValueOption.map (fun hashAlgorithm ->
            let name = reader.GetString document.Name

            {
                Name = name
                HashAlgorithm = hashAlgorithm
                Hash = reader.GetBlobContent document.Hash
                EmbeddedText =
                    reader.GetCustomDebugInformation handle
                    |> tryGetDebugInformation reader embeddedSourceKind
                Url =
                    reader.GetCustomDebugInformation EntityHandle.ModuleDefinition
                    |> tryGetDebugInformation reader sourceLinkKind
                    |> ValueOption.bind (tryGetUrl name)
            }))

/// A build can replace the file meanwhile.
let private openRead path =
    new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite ||| FileShare.Delete)

/// .NET Framework has no `File.ReadAllBytesAsync`.
let private readAllBytesAsync path =
    cancellableTask {
        let! cancellationToken = CancellableTask.getCancellationToken ()

        use file =
            new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite ||| FileShare.Delete, 4096, useAsync = true)

        use content = new MemoryStream()
        do! file.CopyToAsync(content, 81920, cancellationToken)
        return content.ToArray()
    }

let private tryGetPdbInfo (assembly: string) (reader: PEReader) =
    let entries = reader.ReadDebugDirectory()

    entries
    |> Seq.tryFindV (fun entry -> entry.Type = DebugDirectoryEntryType.CodeView && entry.IsPortableCodeView)
    |> ValueOption.map (fun entry ->
        let codeView = reader.ReadCodeViewDebugDirectoryData entry

        let checksums =
            entries
            |> Seq.filter (fun entry -> entry.Type = DebugDirectoryEntryType.PdbChecksum)
            |> Seq.map (fun entry ->
                let checksum = reader.ReadPdbChecksumDebugDirectoryData entry
                PdbChecksum(checksum.AlgorithmName, checksum.Checksum))

        SymbolLocatorPdbInfo(
            Path.GetFileName codeView.Path,
            codeView.Guid,
            uint32 codeView.Age,
            entry.Stamp,
            checksums.ToImmutableArray(),
            assembly,
            codeView.Path
        ))

let private tryOpenPdbAsync options (symbolLocator: Lazy<IDebuggerSymbolLocatorService>) (assembly: string) =
    cancellableTask {
        use reader = new PEReader(openRead assembly)

        match reader.TryOpenAssociatedPortablePdb(assembly, (fun path -> if File.Exists path then openRead path else null)) with
        | true, pdb, _ -> return ValueSome pdb
        | _ ->
            match symbolLocator, tryGetPdbInfo assembly reader with
            | null, _
            | _, ValueNone -> return ValueNone
            | symbolLocator, ValueSome info ->
                let flags =
                    if options.UseDefaultSymbolServers then
                        SymbolLocatorSearchFlags.ForceNuGetSymbolServer
                        ||| SymbolLocatorSearchFlags.ForceMsftSymbolServer
                    else
                        SymbolLocatorSearchFlags.None

                let! result =
                    waitAtMost symbolSearchTimeout (fun cancellationToken ->
                        symbolLocator.Value.LocateSymbolFileAsync(info, flags, null, cancellationToken))

                match result with
                | ValueSome result when result.Found ->
                    return ValueSome(MetadataReaderProvider.FromPortablePdbStream(openRead result.SymbolFilePath))
                | _ -> return ValueNone
    }

let private tryFindDocumentAsync options symbolLocator assembly fileName =
    cancellableTask {
        match! tryOpenPdbAsync options symbolLocator assembly with
        | ValueNone -> return ValueNone
        | ValueSome pdb ->
            use pdb = pdb
            return tryReadDocument fileName (pdb.GetMetadataReader())
    }

let private tryGetLocalTextAsync (document: SourceDocument) =
    cancellableTask {
        match document.EmbeddedText with
        | ValueSome blob -> return tryGetCompiledText document (decodeEmbeddedText blob)
        | ValueNone when File.Exists document.Name ->
            let! content = readAllBytesAsync document.Name
            return tryGetCompiledText document content
        | ValueNone -> return ValueNone
    }

let private tryDownloadTextAsync (sourceLink: Lazy<IDebuggerSourceLinkService>) (document: SourceDocument) =
    cancellableTask {
        match sourceLink, document.Url with
        | null, _
        | _, ValueNone -> return ValueNone
        | sourceLink, ValueSome url ->
            let! result =
                waitAtMost downloadTimeout (fun cancellationToken ->
                    sourceLink.Value.GetSourceLinkAsync(url, Path.GetFileName document.Name, false, cancellationToken))

            match result with
            | ValueSome result when result.Status = SourceLinkResultStatus.Succeeded ->
                let! content = readAllBytesAsync result.Path
                return tryGetCompiledText document content
            | _ -> return ValueNone
    }

let private tryGetTextAsync sourceLink document =
    cancellableTask {
        match! tryGetLocalTextAsync document with
        | ValueSome text -> return ValueSome text
        | ValueNone -> return! tryDownloadTextAsync sourceLink document
    }

/// `rangeStartup` is what an imported C# or VB symbol has, when it has a location at all.
let private tryGetLocation (symbol: FSharpSymbol) =
    symbol.ImplementationLocation
    |> Option.orElse symbol.DeclarationLocation
    |> Option.filter (fun location -> location.FileName <> rangeStartup.FileName)

let tryFindAsync options symbolLocator sourceLink (symbol: FSharpSymbol) =
    cancellableTask {
        match tryGetLocation symbol, symbol.Assembly.FileName with
        | Some location, Some assembly when options.IsEnabled && File.Exists assembly ->
            try
                match! tryFindDocumentAsync options symbolLocator assembly location.FileName with
                | ValueNone -> return ValueNone
                | ValueSome document ->
                    let! text = tryGetTextAsync sourceLink document

                    return
                        text
                        |> ValueOption.map (fun text ->
                            {
                                FileName = Path.GetFileName document.Name
                                Text = text
                                Range = location
                            })
            with exc when not (exc :? OperationCanceledException) ->
                TelemetryReporter.ReportFault(TelemetryEvents.GoToDefinition, FaultSeverity.General, exc)
                return ValueNone
        | _ -> return ValueNone
    }
