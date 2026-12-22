// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

/// A shared file can mean different things in two target-framework instances with no change to its own
/// text, so a search has to cover each instance.
module FSharp.Editor.Tests.MultiTargetFindReferencesTests

open System
open System.IO
open System.Threading

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.ExternalAccess.FSharp.Editor.FindUsages
open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Text
open FSharp.Editor.Tests.Helpers
open FSharp.Test.ProjectGeneration

open Xunit

let private noExtraDefines = { Defines = []; ExcludedFileIds = [] }

let private documentIn (solution: Solution) (projectId: ProjectId) path =
    solution.GetDocumentIdsWithFilePath path
    |> Seq.find (fun id -> id.ProjectId = projectId)
    |> solution.GetDocument

let private lineOf (text: string) (position: int) =
    (text |> Seq.take position |> Seq.filter ((=) '\n') |> Seq.length) + 1

/// Distinct, because each instance that compiles a file reports its uses in its own document.
let private usesOf (document: Document) position =
    let sourceText = document.GetTextAsync(CancellationToken.None).Result
    let textLine = sourceText.Lines.GetLineFromPosition position
    let fcsLine = Line.fromZ (sourceText.Lines.GetLinePosition position).Line

    let lexerSymbol =
        Tokenizer.getSymbolAtPosition (
            document.Id,
            sourceText,
            position,
            document.FilePath,
            [],
            SymbolLookupKind.Greedy,
            false,
            false,
            None,
            CancellationToken.None
        )
        |> Option.defaultWith (fun () -> failwith "symbol not found")

    let _, checkFileResults =
        document.GetFSharpParseAndCheckResultsAsync "MultiTargetFindReferences"
        |> CancellableTask.runSynchronouslyWithoutCancellation

    let symbolUse =
        checkFileResults.GetSymbolUseAtLocation(fcsLine, lexerSymbol.Ident.idRange.EndColumn, textLine.ToString(), lexerSymbol.FullIsland)
        |> Option.defaultWith (fun () -> failwith "symbol use not found")

    SymbolHelpers.getSymbolUsesInSolution (symbolUse, checkFileResults, document, RelatedSymbolUseKind.AllInCode)
    |> CancellableTask.runSynchronouslyWithoutCancellation
    |> Seq.collect (fun (KeyValue(documentId, ranges)) ->
        let path = document.Project.Solution.GetDocument(documentId).FilePath
        ranges |> Seq.map (fun range -> path, range.StartLine))
    |> Seq.distinct
    |> Seq.sort
    |> Seq.toList

let private referencesFound (document: Document) position =
    let context, _, foundReferences = FindReferencesTests.FindReferences.getContext ()

    (FSharpFindUsagesService() :> IFSharpFindUsagesService).FindReferencesAsync(document, position, context).Wait()

    foundReferences.Count

let private api (name: string) (members: string) =
    let project =
        SyntheticProject.Create(
            name,
            { sourceFile "Api" [] with
                Source = $"namespace Api\n\ntype Widget() =\n    member _.Other = 0\n{members}"
            }
        )

    { project with AutoAddModules = false }

let private apiOld = api "ApiOld" ""
let private apiNew = api "ApiNew" "    member _.ReadValue() = 7\n"

let private build (api: SyntheticProject) =
    let checker = api.SaveAndCheck()
    let options = api.GetProjectOptions checker

    let diagnostics, error =
        checker.Compile
            [|
                "fsc.exe"
                yield! options.OtherOptions
                "--target:library"
                $"-o:{api.OutputFilename}"
                yield! options.SourceFiles
            |]
        |> Async.RunSynchronously

    Assert.True(File.Exists api.OutputFilename, $"%A{diagnostics} %A{error}")

/// With the older `Api`, `Widget().ReadValue()` calls the extension method below; with the newer one the
/// instance member wins and the extension is never called.
let private extension =
    { SyntheticProject.Create(
          "ReadValueConsumer",
          { sourceFile "Use" [] with
              ExtraSource =
                  seq {
                      "open Api"
                      "open System.Runtime.CompilerServices"
                      ""
                      "[<Extension>]"
                      "type WidgetExtensions ="
                      "    [<Extension>]"
                      "    static member ReadValue(_: Widget) = 42"
                      ""
                      "let output = Widget().ReadValue()"
                  }
                  |> String.concat "\n"
          }
      ) with
        OtherOptions = [ $"-r:{apiOld.OutputFilename}" ]
    }

let private extensionPath = extension.GetFilePath "Use"

let private extensionInstances =
    lazy
        (build apiOld
         build apiNew

         let struct (solution, ids) =
             RoslynTestHelpers.CreateMultiTargetSolution(extension, [ noExtraDefines; noExtraDefines ])

         let olderId, newerId =
             match ids with
             | [ older; newer ] -> older, newer
             | _ -> failwith "two instances expected"

         // The options manager takes `-r:` from the Roslyn project, not from the command line.
         let newerReferences: MetadataReference list =
             [
                 for reference in solution.GetProject(newerId).MetadataReferences do
                     match reference with
                     | :? PortableExecutableReference as portable when portable.FilePath = apiOld.OutputFilename ->
                         MetadataReference.CreateFromFile apiNew.OutputFilename
                     | _ -> reference
             ]

         // It also reads the workspace's current solution, so a forked one would not be seen.
         Assert.True(solution.Workspace.TryApplyChanges(solution.WithProjectMetadataReferences(newerId, newerReferences)))

         struct (solution.Workspace.CurrentSolution, olderId, newerId))

let private extensionText =
    lazy
        (extensionInstances.Force() |> ignore
         File.ReadAllText extensionPath)

let private extensionDeclaration =
    lazy (extensionText.Value.IndexOf("ReadValue(_", StringComparison.Ordinal))

let private extensionDocument instance =
    let struct (solution, olderId, newerId) = extensionInstances.Value
    documentIn solution (if instance = 0 then olderId else newerId) extensionPath

[<Theory>]
[<InlineData(0, Label = "from the instance that calls the extension")>]
[<InlineData(1, Label = "from the instance that never does")>]
let ``find all references on an extension method reports the call that only one instance binds to`` (startedIn: int) =
    // The one call; the declaration is not counted.
    Assert.Equal(1, referencesFound (extensionDocument startedIn) extensionDeclaration.Value)

[<Theory>]
[<InlineData(0, Label = "from the instance that calls the extension")>]
[<InlineData(1, Label = "from the instance that never does")>]
let ``rename of an extension method reaches the call that only one instance binds to`` (startedIn: int) =
    let text = extensionText.Value

    let expected =
        [
            extensionPath, lineOf text extensionDeclaration.Value
            extensionPath, lineOf text (text.IndexOf("Widget().ReadValue()", StringComparison.Ordinal))
        ]

    Assert.Equal<(string * int) list>(expected, usesOf (extensionDocument startedIn) extensionDeclaration.Value)

/// `Consumer` has no directive of its own, yet which field it reads is inferred from `Chooser`:
/// `A.Record.value` with FOO, `B.Record.value` without.
let private inferred =
    SyntheticProject.Create(
        "MultiTargetInferredType",
        { sourceFile "Chooser" [] with
            ExtraSource =
                seq {
                    "module A ="
                    "    type Record = { value: int }"
                    "module B ="
                    "    type Record = { value: int }"
                    "#if FOO"
                    "let input: A.Record = { value = 1 }"
                    "#else"
                    "let input: B.Record = { value = 1 }"
                    "#endif"
                }
                |> String.concat "\n"
        },
        { sourceFile "Consumer" [ "Chooser" ] with
            ExtraSource = "let output = ModuleChooser.input.value"
        }
    )

let private inferredInstances =
    lazy
        (let struct (solution, ids) =
            RoslynTestHelpers.CreateMultiTargetSolution(
                inferred,
                [
                    noExtraDefines
                    {
                        Defines = [ "FOO" ]
                        ExcludedFileIds = []
                    }
                ]
            )

         match ids with
         | [ withoutFoo; _ ] -> struct (solution, withoutFoo)
         | _ -> failwith "two instances expected")

[<Fact>]
let ``rename of a record field reaches the file that reads it only in the instance that defines FOO`` () =
    let struct (solution, withoutFoo) = inferredInstances.Value
    let chooserPath = inferred.GetFilePath "Chooser"
    let text = File.ReadAllText chooserPath
    let declaration = text.IndexOf("value", StringComparison.Ordinal)

    let files =
        usesOf (documentIn solution withoutFoo chooserPath) declaration |> List.map fst

    Assert.Contains(inferred.GetFilePath "Consumer", files)
