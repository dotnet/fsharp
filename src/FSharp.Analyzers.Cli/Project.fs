// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

/// Reads the compiler arguments of a project from its SDK design-time build.
module FSharp.Analyzers.Cli.Project

open System
open System.Diagnostics
open System.IO
open System.Text.Json
open System.Threading
open FSharp.Compiler.CodeAnalysis

let private msbuild (project: string) (arguments: string list) (ct: CancellationToken) =
    let host =
        match Environment.GetEnvironmentVariable "DOTNET_HOST_PATH" with
        | null
        | "" -> "dotnet"
        | host -> host

    let start =
        ProcessStartInfo(
            host,
            WorkingDirectory = Path.GetDirectoryName project,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        )

    for argument in [ "msbuild"; project; "-nologo"; "-v:quiet"; "-nr:false" ] @ arguments do
        start.ArgumentList.Add argument

    use child = Process.Start start
    let output = child.StandardOutput.ReadToEndAsync()
    let errors = child.StandardError.ReadToEndAsync()

    try
        child.WaitForExitAsync(ct).GetAwaiter().GetResult()
    with :? OperationCanceledException ->
        child.Kill true
        reraise ()

    if child.ExitCode <> 0 then
        invalidOp $"The design-time build of {project} failed:{Environment.NewLine}{output.Result}{errors.Result}"

    output.Result

let private items (json: JsonDocument) (name: string) =
    match json.RootElement.GetProperty("Items").TryGetProperty name with
    | true, items -> [ for item in items.EnumerateArray() -> item ]
    | _ -> []

let private metadata (item: JsonElement) (name: string) =
    match item.TryGetProperty name with
    | true, value -> value.GetString()
    | _ -> ""

let load (checker: FSharpChecker) (project: string) (framework: string option) (properties: string list) ct =
    let project = Path.GetFullPath project
    let directory = Path.GetDirectoryName project

    let framework =
        use json =
            JsonDocument.Parse(msbuild project (properties @ [ "-getProperty:TargetFramework,TargetFrameworks" ]) ct)

        let values = json.RootElement.GetProperty "Properties"
        let single = values.GetProperty("TargetFramework").GetString()

        let frameworks =
            if String.IsNullOrWhiteSpace single then
                values
                    .GetProperty("TargetFrameworks")
                    .GetString()
                    .Split(';', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
            else
                [| single |]

        match framework, frameworks with
        | Some framework, _ when Array.contains framework frameworks -> framework
        | Some framework, _ -> invalidArg "--framework" $"{project} does not target {framework}."
        | None, [| framework |] -> framework
        | None, _ -> invalidArg "--framework" $"""{project} targets {String.Join(", ", frameworks)}; select one with --framework."""

    // Restore the graph without forcing the root TFM onto references targeting different frameworks.
    msbuild project (properties @ [ "-t:Restore" ]) ct |> ignore

    msbuild
        project
        (properties
         @ [
             "-t:ResolveProjectReferences"
             $"-p:TargetFramework={framework}"
             "-p:BuildProjectReferences=true"
         ])
        ct
    |> ignore

    use json =
        JsonDocument.Parse(
            msbuild
                project
                (properties
                 @ [
                     "-t:Compile"
                     $"-p:TargetFramework={framework}"
                     "-p:BuildProjectReferences=false"
                     "-p:DesignTimeBuild=true"
                     "-p:SkipCompilerExecution=true"
                     "-p:NonExistentFile=__NonExistentSubDir__\\__NonExistentFile__"
                     "-p:ProvideCommandLineArgs=true"
                     "-getItem:FscCommandLineArgs"
                 ])
                ct
        )

    let arguments =
        [ for item in items json "FscCommandLineArgs" -> metadata item "Identity" ]

    if arguments.IsEmpty then
        invalidOp $"The design-time build of {project} returned no F# compiler arguments."

    let parsing, _ = checker.GetParsingOptionsFromCommandLineArgs arguments
    let sources = set parsing.SourceFiles

    { checker.GetProjectOptionsFromCommandLineArgs(
          project,
          [|
              for a in arguments do
                  if not (sources.Contains a) then
                      a
          |]
      ) with
        SourceFiles = [| for source in parsing.SourceFiles -> Path.GetFullPath(source, directory) |]
    }
