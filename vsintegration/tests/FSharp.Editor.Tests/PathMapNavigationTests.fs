// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

/// A library whose build maps its source paths, as DeterministicSourcePaths does: the symbols another
/// project imports from it must still name the files of the workspace.
module FSharp.Editor.Tests.PathMapNavigationTests

open System
open System.Collections
open System.IO
open System.Reflection
open System.Threading
open Xunit
open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks
open FSharp.Compiler.EditorServices
open FSharp.Compiler.Text
open FSharp.Editor.Tests.Helpers
open FSharp.Test.ProjectGeneration

/// As Directory.Build.props would set it: the same map on every project of the solution.
let private pathMap (project: SyntheticProject) =
    [ $"--pathmap:{Path.GetDirectoryName project.ProjectDir}=.\\" ]

let private library =
    let library = SyntheticProject.Create("Library", sourceFile "Library" [])

    { library with
        OtherOptions = pathMap library
    }

let private app =
    let app = SyntheticProject.Create("App", sourceFile "App" [ "Library" ])

    { app with
        DependsOn = [ library ]
        OtherOptions = pathMap app
    }

[<AutoOpen>]
module private Fixture =
    let struct (solution, _) = RoslynTestHelpers.CreateMultiProjectSolution app

let private documentAt (solution: Solution) (path: string) =
    solution.GetDocumentIdsWithFilePath path
    |> Seq.exactlyOne
    |> solution.GetDocument

let private documentOf (project: SyntheticProject) fileId =
    documentAt solution (project.GetFilePath fileId)

let private lastCharacterOf (document: Document) (name: string) =
    let text = document.GetTextAsync(CancellationToken.None).Result.ToString()
    text.IndexOf(name, StringComparison.Ordinal) + name.Length - 1

let private definitionAt (document: Document) (name: string) =
    GoToDefinition(FSharpMetadataAsSourceService()).FindDefinitionAtPosition(document, lastCharacterOf document name)
    |> CancellableTask.runSynchronouslyWithoutCancellation

[<Fact>]
let ``the path map of a project is not applied in the IDE`` () =
    let _, _, _, options =
        (documentOf library "Library").GetFSharpCompilationOptionsAsync "test"
        |> CancellableTask.runSynchronouslyWithoutCancellation

    Assert.DoesNotContain(options.OtherOptions, fun option -> option.StartsWith("--pathmap:", StringComparison.Ordinal))

[<Fact>]
let ``goto definition into a project built with a path map reaches its source`` () =
    match definitionAt (documentOf app "App") "ModuleLibrary.f" with
    | ValueSome(FSharpGoToDefinitionResult.NavigableItem item, _) -> Assert.Equal(library.GetFilePath "Library", item.Document.FilePath)
    | result -> failwith $"expected a navigable item, got %A{result}"

[<Literal>]
let private LibraryFile = @"D:\repo\src\Lib\File.fs"

[<Theory>]
[<InlineData(@".\\src\Lib\File.fs", true, Label = "the separator doubled after the map's replacement, as the compiler writes it")>]
[<InlineData(@"./src/Lib/File.fs", true)>]
[<InlineData(LibraryFile, true)>]
[<InlineData(@"ib\File.fs", false, Label = "the tail of a directory name")>]
[<InlineData(@".\src\Other\File.fs", false)>]
[<InlineData(@".\src\Scratch\..\Lib\File.fs", true)>]
[<InlineData(@".\src\.\Lib\Deep\Deeper\..\..\File.fs", true)>]
[<InlineData(@".\src\Lib\..\File.fs", false)>]
[<InlineData(@"..\src\Lib\File.fs", false, Label = "climbs above its start: a file only from the root, which is not recorded")>]
[<InlineData(@".\Scratch\..\..\src\Lib\File.fs", false, Label = "climbs above its start")>]
let ``a relative name denotes the file whose path ends with the directories it spells`` (fileName: string) (expected: bool) =
    Assert.Equal(expected, fileName |> isTheFileAt LibraryFile)

[<Fact>]
let ``a range a path map left relative names its document, given the assembly declaring it`` () =
    let real = library.GetFilePath "Library"

    let relative =
        $@".\{real.Substring(Path.GetDirectoryName(library.ProjectDir).Length + 1)}"

    let range = Range.mkRange relative Position.pos0 Position.pos0

    let reached name =
        solution.GetDocumentIdsWithFSharpFileName(name, library.Name)

    let documentId =
        solution.TryGetDocumentIdFromFSharpRange(range, declaringAssembly = library.Name)
        |> ValueOption.defaultWith (fun () -> failwith $"no document is named by {relative}")

    Assert.Equal(real, solution.GetDocument(documentId).FilePath)
    Assert.Equal(ValueNone, solution.TryGetDocumentIdFromFSharpRange range)

    for _ in 1..2 do // the second answers come from the solution's cache
        Assert.Equal<DocumentId>([ documentId ], reached relative)
        Assert.Empty(reached @".\Nowhere\Nothing.fs")

/// A solution of bare projects, written `Assembly=path;path|Assembly=path`.
let private bareSolutionOf (projects: string) =
    RoslynTestHelpers.CreateSolution
        [
            for project in projects.Split '|' do
                match project.Split '=' with
                | [| assembly; paths |] ->
                    let id = ProjectId.CreateNewId()

                    ProjectInfo.Create(
                        id,
                        VersionStamp.Default,
                        assembly,
                        assembly,
                        LanguageNames.FSharp,
                        documents =
                            [
                                for path in paths.Split ';' -> RoslynTestHelpers.CreateDocumentInfo id path ""
                            ]
                    )
                | _ -> failwith $"not a project: {project}"
        ]

[<Theory>]
[<InlineData(@"Lib=D:\repo\src\Lib\File.fs", @".\src\Lib\File.fs", @"D:\repo\src\Lib\File.fs")>]
[<InlineData(@"Other=D:\other\src\Lib\File.fs", @".\src\Lib\File.fs", "", Label = "an unrelated file where the source is absent")>]
[<InlineData(@"Other=D:\other\src\Lib\File.fs|Lib=D:\repo\src\Lib\File.fs",
             @".\src\Lib\File.fs",
             @"D:\repo\src\Lib\File.fs",
             Label = "an unrelated file beside the source")>]
[<InlineData(@"Lib=D:\repo\src\Lib\File.fs;D:\repo\copy\src\Lib\File.fs", @".\src\Lib\File.fs", "", Label = "two files of the assembly")>]
[<InlineData(@"Lib=D:\repo\src\Lib\File.fs|Lib=D:\repo\src\Lib\File.fs",
             @".\src\Lib\File.fs",
             @"D:\repo\src\Lib\File.fs;D:\repo\src\Lib\File.fs",
             Label = "the one file in two projects of the assembly, as multi-targeting has it")>]
[<InlineData(@"Lib=D:\repo\src\Lib\File.fs", @".\src\Scratch\..\Lib\.\File.fs", @"D:\repo\src\Lib\File.fs", Label = "an equivalent name")>]
[<InlineData(@"Lib=D:\repo\src\Lib\File.fs", @"..\src\Lib\File.fs", "", Label = "a name that needs the root")>]
[<InlineData(@"Lib=D:\repo\src\Lib\File.fs", @"ib\File.fs", "", Label = "the tail of a directory name")>]
[<InlineData(@"Lib=D:\repo\src\Lib\File.fs", "/home/build/a|b/File.fs", "", Label = "a name this platform cannot spell")>]
let ``a mapped name reaches the one file of the declaring assembly that ends with it``
    (projects: string)
    (name: string)
    (expected: string)
    =
    let solution = bareSolutionOf projects

    let reached =
        solution.GetDocumentIdsWithFSharpFileName(name, "Lib")
        |> Seq.map (fun documentId -> solution.GetDocument(documentId).FilePath)

    Assert.Equal<string>(expected.Split([| ';' |], StringSplitOptions.RemoveEmptyEntries), reached)

/// A binary named like the assembly the reader reads, as a build of it would be.
let private externalBinary =
    lazy
        (let path =
            Path.Combine(Path.GetTempPath(), $"mapped-{Guid.NewGuid():N}", "ExternalLibrary.dll")

         Directory.CreateDirectory(Path.GetDirectoryName path) |> ignore
         File.Copy(typeof<Uri>.Assembly.Location, path)
         path)

/// The files a mapped name reaches for a reader of `ExternalLibrary.dll` that has a file `D:\reader\Library.fs` of its
/// own, among the projects written `Assembly=path|Assembly=path`.
let private reachedByReader (projects: string) (name: string) =
    let readerId = ProjectId.CreateNewId()

    let reader =
        ProjectInfo.Create(
            readerId,
            VersionStamp.Default,
            "Reader",
            "Reader",
            LanguageNames.FSharp,
            documents = [ RoslynTestHelpers.CreateDocumentInfo readerId @"D:\reader\Library.fs" "" ],
            metadataReferences = [ MetadataReference.CreateFromFile externalBinary.Value :> MetadataReference ]
        )

    let others =
        [
            for project in projects.Split([| '|' |], StringSplitOptions.RemoveEmptyEntries) do
                match project.Split '=' with
                | [| assembly; path |] ->
                    let id = ProjectId.CreateNewId()

                    ProjectInfo.Create(
                        id,
                        VersionStamp.Default,
                        assembly,
                        assembly,
                        LanguageNames.FSharp,
                        documents = [ RoslynTestHelpers.CreateDocumentInfo id path "" ]
                    )
                | _ -> failwith $"not a project: {project}"
        ]

    let solution = RoslynTestHelpers.CreateSolution(reader :: others)

    solution.GetDocumentIdsWithFSharpFileName(name, readBy = solution.GetProject readerId)
    |> Seq.map (fun documentId -> solution.GetDocument(documentId).FilePath)

[<Theory>]
[<InlineData("", @".\Library.fs", "", Label = "the reader's own file is on disk under its own path, never named by a path map")>]
[<InlineData(@"ExternalLibrary=D:\lib\Library.fs",
             @".\Library.fs",
             @"D:\lib\Library.fs",
             Label = "the source of the binary the reader takes, though its own file ends the same")>]
[<InlineData(@"Another=D:\lib\Library.fs", @".\Library.fs", "", Label = "a project of an assembly the reader does not take as a binary")>]
let ``a mapped name a reader meets reaches the source of a binary it takes only`` (projects: string) (name: string) (expected: string) =
    Assert.Equal<string>(expected.Split([| ';' |], StringSplitOptions.RemoveEmptyEntries), reachedByReader projects name)

let private declarations =
    "type Kind =\n    | A\n    | B\n\ntype Shape =\n    /// <param name=\"radius\">The radius.</param>\n    | Circle of radius: float\n"

/// Compiled from its own directory with the path map DeterministicSourcePaths gives: its files are named
/// `.\FileLibrary.fsi` and `.\FileLibrary.fs`.
let private mappedLibrary =
    SyntheticProject.Create(
        "External",
        { sourceFile "Library" [] with
            SignatureFile =
                Custom
                    $"{declarations}\nval value: int\n\ntype Plain =\n    new: unit -> Plain\n\ntype Alias = Plain\n\ntype Pair =\n    new: int * int -> Pair\n    new: int -> Pair\n\ntype PairAlias = Pair"
            Source =
                $"{declarations}\nlet value = 42\n\ntype Plain() = class end\n\ntype Alias = Plain\n\ntype Pair(x: int, y: int) =\n    new(x) = Pair(x, x)\n    member _.Sum = x + y\n\ntype PairAlias = Pair"
        }
    )

let private mappedAssembly =
    Path.Combine(mappedLibrary.ProjectDir, "bin", $"{mappedLibrary.Name}.dll")

/// References the assembly, never the project it was built from.
let private consumer =
    { SyntheticProject.Create(
          "Consumer",
          { sourceFile "App" [] with
              SignatureFile = Custom $"val result: int\nval kind: {mappedLibrary.Name}.ModuleLibrary.Kind"
              Source =
                  $"let result = {mappedLibrary.Name}.ModuleLibrary.value\nlet kind = {mappedLibrary.Name}.ModuleLibrary.Kind.A\nlet private circle = {mappedLibrary.Name}.ModuleLibrary.Circle(radius = 1.0)\nlet private isA = kind.IsA\nlet private plain = {mappedLibrary.Name}.ModuleLibrary.Alias()\nlet private pair = {mappedLibrary.Name}.ModuleLibrary.PairAlias(1, 2)"
          }
      ) with
        OtherOptions = [ $"-r:{mappedAssembly}" ]
    }

/// A file of the library's name with a `value` on the library's line: the false match a wrong lookup would reach.
let private unrelated =
    SyntheticProject.Create(
        "Unrelated",
        { sourceFile "Library" [] with
            Source = $"{declarations}\nlet value = 99"
        }
    )

/// Another build of an assembly named as the library is: it declares other names at the library's places.
let private otherBuild =
    let otherDeclarations = declarations.Replace("Kind", "Mode")

    { SyntheticProject.Create(
          "Other",
          { sourceFile "Library" [] with
              Source = $"{otherDeclarations}\nlet other = 42"
          }
      ) with
        Name = mappedLibrary.Name
    }

let private buildMappedAssembly =
    lazy
        (let options = mappedLibrary.GetProjectOptions(mappedLibrary.SaveAndCheck())
         Directory.CreateDirectory(Path.GetDirectoryName mappedAssembly) |> ignore

         File.WriteAllLines(
             Path.Combine(mappedLibrary.ProjectDir, "build.rsp"),
             [
                 "--target:library"
                 $"--pathmap:{mappedLibrary.ProjectDir}=."
                 $"-o:{mappedAssembly}"
                 yield! options.OtherOptions
                 yield! options.SourceFiles
             ]
         )

         let exitCode, output, errors =
             TestFramework.Commands.executeProcess TestFramework.initialConfig.FSC "@build.rsp" mappedLibrary.ProjectDir

         Assert.True((exitCode = 0), $"fsc exited with {exitCode}:\n{output}\n{errors}"))

let private createSolutionWith (projects: SyntheticProject list) =
    buildMappedAssembly.Force()

    let root =
        { SyntheticProject.Create("Root", sourceFile "Root" []) with
            DependsOn = consumer :: projects
        }

    let struct (solution, _) = RoslynTestHelpers.CreateMultiProjectSolution root
    solution

let private withSource = lazy (createSolutionWith [ mappedLibrary ])
let private withoutSource = lazy (createSolutionWith [ unrelated ])
let private withOtherBuild = lazy (createSolutionWith [ otherBuild ])

let private mappedSolution (sourceLoaded: bool) =
    (if sourceLoaded then withSource else withoutSource).Value

let private consumerIn (solution: Solution) =
    documentAt solution (consumer.GetFilePath "App")

[<Theory>]
[<InlineData(false, "ModuleLibrary.value", Label = "only an unrelated file ends as the mapped name does")>]
[<InlineData(true, "ModuleLibrary.Kind", Label = "the mapped source gives no location: a type is declared in the signature only")>]
let ``goto definition into a mapped assembly stays external where`` (sourceLoaded: bool) (name: string) =
    match definitionAt (consumerIn (mappedSolution sourceLoaded)) name with
    | ValueSome(FSharpGoToDefinitionResult.ExternalAssembly _, _) -> ()
    | result -> failwith $"expected the external assembly, got %A{result}"

[<Theory>]
[<InlineData(false, "ModuleLibrary.value", "value", Label = "from an implementation file, to the implementation")>]
[<InlineData(true, "ModuleLibrary.Kind", "Kind", Label = "from a signature file, to the signature")>]
[<InlineData(false, "kind.IsA", "A", Label = "a union case tester, to its case")>]
[<InlineData(false, "ModuleLibrary.Alias", "Plain", Label = "a constructor called through an abbreviation, to the type it abbreviates")>]
[<InlineData(false, "ModuleLibrary.PairAlias", "Pair", Label = "one of several constructors called through an abbreviation")>]
let ``goto definition into a mapped assembly reaches the file of the origin's kind``
    (fromSignature: bool)
    (name: string)
    (expected: string)
    =
    let origin, destination =
        if fromSignature then
            consumer.GetSignatureFilePath "App", mappedLibrary.GetSignatureFilePath "Library"
        else
            consumer.GetFilePath "App", mappedLibrary.GetFilePath "Library"

    match definitionAt (documentAt withSource.Value origin) name with
    | ValueSome(FSharpGoToDefinitionResult.NavigableItem item, _) ->
        Assert.Equal(destination, item.Document.FilePath)
        Assert.Equal(expected, item.Document.GetTextAsync(CancellationToken.None).Result.ToString(item.SourceSpan))
    | result -> failwith $"expected a navigable item, got %A{result}"

let private libraryValue = [ mappedLibrary.Name; "ModuleLibrary"; "value" ]

let private declarationOf (names: string list) (solution: Solution) =
    let document = consumerIn solution
    let position = lastCharacterOf document (String.concat "." names)
    let text = document.GetTextAsync(CancellationToken.None).Result
    let line = text.Lines.GetLineFromPosition(position).ToString()
    let linePosition = text.Lines.GetLinePosition position

    let _, checkResults =
        document.GetFSharpParseAndCheckResultsAsync "test"
        |> CancellableTask.runSynchronouslyWithoutCancellation

    let symbolUse =
        checkResults.GetSymbolUseAtLocation(linePosition.Line + 1, linePosition.Character + 1, line, names)
        |> Option.defaultWith (fun () -> failwith $"the consumer does not use %A{names}")

    match checkResults.GetDeclarationLocation(linePosition.Line + 1, linePosition.Character + 1, line, names, false) with
    | FindDeclResult.DeclFound range -> struct (range, symbolUse.Symbol)
    | result -> failwith $"expected the declaration of %A{names}, got %A{result}"

let private declarationSpans (solution: Solution) =
    let struct (range, symbol) = declarationOf libraryValue solution

    FSharpFindUsagesService.rangeToDocumentSpans (solution, range, "value", symbol)
    |> CancellableTask.runSynchronouslyWithoutCancellation

[<Fact>]
let ``find all references reports a mapped declaration only in the source of its own assembly`` () =
    Assert.Empty(declarationSpans withoutSource.Value)
    Assert.Empty(declarationSpans withOtherBuild.Value)

    let span = declarationSpans withSource.Value |> Array.exactlyOne
    Assert.Equal(mappedLibrary.GetFilePath "Library", span.Document.FilePath)

/// What the declaration reported for `name` spells in its source, empty for one that cannot be opened, and the number of
/// references.
let private findReferences (solution: Solution) (name: string) =
    let context, definitions, references =
        FindReferencesTests.FindReferences.getContext ()

    let document = consumerIn solution

    FSharpFindUsagesService.findReferencedSymbolsAsync (document, lastCharacterOf document name, context, true, "test")
    |> CancellableTask.runSynchronouslyWithoutCancellation

    let property (name: string) (value: obj) =
        value.GetType().GetProperty(name, BindingFlags.Instance ||| BindingFlags.Public ||| BindingFlags.NonPublic).GetValue value

    let declared =
        Seq.exactlyOne definitions
        |> property "RoslynDefinitionItem"
        |> property "SourceSpans"
        :?> IEnumerable
        |> Seq.cast<obj>
        |> Seq.map (fun span ->
            let document = span |> property "Document" :?> Document
            let span = span |> property "SourceSpan" :?> TextSpan
            document.GetTextAsync(CancellationToken.None).Result.ToString span)
        |> String.concat ";"

    struct (declared, references.Count)

[<Theory>]
[<InlineData(false, "", 1, Label = "the assembly and the consumer's use; an unrelated file ending as the name does is left out")>]
[<InlineData(true, "value", 3, Label = "the library's own two uses too: the project holding the assembly as a file is searched")>]
let ``find all references on a mapped symbol reports`` (sourceLoaded: bool) (declared: string) (references: int) =
    Assert.Equal(struct (declared, references), findReferences (mappedSolution sourceLoaded) "ModuleLibrary.value")

[<Theory>]
[<InlineData("kind.IsA", "A", Label = "a union case tester")>]
[<InlineData("ModuleLibrary.Alias", "Plain", Label = "a constructor called through an abbreviation")>]
[<InlineData("ModuleLibrary.PairAlias", "Pair", Label = "one of several constructors called through an abbreviation")>]
let ``find all references reports a mapped declaration that spells another name`` (name: string) (expected: string) =
    let struct (declared, _) = findReferences withSource.Value name
    Assert.Equal(expected, declared)

[<Fact>]
let ``a quick info link reaches the mapped source of an assembly the project reads`` () =
    let isLink (names: string list) (solution: Solution) =
        let struct (range, _) = declarationOf names solution

        FSharpNavigation(FSharpMetadataAsSourceService(), consumerIn solution, Range.rangeStartup).IsTargetValid(range, List.last names)

    Assert.True(isLink libraryValue withSource.Value)
    Assert.True(isLink [ "kind"; "IsA" ] withSource.Value)
    Assert.False(isLink libraryValue withoutSource.Value)
    Assert.False(isLink libraryValue withOtherBuild.Value)

[<Fact>]
let ``goto definition into a mapped assembly stays external where another build of it declares other names there`` () =
    match definitionAt (consumerIn withOtherBuild.Value) "ModuleLibrary.value" with
    | ValueSome(FSharpGoToDefinitionResult.ExternalAssembly _, _) -> ()
    | result -> failwith $"expected the external assembly, got %A{result}"

[<Fact>]
let ``renaming a named field through a mapped assembly renames the library's param tag`` () =
    let document = consumerIn withSource.Value

    let info =
        InlineRenameService().GetRenameInfoAsync(document, lastCharacterOf document "radius", CancellationToken.None).Result

    let locations =
        info.FindRenameLocationsAsync(false, false, CancellationToken.None).Result

    let renamed =
        locations.GetReplacementsAsync("size", CancellationToken.None).Result.NewSolution

    for path in
        [
            mappedLibrary.GetSignatureFilePath "Library"
            mappedLibrary.GetFilePath "Library"
        ] do
        let text =
            (documentAt renamed path).GetTextAsync(CancellationToken.None).Result.ToString()

        Assert.Contains("<param name=\"size\">", text)
        Assert.Contains("Circle of size: float", text)

[<Fact>]
let ``find all references on a mapped symbol leaves out a C# project that reads the same assembly`` () =
    // Its own solution: the workspace gets a project the other tests must not search.
    let solution = createSolutionWith [ mappedLibrary ]

    let cSharpReader =
        ProjectInfo.Create(
            ProjectId.CreateNewId(),
            VersionStamp.Default,
            "CSharpReader",
            "CSharpReader",
            LanguageNames.CSharp,
            metadataReferences = [ MetadataReference.CreateFromFile mappedAssembly :> MetadataReference ]
        )

    let workspace = solution.Workspace :?> AdhocWorkspace
    workspace.AddProject cSharpReader |> ignore

    Assert.Equal(struct ("value", 3), findReferences workspace.CurrentSolution "ModuleLibrary.value")
