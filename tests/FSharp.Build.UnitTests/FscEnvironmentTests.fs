// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module FSharp.Build.UnitTests.FscEnvironmentTests

open System
open System.IO
open System.Runtime.InteropServices
open System.Text.RegularExpressions

open FSharp.Build.UnitTests.BuildTaskTestHelpers

open Scripting
open TestFramework
open Xunit

let private createLibrary extraProperties =
    let output = createSdkProjectDirectory ()
    File.WriteAllText(output ++ "Library.fs", "module Library\n/// Doc.\nlet value = 42")
    File.WriteAllText(
        output ++ "Library.fsproj",
        $"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <Deterministic>true</Deterministic>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
    {extraProperties}
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="Library.fs" />
  </ItemGroup>
</Project>"""
    )
    output

let private build userEnvironment arguments directory =
    let unsetTuning =
        [ for name in [ "DOTNET_TieredPGO"; "COMPlus_TieredPGO"; "DOTNET_TC_CallCountingDelayMs"; "COMPlus_TC_CallCountingDelayMs" ] -> name, "" ]
    // fscToolEnvironment matches MSBuild's English log header.
    let uiLanguage = [ "DOTNET_CLI_UI_LANGUAGE", "en" ]
    let exitCode, stdout, stderr =
        Commands.executeProcessWithEnvironment [ yield! unsetTuning; yield! uiLanguage; yield! userEnvironment ] initialConfig.DotNetExe $"build -v:d --disable-build-servers {arguments}" directory
    Assert.True((exitCode = 0), stdout + stderr)
    stdout

/// The NAME=VALUE lines ToolTask logs for the environment it passes to the spawned fsc process.
let private fscToolEnvironment (log: string) =
    let lines = log.Split([| '\r'; '\n' |], StringSplitOptions.RemoveEmptyEntries) |> Array.map _.Trim()
    match lines |> Array.tryFindIndex (fun line -> line = "Environment Variables passed to tool:") with
    | None -> []
    | Some header ->
        lines[header + 1 ..]
        |> Array.takeWhile (fun line -> Regex.IsMatch(line, "^[A-Za-z_][A-Za-z0-9_]*=.*$"))
        |> Array.toList

[<Theory>]
[<InlineData("", "", "", "", "DOTNET_TieredPGO=0;DOTNET_TC_CallCountingDelayMs=0")>]
[<InlineData("DOTNET_TieredPGO", "1", "", "", "DOTNET_TC_CallCountingDelayMs=0")>]
[<InlineData("COMPlus_TC_CallCountingDelayMs", "100", "", "", "DOTNET_TieredPGO=0")>]
[<InlineData("", "", "<FscRuntimeTuning>false</FscRuntimeTuning>", "", "")>]
[<InlineData("", "", "<FscEnvironmentVariables>FOO=1</FscEnvironmentVariables>", "", "FOO=1;DOTNET_TieredPGO=0;DOTNET_TC_CallCountingDelayMs=0")>]
[<InlineData("", "", "<FscRuntimeTuning>false</FscRuntimeTuning><FscEnvironmentVariables>FOO=1</FscEnvironmentVariables>", "", "FOO=1")>]
[<InlineData("", "", "<FscEnvironmentVariables>DOTNET_TieredPGO=1</FscEnvironmentVariables>", "", "DOTNET_TieredPGO=1;DOTNET_TC_CallCountingDelayMs=0")>]
[<InlineData("", "", "<FscEnvironmentVariables>COMPlus_TieredPGO=1;COMPlus_TC_CallCountingDelayMs=100</FscEnvironmentVariables>", "", "COMPlus_TieredPGO=1;COMPlus_TC_CallCountingDelayMs=100")>]
[<InlineData("", "", "<FscEnvironmentVariables>FOO=prefix DOTNET_TieredPGO=1 COMPlus_TC_CallCountingDelayMs=1</FscEnvironmentVariables>", "", "FOO=prefix DOTNET_TieredPGO=1 COMPlus_TC_CallCountingDelayMs=1;DOTNET_TieredPGO=0;DOTNET_TC_CallCountingDelayMs=0")>]
[<InlineData("", "", "<FscEnvironmentVariables>FOO=1; DOTNET_TieredPGO=1</FscEnvironmentVariables>", "", "FOO=1;DOTNET_TieredPGO=1;DOTNET_TC_CallCountingDelayMs=0")>]
[<InlineData("", "", "", "-p:FscEnvironmentVariables=FOO=1", "FOO=1;DOTNET_TieredPGO=0;DOTNET_TC_CallCountingDelayMs=0")>]
[<InlineData("", "", "<DOTNET_TieredPGO>1</DOTNET_TieredPGO>", "-p:COMPlus_TC_CallCountingDelayMs=100", "DOTNET_TieredPGO=0;DOTNET_TC_CallCountingDelayMs=0")>]
let ``Fsc receives runtime tuning variables the user has not set`` (userVariable: string, userValue: string, extraProperties: string, arguments: string, expected: string) =
    let environment = if userVariable = "" then [] else [ userVariable, userValue ]
    let log = createLibrary extraProperties |> build environment arguments
    Assert.Equal<string list>(expected.Split([| ';' |], StringSplitOptions.RemoveEmptyEntries) |> Array.toList, fscToolEnvironment log)

// The runtime matches variable names case-insensitively on Windows only.
[<Theory>]
[<InlineData("dotnet_TieredPGO", "", "DOTNET_TC_CallCountingDelayMs=0", "DOTNET_TieredPGO=0;DOTNET_TC_CallCountingDelayMs=0")>]
[<InlineData("", "dotnet_TieredPGO=1;complus_tc_callcountingdelayms=100", "dotnet_TieredPGO=1;complus_tc_callcountingdelayms=100", "dotnet_TieredPGO=1;complus_tc_callcountingdelayms=100;DOTNET_TieredPGO=0;DOTNET_TC_CallCountingDelayMs=0")>]
let ``Runtime tuning variable names match with the platform's case sensitivity`` (userVariable: string, fscEnvironmentVariables: string, windowsExpected: string, unixExpected: string) =
    let environment = if userVariable = "" then [] else [ userVariable, "1" ]
    let extraProperties = if fscEnvironmentVariables = "" then "" else $"<FscEnvironmentVariables>{fscEnvironmentVariables}</FscEnvironmentVariables>"
    let log = createLibrary extraProperties |> build environment ""
    let expected = if RuntimeInformation.IsOSPlatform(OSPlatform.Windows) then windowsExpected else unixExpected
    Assert.Equal<string list>(expected.Split([| ';' |], StringSplitOptions.RemoveEmptyEntries) |> Array.toList, fscToolEnvironment log)

/// A startup hook that runs dotnet build, its nodes and fsc under tr-TR, where ignore-case treats I and i as different letters.
let private turkishCultureHook =
    lazy
        let directory = createTemporaryDirectory().FullName
        File.WriteAllText(directory ++ "Directory.Build.props", "<Project><PropertyGroup><ImportDirectoryPackagesProps>false</ImportDirectoryPackagesProps></PropertyGroup></Project>")
        File.WriteAllText(directory ++ "Directory.Build.targets", "<Project />")
        File.WriteAllText(
            directory ++ "TurkishCulture.csproj",
            $"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>{productTfm}</TargetFramework><NuGetAudit>false</NuGetAudit></PropertyGroup></Project>"""
        )
        File.WriteAllText(
            directory ++ "StartupHook.cs",
            """internal class StartupHook { public static void Initialize() => System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR"); }"""
        )
        build [] "" directory |> ignore
        directory ++ "bin" ++ "Debug" ++ productTfm ++ "TurkishCulture.dll"

[<Fact>]
let ``Runtime tuning variable names match independently of the build culture`` () =
    let userVariables = "DOTNET_TIEREDPGO=1;COMPLUS_TC_CALLCOUNTINGDELAYMS=100"
    let log =
        createLibrary $"<FscEnvironmentVariables>{userVariables}</FscEnvironmentVariables>"
        |> build [ "DOTNET_STARTUP_HOOKS", turkishCultureHook.Value ] ""
    let expected =
        if RuntimeInformation.IsOSPlatform(OSPlatform.Windows) then userVariables
        else $"{userVariables};DOTNET_TieredPGO=0;DOTNET_TC_CallCountingDelayMs=0"
    Assert.Equal<string list>(expected.Split([| ';' |], StringSplitOptions.RemoveEmptyEntries) |> Array.toList, fscToolEnvironment log)

[<Fact>]
let ``Runtime tuning does not change compiler output`` () =
    let directory = createLibrary ""
    let outputs tuning =
        build [] $"--no-incremental -p:FscRuntimeTuning={tuning}" directory |> ignore
        [ for file in [ "Library.dll"; "Library.pdb"; "Library.xml"; "ref/Library.dll" ] -> File.ReadAllBytes(directory ++ "obj" ++ "Debug" ++ productTfm ++ file) ]

    Assert.Equal<byte[] list>(outputs "false", outputs "true")
