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
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.Editor.FindUsages
open Microsoft.CodeAnalysis.Text
open FSharp.Compiler.Text
open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks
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

let private lastCharacterOf (document: Document) (snippet: string) =
    let text = document.GetTextAsync(CancellationToken.None).Result.ToString()
    let start = text.IndexOf(snippet, StringComparison.Ordinal)
    Assert.True(start >= 0, $"{document.Name} does not contain '{snippet}'")
    start + snippet.Length - 1

/// The file F12 opens from the last character of the snippet and what it selects there; two empty strings for metadata.
let private definitionAt (document: Document) (snippet: string) =
    let result =
        GoToDefinition(FSharpMetadataAsSourceService()).FindDefinitionAtPosition(document, lastCharacterOf document snippet)
        |> CancellableTask.runSynchronouslyWithoutCancellation

    match result with
    | ValueSome(FSharpGoToDefinitionResult.NavigableItem item, _) ->
        struct (item.Document.FilePath, item.Document.GetTextAsync(CancellationToken.None).Result.ToString item.SourceSpan)
    | ValueSome(FSharpGoToDefinitionResult.ExternalAssembly _, _) -> struct ("", "")
    | ValueNone -> failwith $"F12 on '{snippet}' goes nowhere"

/// What each place a definition item leads to spells in its source, after its file and line.
let private spellingsOf (definition: obj) =
    let property (name: string) (value: obj) =
        value.GetType().GetProperty(name, BindingFlags.Instance ||| BindingFlags.Public ||| BindingFlags.NonPublic).GetValue value

    definition |> property "RoslynDefinitionItem" |> property "SourceSpans" :?> IEnumerable
    |> Seq.cast<obj>
    |> Seq.map (fun span ->
        let document = span |> property "Document" :?> Document
        let text = document.GetTextAsync(CancellationToken.None).Result
        let span = span |> property "SourceSpan" :?> TextSpan
        struct ($"{Path.GetFileName document.FilePath}:{text.Lines.GetLineFromPosition(span.Start).LineNumber}", text.ToString span))

/// What Go To Implementation finds.
let private implementationsAt (document: Document) (snippet: string) =
    let context, definitions, _ = FindReferencesTests.FindReferences.getContext ()
    let service = FSharpFindUsagesService() :> IFSharpFindUsagesService
    service.FindImplementationsAsync(document, lastCharacterOf document snippet, context).Wait()

    definitions |> Seq.collect spellingsOf |> Seq.sort |> Seq.toArray

/// What the declaration that Find All References reports spells in its source, empty for metadata, and the number of references.
let private referencesAt (document: Document) (snippet: string) =
    let context, definitions, references =
        FindReferencesTests.FindReferences.getContext ()

    FSharpFindUsagesService.findReferencedSymbolsAsync (document, lastCharacterOf document snippet, context, "test")
    |> CancellableTask.runSynchronouslyWithoutCancellation

    let declared =
        Seq.exactlyOne definitions
        |> spellingsOf
        |> Seq.map (fun struct (_, text) -> text)
        |> String.concat ";"

    struct (declared, references.Count)

[<Fact>]
let ``the path map of a project is not applied in the IDE`` () =
    let _, _, _, options =
        (documentAt solution (library.GetFilePath "Library")).GetFSharpCompilationOptionsAsync "test"
        |> CancellableTask.runSynchronouslyWithoutCancellation

    Assert.DoesNotContain(options.OtherOptions, fun option -> option.StartsWith("--pathmap:", StringComparison.Ordinal))

[<Fact>]
let ``goto definition into a project built with a path map reaches its source`` () =
    let struct (file, _) =
        definitionAt (documentAt solution (app.GetFilePath "App")) "ModuleLibrary.f"

    Assert.Equal(library.GetFilePath "Library", file)

[<Theory>]
[<InlineData(@".\src\Lib\File.fs", @"\src\Lib\File.fs")>]
[<InlineData(@".\\src\Lib\File.fs",
             @"\src\Lib\File.fs",
             Label = "the separator doubled after the map's replacement, as the compiler writes it")>]
[<InlineData("./src/Lib/File.fs", @"\src\Lib\File.fs")>]
[<InlineData(@"src\Scratch\..\Lib\.\File.fs", @"\src\Lib\File.fs")>]
[<InlineData("/_/src/Lib/File.fs", @"\src\Lib\File.fs", Label = "the source root that DeterministicSourcePaths writes")>]
[<InlineData(@"D:\_1\src\Lib\File.fs", @"\src\Lib\File.fs", Label = "a second source root, as the compiler reads it back")>]
let ``a mapped name ends a path from a separator on`` (fileName: string) (expected: string) =
    Assert.Equal(expected, pathMappedTail fileName)

let private assemblyOf (library: SyntheticProject) =
    Path.Combine(library.ProjectDir, "bin", $"{library.Name}.dll")

/// `Signed` has a signature file, `Library` declares every kind of symbol.
let private externalLibrary () =
    let shape = "type Shape =\n    | Circle\n    | Square\n"

    let library =
        SyntheticProject.Create(
            "External",
            { sourceFile "Signed" [] with
                SignatureFile = Custom $"{shape}\nval area: int"
                Source = $"{shape}\nlet helper = 1\n\nlet area = 42"
            },
            { sourceFile "Library" [] with
                Source =
                    """type Plain() = class end
type Alias = Plain
type Pair(x: int, y: int) =
    new(x) = Pair(x, x)
    member _.Sum = x + y
    member _.``odd name`` = 1
type PairAlias = Pair
type Kind =
    | A
    | B of size: int
type Record = { Field: int }
type MarkAttribute() = inherit System.Attribute()
exception Failed of reason: string
let value = 42
let ``quoted value`` = value
let (|Even|Odd|) n = if n % 2 = 0 then Even else Odd
let (++) a b = a + b
let ( *+ ) a b = a + b
module Inner =
    let deep = 1
type IArea =
    abstract Area: int
type Base() =
    abstract Speak: unit -> int
    default _.Speak() = 0
type Derived() =
    inherit Base()
    override _.Speak() = 1
    interface IArea with
        member _.Area = 1
type Leaf() =
    inherit Derived()
    override _.Speak() = 2"""
            }
        )

    { library with
        OtherOptions = [ $"-o:{assemblyOf library}" ]
    }

/// References the assembly, never the project it was built from.
let private consumerOf (library: SyntheticProject) =
    let source =
        """open External.ModuleLibrary
module Lib = External.ModuleLibrary
let shape = External.ModuleSigned.Circle
let area = External.ModuleSigned.area
let typed: External.ModuleSigned.Shape = shape
let viaAbbreviation = Lib.value
let quoted = ``quoted value``
let plain = Alias()
let annotated: Alias = plain
let pair = PairAlias(1, 2)
let single = PairAlias(1)
let sum = pair.Sum
let odd = pair.``odd name``
let kind = Kind.A
let isA = kind.IsA
let sized = Kind.B(size = 1)
let record = { Field = 1 }
let field = record.Field
[<Mark>]
let marked = 1
let failed () = raise (Failed "")
let parity = match 1 with Even -> 1 | Odd -> 2
let plus = 1 ++ 2
let star = 1 *+ 2
let deep = Inner.deep
let area: IArea = Derived()
let measured = area.Area
let spoken = Derived().Speak()
type Own() =
    interface IArea with
        member _.Area = 3"""

    { SyntheticProject.Create(
          "Consumer",
          { sourceFile "App" [] with
              Source = source.Replace("External.", $"{library.Name}.")
          },
          { sourceFile "Api" [] with
              SignatureFile = Custom $"val shape: {library.Name}.ModuleSigned.Shape"
              Source = $"let shape = {library.Name}.ModuleSigned.Circle"
          }
      ) with
        OtherOptions = [ $"-r:{assemblyOf library}" ]
    }

let private mappedLibrary, unmappedLibrary = externalLibrary (), externalLibrary ()

let private mappedConsumer, unmappedConsumer =
    consumerOf mappedLibrary, consumerOf unmappedLibrary

/// A file named as the library's is, which declares another name where the library declares `value`.
let private otherSource () =
    SyntheticProject.Create(
        "Unrelated",
        { sourceFile "Library" [] with
            Source = String.replicate 13 "\n" + "let other = 42"
        }
    )

let private build (library: SyntheticProject) (options: string list) =
    let projectOptions = library.GetProjectOptions(library.SaveAndCheck())
    let assembly = assemblyOf library
    Directory.CreateDirectory(Path.GetDirectoryName assembly) |> ignore

    File.WriteAllLines(
        Path.Combine(library.ProjectDir, "build.rsp"),
        [
            "--target:library"
            $"-o:{assembly}"
            yield! options
            yield! projectOptions.OtherOptions
            yield! projectOptions.SourceFiles
        ]
    )

    let exitCode, output, errors =
        TestFramework.Commands.executeProcess TestFramework.initialConfig.FSC "@build.rsp" library.ProjectDir

    Assert.True((exitCode = 0), $"fsc exited with {exitCode}:\n{output}\n{errors}")

let private solutionOf (consumer: SyntheticProject) (others: SyntheticProject list) =
    let root =
        { SyntheticProject.Create("Root", sourceFile "Root" []) with
            DependsOn = consumer :: others
        }

    let struct (solution, _) = RoslynTestHelpers.CreateMultiProjectSolution root
    solution

let private buildMapped =
    lazy (build mappedLibrary [ $"--pathmap:{mappedLibrary.ProjectDir}=." ])

/// The consumer of the mapped assembly in a solution with the given projects.
let private mappedSolutionWith (others: SyntheticProject list) =
    buildMapped.Force()
    solutionOf mappedConsumer others

let private appIn (solution: Solution) =
    documentAt solution (mappedConsumer.GetFilePath "App")

let private mapped = lazy (mappedSolutionWith [ mappedLibrary ])

let private unmappedApp =
    lazy
        (build unmappedLibrary []
         documentAt (solutionOf unmappedConsumer [ unmappedLibrary ]) (unmappedConsumer.GetFilePath "App"))

[<Theory>]
[<InlineData("= Lib", "ModuleLibrary", Label = "a module, used through an abbreviation")>]
[<InlineData("Lib.value", "value")>]
[<InlineData("quoted value", "``quoted value``")>]
[<InlineData("plain = Alias", "Plain", Label = "a constructor called through an abbreviation")>]
[<InlineData("annotated: Alias", "Alias", Label = "the abbreviation itself")>]
[<InlineData("pair = PairAlias", "Pair", Label = "one of several constructors called through an abbreviation")>]
[<InlineData("single = PairAlias", "new", Label = "an explicit constructor called through an abbreviation")>]
[<InlineData("pair.Sum", "Sum")>]
[<InlineData("odd name", "``odd name``")>]
[<InlineData("= Kind", "Kind")>]
[<InlineData("Kind.A", "A")>]
[<InlineData("kind.IsA", "A", Label = "a union case tester")>]
[<InlineData("(size", "size", Label = "a named union field")>]
[<InlineData("{ Field", "Field")>]
[<InlineData("record.Field", "Field")>]
[<InlineData("[<Mark", "MarkAttribute", Label = "an attribute, used without its suffix")>]
[<InlineData("raise (Failed", "Failed")>]
[<InlineData("with Even", "|Even|Odd|", Label = "an active pattern case")>]
[<InlineData("1 ++", "++")>]
[<InlineData("1 *+", "*+")>]
[<InlineData("= Inner", "Inner")>]
[<InlineData("Inner.deep", "deep")>]
let ``a symbol of a mapped assembly leads where it does without the map`` (snippet: string) (declared: string) =
    let mappedApp, unmappedApp = appIn mapped.Value, unmappedApp.Value

    Assert.Equal(struct (unmappedLibrary.GetFilePath "Library", declared), definitionAt unmappedApp snippet)
    Assert.Equal(struct (mappedLibrary.GetFilePath "Library", declared), definitionAt mappedApp snippet)

    let struct (reported, _) as references = referencesAt mappedApp snippet
    Assert.NotEqual<string>("", reported)
    Assert.Equal(referencesAt unmappedApp snippet, references)

[<Theory>]
[<InlineData("area: IArea", "Own;Derived;Leaf")>]
[<InlineData("area.Area", "Area;Area")>]
[<InlineData("Derived().Speak", "Speak", Label = "an override, whose own overrides are asked for")>]
let ``goto implementation finds in a mapped assembly what it finds without the map`` (snippet: string) (expected: string) =
    let found = implementationsAt (appIn mapped.Value) snippet

    Assert.Equal(expected, found |> Seq.map (fun struct (_, text) -> text) |> String.concat ";")
    Assert.Equal<struct (string * string)>(implementationsAt unmappedApp.Value snippet, found)

[<Fact>]
let ``an assembly built with DeterministicSourcePaths leads to its source`` () =
    let library = externalLibrary ()
    let consumer = consumerOf library

    build
        library
        [
            $"--pathmap:{Path.GetDirectoryName library.ProjectDir}{Path.DirectorySeparatorChar}=/_/"
        ]

    let solution = solutionOf consumer [ library ]
    let app = documentAt solution (consumer.GetFilePath "App")

    Assert.Equal(struct (library.GetFilePath "Library", "value"), definitionAt app "Lib.value")
    Assert.Equal(struct (library.GetFilePath "Signed", "area"), definitionAt app "ModuleSigned.area")
    Assert.Equal(referencesAt unmappedApp.Value "Lib.value", referencesAt app "Lib.value")

[<Fact>]
let ``goto definition into a mapped assembly prefers the file of the origin's kind`` () =
    let app = appIn mapped.Value

    let signature = documentAt mapped.Value (mappedConsumer.GetSignatureFilePath "Api")

    let signedSignature = mappedLibrary.GetSignatureFilePath "Signed"

    Assert.Equal(struct (mappedLibrary.GetFilePath "Signed", "area"), definitionAt app "ModuleSigned.area")
    Assert.Equal(struct (signedSignature, "Shape"), definitionAt signature "ModuleSigned.Shape")
    // Of a type the assembly records only the place in the signature.
    Assert.Equal(struct (signedSignature, "Shape"), definitionAt app "ModuleSigned.Shape")

[<Theory>]
[<InlineData(false, Label = "a file of another assembly that ends as the mapped name does")>]
[<InlineData(true, Label = "another build of an assembly of the same name")>]
let ``a mapped assembly stays external where the solution only has`` (sameAssembly: bool) =
    let other = otherSource ()

    let app =
        [
            if sameAssembly then
                { other with Name = mappedLibrary.Name }
            else
                other
        ]
        |> mappedSolutionWith
        |> appIn

    Assert.Equal(struct ("", ""), definitionAt app "Lib.value")
    Assert.Equal(struct ("", 1), referencesAt app "Lib.value")

[<Fact>]
let ``find all references survives a file name this platform cannot spell`` () =
    let library =
        SyntheticProject.Create(
            "Foreign",
            { sourceFile "Library" [] with
                Source = "let value = 42"
            }
        )

    let consumer =
        { SyntheticProject.Create(
              "Consumer",
              { sourceFile "App" [] with
                  Source = $"let used = {library.Name}.ModuleLibrary.value"
              }
          ) with
            OtherOptions = [ $"-r:{assemblyOf library}" ]
        }

    build library [ $"--pathmap:{library.ProjectDir}=/home/build/a|b" ]

    let app = documentAt (solutionOf consumer [ library ]) (consumer.GetFilePath "App")

    // The second is the declaration, which nothing tells from a use.
    Assert.Equal(struct ("", 2), referencesAt app "ModuleLibrary.value")

/// The consumer in a solution of its own, which got one more project.
let private appBeside (project: ProjectInfo) =
    let workspace = (mappedSolutionWith [ mappedLibrary ]).Workspace :?> AdhocWorkspace

    workspace.AddProject project |> ignore
    appIn workspace.CurrentSolution

/// One more project of the library's assembly, with the library's source at the path.
let private sameAssemblyWith (path: string) =
    let id = ProjectId.CreateNewId()
    let source = File.ReadAllText(mappedLibrary.GetFilePath "Library")

    ProjectInfo.Create(
        id,
        VersionStamp.Default,
        "Other target framework",
        mappedLibrary.Name,
        LanguageNames.FSharp,
        documents =
            [
                DocumentInfo.Create(DocumentId.CreateNewId id, "Generated.fs") // has no path
                RoslynTestHelpers.CreateDocumentInfo id path source
            ]
    )

[<Fact>]
let ``a file that several target frameworks of the assembly share is one file`` () =
    let path = mappedLibrary.GetFilePath "Library"
    Assert.Equal(struct (path, "value"), definitionAt (appBeside (sameAssemblyWith path)) "Lib.value")

[<Fact>]
let ``a mapped name that two files of the assembly end with stays external`` () =
    let copy = Path.Combine(mappedLibrary.ProjectDir, "copy", "FileLibrary.fs")
    Assert.Equal(struct ("", ""), definitionAt (appBeside (sameAssemblyWith copy)) "Lib.value")

[<Fact>]
let ``find all references searches the library and every F# project that reads the assembly`` () =
    let app =
        ProjectInfo.Create(
            ProjectId.CreateNewId(),
            VersionStamp.Default,
            "CSharpReader",
            "CSharpReader",
            LanguageNames.CSharp,
            metadataReferences =
                [
                    MetadataReference.CreateFromFile(assemblyOf mappedLibrary) :> MetadataReference
                ]
        )
        |> appBeside

    // The consumer's use and the one inside the library.
    Assert.Equal(struct ("value", 2), referencesAt app "Lib.value")
