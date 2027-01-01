// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Globalization

open System
open System.IO
open System.Reflection.PortableExecutable
open System.Text
open Xunit
open FSharp.Test
open FSharp.Test.Compiler

module ``PseudoCustomAttributes Test Cases`` =

    let ``PseudoCustomAttributes - Compile and Run`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    let ``PseudoCustomAttributes - Fail to compile`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compile
        |> shouldFail

    [<Theory; FileInlineData("AssemblyCompany_001.fs")>]
    let ``PseudoCustomAttributes - AssemblyCompany_001_fs`` compilation =
        ``PseudoCustomAttributes - Compile and Run`` compilation

    [<Theory; FileInlineData("AssemblyConfiguration_001.fs")>]
    let ``PseudoCustomAttributes - AssemblyConfiguration_001_fs`` compilation =
        ``PseudoCustomAttributes - Compile and Run`` compilation

    [<Theory; FileInlineData("AssemblyCopyright_001.fs")>]
    let ``PseudoCustomAttributes - AssemblyCopyright_001_fs`` compilation =
        ``PseudoCustomAttributes - Compile and Run`` compilation

    [<Theory; FileInlineData("AssemblyDescription_001.fs")>]
    let ``PseudoCustomAttributes - AssemblyDescription_001_fs`` compilation =
        ``PseudoCustomAttributes - Compile and Run`` compilation

    [<Theory; FileInlineData("AssemblyFileVersion_001.fs")>]
    let ``PseudoCustomAttributes - AssemblyFileVersion_001_fs`` compilation =
        ``PseudoCustomAttributes - Compile and Run`` compilation

    [<Theory; FileInlineData("AssemblyInformationalVersion_001.fs")>]
    let ``PseudoCustomAttributes - AssemblyInformationalVersion_001_fs`` compilation =
        ``PseudoCustomAttributes - Compile and Run`` compilation

    [<Theory; FileInlineData("AssemblyTitle_001.fs")>]
    let ``PseudoCustomAttributes - AssemblyTitle_001_fs`` compilation =
        ``PseudoCustomAttributes - Compile and Run`` compilation

    [<Theory; FileInlineData("AssemblyTrademark_001.fs")>]
    let ``PseudoCustomAttributes - AssemblyTrademark_001_fs`` compilation =
        ``PseudoCustomAttributes - Compile and Run`` compilation

    [<Theory; FileInlineData("AssemblyVersion_001.fs")>]
    let ``PseudoCustomAttributes - AssemblyVersion_001_fs`` compilation =
        ``PseudoCustomAttributes - Compile and Run`` compilation

    [<Theory; FileInlineData("AssemblyVersion_002.fs")>]
    let ``PseudoCustomAttributes - AssemblyVersion_002_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> compileExeAndRun
        |> shouldSucceed

    [<Theory; FileInlineData("AssemblyVersion_003.fs")>]
    let ``PseudoCustomAttributes - AssemblyVersion_003_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> withAssemblyVersion "4.5.6.7"
        |> ignoreWarnings
        |> compileExeAndRun
        |> shouldSucceed

    // FileVersionInfo reads managed metadata on Linux and macOS, so read the .rsrc version resource directly.
    let private win32VersionResource (dll: string) =
        use pe = new PEReader(File.OpenRead dll)
        let rsrc = pe.PEHeaders.SectionHeaders |> Seq.find (fun h -> h.Name = ".rsrc")
        let bytes = pe.GetSectionData(rsrc.VirtualAddress).GetContent() |> Seq.toArray
        let text = Encoding.Unicode.GetString bytes

        let value (key: string) =
            match text.IndexOf(key + "\000", StringComparison.Ordinal) with
            | -1 -> "<absent>"
            | i ->
                let rest = text.Substring(i + key.Length).TrimStart '\000'
                rest.Substring(0, rest.IndexOf '\000')

        let fixedInfo =
            [ 0..4 .. bytes.Length - 4 ] |> List.find (fun i -> BitConverter.ToUInt32(bytes, i) = 0xFEEF04BDu)

        let dotted ms ls =
            let ms, ls = BitConverter.ToUInt32(bytes, fixedInfo + ms), BitConverter.ToUInt32(bytes, fixedInfo + ls)
            $"%d{ms >>> 16}.%d{ms &&& 0xFFFFu}.%d{ls >>> 16}.%d{ls &&& 0xFFFFu}"

        dict
            [ for k in [ "InternalName"; "OriginalFilename"; "ProductVersion"; "FileVersion" ] do
                  k, value k
              "FixedFileVersion", dotted 8 12
              "FixedProductVersion", dotted 16 20 ]

    let private compileWithInformationalVersion (informationalVersion: string) =
        FSharp
            $"""
namespace N
open System.Reflection
[<assembly: AssemblyVersion("1.0.0.0")>]
[<assembly: AssemblyFileVersion("1.0.0.0")>]
[<assembly: AssemblyInformationalVersion("{informationalVersion}")>]
do ()
"""
        |> asLibrary
        |> withName "lib"
        |> ignoreWarnings
        |> compile
        |> shouldSucceed
        |> _.OutputPath.Value

    // https://github.com/dotnet/fsharp/issues/12460
    [<Theory>]
    [<InlineData("1.0.0", "1.0.0.0")>]
    [<InlineData("2.3.4.5-beta", "2.3.4.5")>]
    let ``Win32 version resource matches C#`` (informationalVersion: string, fixedProductVersion: string) =
        let actual = compileWithInformationalVersion informationalVersion |> win32VersionResource
        Assert.Equal("lib.dll", actual["InternalName"])
        Assert.Equal("lib.dll", actual["OriginalFilename"])
        Assert.Equal(informationalVersion, actual["ProductVersion"])
        Assert.Equal("1.0.0.0", actual["FileVersion"])
        Assert.Equal("1.0.0.0", actual["FixedFileVersion"])
        Assert.Equal(fixedProductVersion, actual["FixedProductVersion"])

    // The fixed product version keeps the build/revision wildcard expansion of AssemblyVersion("1.0.*").
    [<Fact>]
    let ``Win32 version resource expands wildcard informational version in fixed product version`` () =
        // The compiler's revision wraps to 65535 in the first two seconds of a UTC day; compare it as -1.
        let buildAndRevision () =
            let now = DateTime.UtcNow
            int (now - DateTime(2000, 1, 1)).TotalDays - 1, int (now.TimeOfDay.TotalSeconds / 2.0) - 1

        let beforeBuild, beforeRevision = buildAndRevision ()
        let actual = compileWithInformationalVersion "1.0.*" |> win32VersionResource
        let afterBuild, afterRevision = buildAndRevision ()

        Assert.Equal("1.0.*", actual["ProductVersion"])

        match actual["FixedProductVersion"].Split '.' |> Array.map int with
        | [| 1; 0; build; revision |] ->
            let revision = if revision = 65535 then -1 else revision
            Assert.InRange(build, beforeBuild, afterBuild)

            // Build and revision are sampled separately, so across midnight the revision may come from either day.
            if beforeBuild = afterBuild then
                Assert.InRange(revision, beforeRevision, afterRevision)
            else
                Assert.True(revision >= beforeRevision || revision <= afterRevision, $"Unexpected revision %d{revision}")
        | _ -> Assert.Fail $"""Unexpected FixedProductVersion {actual["FixedProductVersion"]}"""
