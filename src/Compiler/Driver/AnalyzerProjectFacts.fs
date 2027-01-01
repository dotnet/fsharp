// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module internal FSharp.Compiler.AnalyzerProjectFacts

open System
open System.Collections.Concurrent
open System.Threading
open FSharp.Analyzers
open FSharp.Compiler.AnalyzerProjection
open FSharp.Compiler.CompilerConfig
open FSharp.Compiler.Symbols

let outputKind (tcConfig: TcConfig) =
    match tcConfig.target with
    | CompilerTarget.ConsoleExe -> OutputKind.Exe
    | CompilerTarget.WinExe -> OutputKind.WinExe
    | CompilerTarget.Dll -> OutputKind.Library
    | CompilerTarget.Module -> OutputKind.Module

let private entryPoint kind (files: Lazy<IFSharpFile list>) =
    if kind = OutputKind.Library || kind = OutputKind.Module then
        None
    else
        let explicit =
            files.Value
            |> Seq.filter (fun file ->
                match file with
                | :? IFSharpImplementationFileContents as implementation -> implementation.HasExplicitEntryPoint
                | _ -> false)
            |> Seq.collect Typed.descendantsOfType<IFSharpImplementationFileDeclarationMemberOrFunctionOrValue>
            |> Seq.tryPick (fun declaration ->
                if
                    declaration.Value.Attributes
                    |> List.exists (fun attribute ->
                        attribute.AttributeType.TryFullName = Some "Microsoft.FSharp.Core.EntryPointAttribute")
                then
                    Some
                        {
                            Symbol = Some declaration.Value
                            Span = defaultArg declaration.Value.TryDeclarationLocation declaration.Span
                            IsImplicit = false
                        }
                else
                    None)

        match explicit with
        | Some _ -> explicit
        | None ->
            files.Value
            |> List.filter (fun file -> file :? IFSharpImplementationFileContents)
            |> List.tryLast
            |> Option.map (fun file ->
                {
                    Symbol = None
                    Span = file.Syntax.Span
                    IsImplicit = true
                })

let create
    kind
    files
    (assembly: FSharpAssemblySignature)
    sourceFiles
    (coreLibrary: Lazy<string option>)
    (references: Lazy<FSharpAssembly list>)
    (ct: CancellationToken)
    =
    let projection =
        lazy (AnalyzerGeneratedProjection.Projection(emptySource, false) :> IProjection)

    let signatures =
        lazy [ for reference in references.Value -> reference, lazy reference.Contents ]

    let coreSignature =
        lazy
            (signatures.Value
             |> List.tryPick (fun (reference, signature) ->
                 if Some reference.SimpleName = coreLibrary.Value then
                     Some signature.Value
                 else
                     None))

    let lookup (name: string) =
        let path = name.Split([| '.'; '+' |], StringSplitOptions.None) |> Array.toList

        let find (signature: FSharpAssemblySignature) =
            ct.ThrowIfCancellationRequested()

            signature.FindEntityByPath path
            |> Option.filter (fun entity ->
                not entity.IsNamespace
                && not entity.IsFSharpAbbreviation
                && entity.BasicQualifiedName = Some name)

        let found =
            match find assembly with
            | Some _ as result -> result
            | None ->
                match coreSignature.Value |> Option.bind find with
                | Some _ as result -> result
                | None ->
                    let mutable result = None
                    let mutable ambiguous = false

                    for _, signature in signatures.Value do
                        match find signature.Value, result with
                        | Some entity, Some previous when not (entity.IsEffectivelySameAs previous) -> ambiguous <- true
                        | Some entity, None -> result <- Some entity
                        | _ -> ()

                    if ambiguous then None else result

        found
        |> Option.map (fun entity -> AnalyzerSymbolAdapters.FSharpEntity(None, projection.Value, entity))

    let types =
        ConcurrentDictionary<string, IFSharpEntity option>(StringComparer.Ordinal)

    let resolve = Func<string, IFSharpEntity option>(lookup)

    {
        Files = files
        Signature =
            {
                Assembly = lazy assembly
                SourceFiles = sourceFiles
                ReferencedAssemblies = references
            }
        OutputKind = kind
        EntryPoint = lazy (entryPoint kind files)
        GetTypeByMetadataName =
            fun metadataName ->
                match withNull metadataName with
                | null -> nullArg (nameof metadataName)
                | metadataName -> types.GetOrAdd(metadataName, resolve)
    }
