// Copyright (c) 2014-2026 FSharpLint contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/FSharpLint d2607f5c68fe0e8c0366e815692cb8d314e254a3, src/FSharpLint.Core/Rules/Smells/NoAsyncRunSynchronouslyInLibrary.fs and src/FSharpLint.Core/Rules/Utilities.fs.
module NoAsyncRunSynchronouslyInLibrary

open System
open System.IO
open System.Text.RegularExpressions
open FSharp.Analyzers

let private attributes (lists: ISynAttributeList list) =
    lists
    |> List.collect _.Attributes
    |> List.choose (fun attribute ->
        if attribute.TypeName.Text.Contains '.' then
            None
        else
            Some attribute.TypeName.Text)

let private likelihood name =
    let segments =
        Regex.Matches(name, @"[A-Z]+(?=[A-Z][a-z]|[^a-zA-Z]|$)|[A-Z]?[a-z]+|[0-9]+")
        |> Seq.map (fun m -> m.Value.ToLowerInvariant())
        |> Seq.toList

    if List.contains "lib" segments then
        1
    elif
        segments
        |> List.exists (fun segment -> List.contains segment [ "tests"; "test"; "testing"; "console"; "cli"; "tui" ])
    then
        -1
    elif name.EndsWith("lib", StringComparison.OrdinalIgnoreCase) then
        1
    else
        0

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FL0090" {
                onProject (fun (c: Context<IFSharpProject>) ->
                    let files = c.Node.Files |> List.map (fun file -> file, file.Syntax)

                    let isTest =
                        files
                        |> List.exists (fun (_, syntax) ->
                            Syntax.descendants syntax
                            |> Seq.exists (fun node ->
                                match node with
                                | :? ISynTypeDefn as definition ->
                                    attributes definition.TypeInfo.Attributes
                                    |> List.exists (fun name -> name = "TestFixture" || name = "TestClass")
                                | :? ISynBinding as binding when (Syntax.tryParent<ISynMemberDefnMember> binding).IsSome ->
                                    attributes binding.Attributes
                                    |> List.exists (fun name -> name = "Test" || name = "TestMethod")
                                | _ -> false))

                    let hasEntryPoint =
                        files
                        |> List.exists (fun (file, _) ->
                            match file with
                            | :? IFSharpImplementationFileContents as implementation -> implementation.HasExplicitEntryPoint
                            | _ -> false)

                    let name =
                        c.Project.OutputFile
                        |> Option.map Path.GetFileNameWithoutExtension
                        |> Option.defaultValue ""

                    let library = likelihood name

                    if library > 0 || library = 0 && not (hasEntryPoint || isTest) then
                        for file, syntax in files do
                            if not (file.Span.FileName.EndsWith(".fsx", StringComparison.OrdinalIgnoreCase)) then
                                for node in Syntax.descendantsOfType<ISynExprLongIdent> syntax do
                                    if
                                        node.LongDotId.Text = "Async.RunSynchronously"
                                        && not (
                                            Syntax.ancestors node
                                            |> Seq.exists (function
                                                | :? ISynBinding as binding -> List.contains "Obsolete" (attributes binding.Attributes)
                                                | _ -> false)
                                        )
                                    then
                                        Diagnostic.create node.Span "Async.RunSynchronously should not be used in libraries."
                                        |> c.Emit)
            }
        ]
