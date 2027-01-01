// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal FSharp.Analyzers.Testing.Discovery

open System
open System.IO
open System.Reflection.Metadata
open System.Reflection.PortableExecutable

open FSharp.Analyzers

let private exportAttribute = typeof<AnalyzerExportAttribute>
let private contracts = exportAttribute.Assembly.GetName().Name

let private analyzerName path =
    try
        use stream = File.OpenRead path
        use pe = new PEReader(stream)

        if not pe.HasMetadata then
            None
        else
            let metadata = pe.GetMetadataReader()

            let equals (handle: StringHandle) (value: string) =
                metadata.StringComparer.Equals(handle, value)

            let referencesContracts handle =
                equals (metadata.GetAssemblyReference(handle).Name) contracts

            let isExport handle =
                let attribute = metadata.GetCustomAttribute handle

                if
                    attribute.Parent.Kind <> HandleKind.MethodDefinition
                    || attribute.Constructor.Kind <> HandleKind.MemberReference
                then
                    false
                else
                    let parent =
                        metadata.GetMemberReference(MemberReferenceHandle.op_Explicit attribute.Constructor).Parent

                    if parent.Kind <> HandleKind.TypeReference then
                        false
                    else
                        let typ = metadata.GetTypeReference(TypeReferenceHandle.op_Explicit parent)

                        equals typ.Name exportAttribute.Name
                        && equals typ.Namespace exportAttribute.Namespace
                        && typ.ResolutionScope.Kind = HandleKind.AssemblyReference
                        && referencesContracts (AssemblyReferenceHandle.op_Explicit typ.ResolutionScope)

            if
                metadata.IsAssembly
                && Seq.exists referencesContracts metadata.AssemblyReferences
                && Seq.exists isExport metadata.CustomAttributes
            then
                Some(metadata.GetString(metadata.GetAssemblyDefinition().Name), path)
            else
                None
    with
    | :? BadImageFormatException
    | :? UnauthorizedAccessException
    | :? IOException -> None

let private selectByName name =
    let directory = AppContext.BaseDirectory

    let candidates =
        Directory.GetFiles(directory, "*.dll")
        |> Array.sort
        |> Array.choose analyzerName

    if candidates.Length = 0 then
        invalidOp $"No analyzer assemblies found in '{directory}'. Add a ProjectReference to the analyzer project."

    let selected =
        match name with
        | Some name ->
            candidates
            |> Array.filter (fun (candidate, _) -> String.Equals(candidate, name, StringComparison.Ordinal))
        | None -> candidates

    match selected with
    | [| _, path |] -> path
    | _ ->
        let reason =
            match name with
            | Some name -> $"Expected one analyzer assembly named '{name}'."
            | None -> "Several analyzer assemblies were found. Select one with TestProject.withAnalyzer."

        let choices =
            [ for name, path in candidates -> $"  {name}: {path}" ] |> String.concat "\n"

        invalidOp $"{reason}\nCandidates:\n{choices}"

let select (nameOrPath: string option) =
    match nameOrPath with
    | Some path when
        Path.IsPathRooted path
        || path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
        ->
        let path = Path.GetFullPath path

        if (analyzerName path).IsNone then
            invalidOp
                $"No analyzer assembly found at '{path}'. Specify an existing DLL with an [<AnalyzerExport>] method or add a ProjectReference to the analyzer project."

        path
    | name -> selectByName name
