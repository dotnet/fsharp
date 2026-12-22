// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Test

open System
open System.IO
open System.Reflection
open System.Collections.Immutable
open System.Diagnostics
open System.Threading
open System.Text
open System.Text.RegularExpressions
open System.Threading.Tasks
open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CSharp
open TestFramework
open Xunit
open System.Collections.Generic
open FSharp.Compiler.CodeAnalysis
open Newtonsoft.Json
open Newtonsoft.Json.Linq
open Xunit.Sdk


type TheoryForNETCOREAPPAttribute() =
    inherit TheoryAttribute()
    #if !NETCOREAPP
        do base.Skip <- "Only NETCOREAPP is supported runtime for this kind of test."
    #endif

type FactForNETCOREAPPAttribute() =
    inherit FactAttribute()
    #if !NETCOREAPP
        do base.Skip <- "Only NETCOREAPP is supported runtime for this kind of test."
    #endif

type FactForDESKTOPAttribute() =
    inherit FactAttribute()
    #if NETCOREAPP
        do base.Skip <- "NETCOREAPP is not supported runtime for this kind of test, it is intended for DESKTOP only"
    #endif

type FactForWINDOWSAttribute() =
    inherit FactAttribute()
    do
        if not (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)) then
            base.Skip <- "This test is only supported on Windows"

module SignedBuildSkip =
    let isSignedBuild = System.Environment.GetEnvironmentVariable("SIGNTYPE") = "Real"
    let skipMessage = "Test skipped on signed builds due to NuGet package restore restrictions"

    let skipIfSigned (attr: #FactAttribute) =
        if isSignedBuild then
            attr.Skip <- skipMessage

type FactSkipOnSignedBuildAttribute() as this =
    inherit FactAttribute()
    do SignedBuildSkip.skipIfSigned this

type TheorySkipOnSignedBuildAttribute() as this =
    inherit TheoryAttribute()
    do SignedBuildSkip.skipIfSigned this

type FactForNETCOREAPPSkipOnSignedBuildAttribute() as this =
    inherit FactAttribute()
    do SignedBuildSkip.skipIfSigned this
    #if !NETCOREAPP
    do base.Skip <- "Only NETCOREAPP is supported runtime for this kind of test."
    #endif

// This file mimics how Roslyn handles their compilation references for compilation testing
module Utilities =

    // TODO when FSharp.Core package dep moves to a 11.x that includes RunSynchronouslyImmediate, remove shimming
    type Async with
        static member RunSynchronouslyImmediate (computation: Async<'T>, ?cancellationToken) =
            let tcs = TaskCompletionSource<'T>()
            Async.StartWithContinuations(computation, tcs.SetResult, tcs.SetException, tcs.SetException, ?cancellationToken = cancellationToken)
            // Synchronously block waiting for the result (i.e. even if continuations run on another thread, caller thread will be blocked)
            tcs.Task.GetAwaiter().GetResult() // GetResult() unpacks the AggregateException that .Result would present

    [<RequireQualifiedAccess>]
    type TargetFramework =
        | NetStandard20
        | Current
        | FSharpCoreShippedNet

    let private getResourceStream name =
        let assembly = typeof<TargetFramework>.GetTypeInfo().Assembly

        let stream = assembly.GetManifestResourceStream(name);

        match stream with
        | null -> failwith (sprintf "Resource '%s' not found in %s." name assembly.FullName)
        | _ -> stream

    let private getResourceBlob name =
        use stream = getResourceStream name
        let (bytes: byte[]) = Array.zeroCreate (int stream.Length)
        use memoryStream = new MemoryStream (bytes)
        stream.CopyTo(memoryStream)
        bytes

    let inline getTestsDirectory src dir = src ++ dir

    [<Struct>]
    type MarkedRef = { Line: int; Column: int; Text: string }

    let private refMarkers = Regex @"\{ref\}(.*?)\{/ref\}"

    let private refMarkersLength = "{ref}{/ref}".Length

    let extractRefs (markedSource: string) =
        let lines = markedSource.Split([| "\r\n"; "\n" |], StringSplitOptions.None)

        let refs =
            [ for line in 0 .. lines.Length - 1 do
                  let matches = refMarkers.Matches lines[line]

                  for i in 0 .. matches.Count - 1 do
                      { Line = line; Column = matches[i].Index - i * refMarkersLength; Text = matches[i].Groups[1].Value } ]

        struct (lines |> Array.map (fun line -> refMarkers.Replace(line, "$1")), refs)

    module private TestReferences =
        let testDirectory = lazy (
            let path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())
            Directory.CreateDirectory(path) |> ignore
            path)

        let private writeToTempDirectory name (image: byte array) =
            let path = Path.Combine(testDirectory.Force(), $"{name}.dll")
            File.WriteAllBytes(path, image)
            path

        [<RequireQualifiedAccess>]
        module NetStandard20 =
            let private System_Collections_Immutable = lazy getResourceBlob  "System.Collections.Immutable.dll"

            module Files =
                let netStandard = lazy writeToTempDirectory "netstandard" TestResources.NetFX.netstandard20.netstandard
                let mscorlib = lazy writeToTempDirectory "mscorlib" TestResources.NetFX.netstandard20.mscorlib
                let systemRuntime = lazy writeToTempDirectory "System.Runtime" TestResources.NetFX.netstandard20.System_Runtime
                let systemCore =  lazy writeToTempDirectory "System.Core" TestResources.NetFX.netstandard20.System_Core
                let systemDynamicRuntime = lazy writeToTempDirectory "System.Core" TestResources.NetFX.netstandard20.System_Dynamic_Runtime
                let systemCollectionsImmutable = lazy writeToTempDirectory "System.Collections.Immutable" (System_Collections_Immutable.Force())

            module References =
                let netStandardRef = lazy AssemblyMetadata.CreateFromImage(TestResources.NetFX.netstandard20.netstandard).GetReference(display = "netstandard.dll (netstandard 2.0 ref)")
                let mscorlibRef = lazy AssemblyMetadata.CreateFromImage(TestResources.NetFX.netstandard20.mscorlib).GetReference(display = "mscorlib.dll (netstandard 2.0 ref)")
                let systemRuntimeRef = lazy AssemblyMetadata.CreateFromImage(TestResources.NetFX.netstandard20.System_Runtime).GetReference(display = "System.Runtime.dll (netstandard 2.0 ref)")
                let systemCoreRef = lazy AssemblyMetadata.CreateFromImage(TestResources.NetFX.netstandard20.System_Core).GetReference(display = "System.Core.dll (netstandard 2.0 ref)")
                let systemDynamicRuntimeRef = lazy AssemblyMetadata.CreateFromImage(TestResources.NetFX.netstandard20.System_Dynamic_Runtime).GetReference(display = "System.Dynamic.Runtime.dll (netstandard 2.0 ref)")
                let systemCollectionsImmutableRef = lazy AssemblyMetadata.CreateFromImage(System_Collections_Immutable.Force()).GetReference(display = "System.Collections.Immutable.dll (netstandard 2.0 ref)")

    [<RequireQualifiedAccess>]
    module public TargetFrameworkUtil =

        let private config = initialConfig

        // Do a one time dotnet sdk build to compute the proper set of reference assemblies to pass to the compiler
        let private projectFile = """
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
        <OutputType>Exe</OutputType>
        <TargetFramework>$TARGETFRAMEWORK</TargetFramework>
        <NETCoreAppMaximumVersion Condition="'$(TargetFramework)' == 'net12.0'">12.0</NETCoreAppMaximumVersion>
        <UseFSharpPreview>true</UseFSharpPreview>
        <DisableImplicitFSharpCoreReference>true</DisableImplicitFSharpCoreReference>
  </PropertyGroup>

  <ItemGroup><Compile Include="Program.fs" /></ItemGroup>
  <ItemGroup><Reference Include="$FSHARPCORELOCATION" /></ItemGroup>
  <ItemGroup Condition="'$(TARGETFRAMEWORK)'=='net472'">
        <Reference Include="System" />
        <Reference Include="System.Runtime" />
        <Reference Include="System.Core.dll" />
        <Reference Include="System.Xml.Linq.dll" />
        <Reference Include="System.Data.DataSetExtensions.dll" />
        <Reference Include="Microsoft.CSharp.dll" />
        <Reference Include="System.Data.dll" />
        <Reference Include="System.Deployment.dll" />
        <Reference Include="System.Drawing.dll" />
        <Reference Include="System.Net.Http.dll" />
        <Reference Include="System.Windows.Forms.dll" />
        <Reference Include="System.Xml.dll" />
  </ItemGroup>

  <Target Name="WriteFrameworkReferences" AfterTargets="AfterBuild">
        <WriteLinesToFile File="FrameworkReferences.txt" Lines="@(ReferencePath)" Overwrite="true" WriteOnlyWhenDifferent="true" />
  </Target>

</Project>"""

        let private directoryBuildProps = """
<Project>
</Project>
"""

        let private directoryBuildTargets = """
<Project>
</Project>
"""

        let private programFs = """
open System

[<EntryPoint>]
let main argv = 0"""

        let private getNetCoreAppReferences =
            let mutable output = ""
            let mutable errors = ""
            let mutable cleanUp = true
            let pathToArtifacts = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "../../../.."))
            if Path.GetFileName(pathToArtifacts) <> "artifacts" then failwith "CompilerAssert did not find artifacts directory --- has the location changed????"
            let pathToTemp = Path.Combine(pathToArtifacts, "Temp")
            let projectDirectory = Path.Combine(pathToTemp,Guid.NewGuid().ToString() + ".tmp")
            let pathToFSharpCore = typeof<RequireQualifiedAccessAttribute>.Assembly.Location
            try
                try
                    Directory.CreateDirectory(projectDirectory) |> ignore
                    let projectFileName = Path.Combine(projectDirectory, "ProjectFile.fsproj")
                    let programFsFileName = Path.Combine(projectDirectory, "Program.fs")
                    let directoryBuildPropsFileName = Path.Combine(projectDirectory, "Directory.Build.props")
                    let directoryBuildTargetsFileName = Path.Combine(projectDirectory, "Directory.Build.targets")
                    let frameworkReferencesFileName = Path.Combine(projectDirectory, "FrameworkReferences.txt")
#if NETCOREAPP
                    File.WriteAllText(projectFileName, projectFile.Replace("$TARGETFRAMEWORK", productTfm).Replace("$FSHARPCORELOCATION", pathToFSharpCore))
#else
                    File.WriteAllText(projectFileName, projectFile.Replace("$TARGETFRAMEWORK", "net472").Replace("$FSHARPCORELOCATION", pathToFSharpCore))
#endif
                    File.WriteAllText(programFsFileName, programFs)
                    File.WriteAllText(directoryBuildPropsFileName, directoryBuildProps)
                    File.WriteAllText(directoryBuildTargetsFileName, directoryBuildTargets)

                    let exitCode, dotnetoutput, dotneterrors = Commands.executeProcess config.DotNetExe "build" projectDirectory

                    if exitCode <> 0 || errors.Length > 0 then
                        errors <- dotneterrors
                        output <- dotnetoutput
                        printfn "Output:\n=======\n"
                        printfn "%s" dotnetoutput
                        printfn "Errors:\n=======\n"
                        printfn "%s" dotneterrors
                        Assert.True(false, "Errors produced generating References")

                    File.ReadLines(frameworkReferencesFileName) |> Seq.toArray
                with | e ->
                    cleanUp <- false
                    let message =
                        File.WriteAllText(Path.Combine(projectDirectory, "project.stdout"), output)
                        File.WriteAllText(Path.Combine(projectDirectory, "project.stderror"), errors)
                        $"""                        
Project directory: %s{projectDirectory}
STDOUT: %s{output}
STDERR: %s{errors}
An error occurred getting netcoreapp references (compare the output of `dotnet --list-sdks` and/or the contents of the local `/.dotnet` directory against what is in `global.json`): %A{e}
"""
                    raise (Exception (message, e))
            finally
                if cleanUp then
                    try Directory.Delete(projectDirectory, recursive=true) with | _ -> ()

        open TestReferences

        let private netStandard20Files =
            lazy ImmutableArray.Create(
                NetStandard20.Files.netStandard.Value,
                NetStandard20.Files.mscorlib.Value,
                NetStandard20.Files.systemRuntime.Value,
                NetStandard20.Files.systemCore.Value,
                NetStandard20.Files.systemDynamicRuntime.Value,
                NetStandard20.Files.systemCollectionsImmutable.Value)

        let private netStandard20References =
            lazy ImmutableArray.Create(
                NetStandard20.References.netStandardRef.Value,
                NetStandard20.References.mscorlibRef.Value,
                NetStandard20.References.systemRuntimeRef.Value,
                NetStandard20.References.systemCoreRef.Value,
                NetStandard20.References.systemDynamicRuntimeRef.Value,
                NetStandard20.References.systemCollectionsImmutableRef.Value)

        // The shipped .NETCoreApp FSharp.Core asset (e.g. net10.0) lives beside the netstandard ones in the artifacts tree.
        let shippedNetFSharpCorePath =
            lazy (
                let coreArtifactRoot = Path.GetDirectoryName(Path.GetDirectoryName(config.FSCOREDLLPATH))
                let path = Path.Combine(coreArtifactRoot, fsharpCoreShippedNetTfm, "FSharp.Core.dll")
                if not (File.Exists path) then
                    failwith $"Shipped .NETCoreApp FSharp.Core not found at {path}. Build FSharp.Core for {fsharpCoreShippedNetTfm} first."
                path)

        let private toPEs files =
            files
            |> Seq.map (fun x -> PortableExecutableReference.CreateFromFile(x))
            |> ImmutableArray.CreateRange

        let currentReferences =
            getNetCoreAppReferences

        let currentReferencesAsPEs =
            toPEs currentReferences

        // Reuse the Current reference set (identical framework refs) and swap only FSharp.Core - avoids a second dotnet build.
        let private shippedNetReferences =
            lazy (
                let isFSharpCore (r: string) = String.Equals(Path.GetFileName r, "FSharp.Core.dll", StringComparison.OrdinalIgnoreCase)
                if not (Array.exists isFSharpCore currentReferences) then
                    failwith "No FSharp.Core.dll found in the Current reference set to swap for the shipped .NETCoreApp asset."
                currentReferences |> Array.map (fun r -> if isFSharpCore r then shippedNetFSharpCorePath.Value else r))

        let private shippedNetReferencesAsPEs =
            lazy toPEs shippedNetReferences.Value

        let getReferences tf =
            match tf with
                | TargetFramework.NetStandard20 -> netStandard20References.Value
                | TargetFramework.Current -> currentReferencesAsPEs
                | TargetFramework.FSharpCoreShippedNet -> shippedNetReferencesAsPEs.Value

        let getFileReferences tf =
            match tf with
                | TargetFramework.NetStandard20 -> netStandard20Files.Value |> Seq.toArray
                | TargetFramework.Current -> currentReferences
                | TargetFramework.FSharpCoreShippedNet -> shippedNetReferences.Value


module internal FSharpProjectSnapshotSerialization =

    let serializeSnapshotToJson (snapshot: FSharpProjectSnapshot) =

        JsonConvert.SerializeObject(snapshot, Formatting.Indented, new JsonSerializerSettings(ReferenceLoopHandling = ReferenceLoopHandling.Ignore))