// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.IO
open Microsoft.CodeAnalysis

module internal ProjectFiltering =

    let private moduleVersionId (path: string) =
        if not (File.Exists path) then
            ValueNone
        else
            try
                use metadata = ModuleMetadata.CreateFromFile path
                ValueSome(metadata.GetModuleVersionId())
            with
            | :? IOException
            | :? BadImageFormatException
            | :? UnauthorizedAccessException -> ValueNone

    /// #10227: Filters projects to those referencing a specific assembly file.
    /// Used to optimize Find All References for external DLL symbols.
    let getProjectsReferencingAssembly (assemblyFilePath: string) (solution: Solution) =
        let assemblyFileName = Path.GetFileName(assemblyFilePath)

        let sameFileName (path: string) =
            not (String.IsNullOrEmpty path)
            && String.Equals(Path.GetFileName path, assemblyFileName, StringComparison.OrdinalIgnoreCase)

        let samePath (path: string) (other: string) =
            not (String.IsNullOrEmpty path)
            && String.Equals(path, other, StringComparison.OrdinalIgnoreCase)

        let outputsPerProjectFile =
            solution.Projects
            |> Seq.filter (fun project -> sameFileName project.OutputFilePath)
            |> Seq.groupBy _.FilePath
            |> Seq.map (fun (_, targets) ->
                targets
                |> Seq.collect (fun target -> [ target.OutputFilePath; target.OutputRefFilePath ])
                |> Seq.toArray)
            |> Seq.toArray

        // Consumers reference copies of the assembly, so its file name identifies it unless several project files produce
        // that name: then a copy is the one with the module id of an output of the declaring project.
        let isTheAssembly =
            if outputsPerProjectFile.Length < 2 then
                sameFileName
            else
                let declaringOutputs =
                    outputsPerProjectFile
                    |> Array.tryFindV (Array.exists (samePath assemblyFilePath))
                    |> ValueOption.defaultValue [| assemblyFilePath |]

                let declaringModules = lazy (declaringOutputs |> Array.chooseV moduleVersionId)

                fun path ->
                    declaringOutputs |> Array.exists (samePath path)
                    || sameFileName path
                       && moduleVersionId path
                          |> ValueOption.exists (fun id -> Array.contains id declaringModules.Value)

        solution.Projects
        |> Seq.filter (fun project ->
            project.MetadataReferences
            |> Seq.exists (fun metaRef ->
                match metaRef with
                | :? PortableExecutableReference as peRef -> isTheAssembly peRef.FilePath
                | _ -> false))
        |> Seq.toList

    /// The C# and Visual Basic projects referencing an assembly: an F# project has no compilation Roslyn can search.
    let getCompilationProjectsReferencingAssembly (assemblyFilePath: string) (solution: Solution) =
        getProjectsReferencingAssembly assemblyFilePath solution
        |> List.filter (fun project -> not project.IsFSharp && project.SupportsCompilation)

    /// The C# and Visual Basic projects referencing the assembly a project builds.
    let getCompilationProjectsReferencingOutputOf (project: Project) =
        match project.OutputFilePath with
        | null -> []
        | outputFilePath -> getCompilationProjectsReferencingAssembly outputFilePath project.Solution
