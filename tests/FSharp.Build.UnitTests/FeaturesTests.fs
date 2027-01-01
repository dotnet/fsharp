// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module FSharp.Build.UnitTests.FeaturesTests

open System.IO
open Xunit
open TestFramework

// One Directory.Build.props line drives csc and fsc; changing it rebuilds the consumer.
[<Fact>]
let ``Features property selects conditional auto-opens in an SDK build`` () =
    let directory = ResourceTests.createSdkProjectDirectory ()
    let write (name: string) (text: string) =
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(directory, name))) |> ignore
        File.WriteAllText(Path.Combine(directory, name), text)
    let props = Path.Combine(directory, "Directory.Build.props")
    File.WriteAllText(props, File.ReadAllText(props).Replace("<PropertyGroup>", "<PropertyGroup><LangVersion>preview</LangVersion><Features>$(Features);other=1;runtime-async=$(Mode)</Features>"))
    write "Provider/Provider.fs" """
namespace Providers
module Classic = let selected = "Classic"
module Modern = let selected = "Modern"
[<assembly: AutoOpen("Providers.Classic")>]
[<assembly: ConditionalAutoOpen("Providers.Modern", "--features:runtime-async=on")>]
do ()
"""
    write "Provider/Provider.fsproj" """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><Compile Include="Provider.fs" /></ItemGroup></Project>"""
    write "CSharp/Class.cs" "public static class Class { }"
    write "CSharp/CSharp.csproj" """<Project Sdk="Microsoft.NET.Sdk" />"""
    write "App/Program.fs" "printf \"%s\" selected"
    write "App/App.fsproj" """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
  <ItemGroup><ProjectReference Include="../Provider/Provider.fsproj" /><ProjectReference Include="../CSharp/CSharp.csproj" /><Compile Include="Program.fs" /></ItemGroup>
</Project>"""
    for mode, expected in [ "on", "Modern"; "off", "Classic" ] do
        let exitCode, stdout, stderr =
            Commands.executeProcess initialConfig.DotNetExe $"run --project App/App.fsproj -v:q --disable-build-servers -p:Mode={mode}" directory
        Assert.True((exitCode = 0), stdout + stderr)
        Assert.Equal(expected, stdout.Trim())
