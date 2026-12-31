// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module FSharp.Editor.Tests.PdbSourceDocumentTests

open System
open System.IO
open System.Threading
open System.Threading.Tasks
open Xunit
open Microsoft.VisualStudio.Debugger.Contracts.SourceLink
open Microsoft.VisualStudio.Debugger.Contracts.SymbolLocator
open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks
open Newtonsoft.Json.Linq
open FSharp.Compiler.CodeAnalysis
open TestFramework

let private source = "module Library\r\n\r\nlet answer = 42\r\n"

let private checker = FSharpChecker.Create()

let private build (directory: string) (options: string list) =
    task {
        let sourceFile = Path.Combine(directory, "Library.fs")
        let library = Path.Combine(directory, "Library.dll")
        File.WriteAllText(sourceFile, source)

        let! diagnostics, error = checker.Compile [| "fsc.exe"; "--target:library"; $"-o:{library}"; yield! options; sourceFile |]

        Assert.Empty diagnostics
        Assert.Equal(None, error)
        return library
    }

/// The PDB names `/_//Library.fs`, so the file next to the library is not found by that name.
let private pathMap directory = $"--pathmap:{directory}=/_/"

let private buildElsewhere (options: string list) =
    let directory = createTemporaryDirectory().FullName
    build directory (pathMap directory :: options)

let private buildWithMap (json: string) =
    let map = Path.Combine(createTemporaryDirectory().FullName, "sourcelink.json")
    File.WriteAllText(map, json)
    buildElsewhere [ "--debug:embedded"; $"--sourcelink:{map}" ]

let private buildWithSourceLink () =
    buildWithMap """{"documents":{"/_/*":"https://example.com/repository/*"}}"""

let private reference (library: string) =
    task {
        let usage = Path.Combine(createTemporaryDirectory().FullName, "Usage.fs")
        File.WriteAllText(usage, "module Usage")

        let options =
            checker.GetProjectOptionsFromCommandLineArgs(Path.ChangeExtension(usage, "fsproj"), [| $"-r:{library}"; usage |])

        let! results = checker.ParseAndCheckProject options

        return
            results.ProjectContext.GetReferencedAssemblies()
            |> List.find (fun assembly -> assembly.SimpleName = Path.GetFileNameWithoutExtension library)
    }

let private allOn = PdbSourceDocument.readOptions (fun _ -> true)

let private findWith options symbolLocator sourceLink library =
    task {
        let! assembly = reference library

        let answer =
            assembly.Contents.Entities
            |> Seq.collect _.MembersFunctionsAndValues
            |> Seq.find (fun value -> value.DisplayName = "answer")

        return!
            PdbSourceDocument.tryFindAsync options symbolLocator sourceLink answer
            |> CancellableTask.startWithoutCancellation
    }

let private find symbolLocator sourceLink library =
    findWith allOn symbolLocator sourceLink library

let private symbolServers (requested: ResizeArray<struct (string * SymbolLocatorSearchFlags)>) (pdb: string) =
    lazy
        { new IDebuggerSymbolLocatorService with
            member _.LocateSymbolFileAsync(info, flags, _, _) =
                requested.Add(struct (info.SymbolFileName, flags))
                Task.FromResult(SymbolLocatorResult(true, pdb, null, null, true))
        }

let private sourceLink (download: string -> Task<SourceLinkResult>) =
    lazy
        { new IDebuggerSourceLinkService with
            member _.GetSourceLinkAsync(url, _, _, _) = download url
        }

let private assertFound (result: PdbSourceDocument.PdbSource voption) =
    match result with
    | ValueNone -> failwith "the source is not found"
    | ValueSome found ->
        Assert.Equal("Library.fs", found.FileName)
        Assert.Equal(source, found.Text.ToString())
        Assert.Equal("answer", found.Text.ToString(RoslynHelpers.FSharpRangeToTextSpan(found.Text, found.Range)))

let private assertNotFound (result: PdbSourceDocument.PdbSource voption) =
    Assert.Equal(ValueNone, result |> ValueOption.map _.FileName)

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``the text embedded in the PDB is found`` (hasSignatureFile: bool) =
    task {
        let directory = createTemporaryDirectory().FullName
        let signatureFile = Path.Combine(directory, "Library.fsi")
        File.WriteAllText(signatureFile, "module Library\n\nval answer: int\n")

        let! library =
            build
                directory
                [
                    pathMap directory
                    "--debug:embedded"
                    "--embed+"
                    if hasSignatureFile then
                        signatureFile
                ]

        let! result = find null null library
        assertFound result
    }

[<Theory>]
[<InlineData("\r\n", true)>]
[<InlineData("\n", true)>]
[<InlineData("\r\n\r\n", false)>]
let ``a downloaded file is used only when it is what was compiled`` (newLine: string, used: bool) =
    task {
        let! library = buildWithSourceLink ()
        let downloaded = Path.ChangeExtension(library, "downloaded")
        File.WriteAllText(downloaded, source.Replace("\r\n", newLine))
        let requested = ResizeArray()

        let download url =
            requested.Add url
            Task.FromResult(SourceLinkResult(SourceLinkResultStatus.Succeeded, downloaded, null))

        let! result = find null (sourceLink download) library
        Assert.Equal<string>([ "https://example.com/repository/Library.fs" ], requested)
        if used then assertFound result else assertNotFound result
    }

[<Fact>]
let ``a Source Link map can have a trailing comma`` () =
    task {
        let! library = buildWithMap """{"documents":{"/_/*":"https://example.com/repository/*",}}"""
        let downloaded = Path.ChangeExtension(library, "downloaded")
        File.WriteAllText(downloaded, source)

        let download _ =
            Task.FromResult(SourceLinkResult(SourceLinkResultStatus.Succeeded, downloaded, null))

        let! result = find null (sourceLink download) library
        assertFound result
    }

let private defaultServers =
    SymbolLocatorSearchFlags.ForceNuGetSymbolServer
    ||| SymbolLocatorSearchFlags.ForceMsftSymbolServer

[<Theory>]
[<InlineData("", true)>]
[<InlineData("TextEditor.AlwaysUseDefaultSymbolServers", false)>]
let ``a PDB that is not with the library comes from a symbol server`` (off: string, asksDefaultServers: bool) =
    task {
        let! library = buildElsewhere [ "--debug:portable"; "--embed+" ]
        let pdb = Path.Combine(createTemporaryDirectory().FullName, "Library.pdb")
        File.Move(Path.ChangeExtension(library, "pdb"), pdb)
        let requested = ResizeArray()

        let options = PdbSourceDocument.readOptions (fun name -> name <> off)

        let! result = findWith options (symbolServers requested pdb) null library

        let flags =
            if asksDefaultServers then
                defaultServers
            else
                SymbolLocatorSearchFlags.None

        Assert.Equal<struct (string * SymbolLocatorSearchFlags)>([ struct ("Library.pdb", flags) ], requested)
        assertFound result
    }

[<Fact>]
let ``no source is looked for when the user turned it off`` () =
    task {
        let! library = build (createTemporaryDirectory().FullName) [ "--debug:embedded"; "--embed+" ]

        let options =
            PdbSourceDocument.readOptions (fun name -> name <> "TextEditor.NavigateToSourceLinkAndEmbeddedSources")

        let! result = findWith options null null library
        assertNotFound result
    }

[<Fact>]
let ``a source that is still on this machine needs no download`` () =
    task {
        let! library = build (createTemporaryDirectory().FullName) [ "--debug:embedded" ]
        let! result = find null null library
        assertFound result
    }

[<Fact>]
let ``cancellation ends the wait for a download`` () =
    task {
        let! library = buildWithSourceLink ()
        let! assembly = reference library
        use cancellation = new CancellationTokenSource()

        let download _ =
            cancellation.Cancel()
            TaskCompletionSource<SourceLinkResult>().Task

        let! _ =
            Assert.ThrowsAnyAsync<OperationCanceledException>(fun () ->
                PdbSourceDocument.tryFindAsync allOn null (sourceLink download) (Seq.head assembly.Contents.Entities)
                |> CancellableTask.startAsTask cancellation.Token)

        ()
    }

[<Fact>]
let ``symbol servers are not asked about a C# library`` () =
    task {
        let! assembly = reference typeof<JToken>.Assembly.Location
        let requested = ResizeArray()

        let! result =
            PdbSourceDocument.tryFindAsync allOn (symbolServers requested "") null (Seq.head assembly.Contents.Entities)
            |> CancellableTask.startWithoutCancellation

        assertNotFound result
        Assert.Empty requested
    }
