// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module Analyzers.CliTests

open System
open System.IO
open System.IO.Compression
open System.Diagnostics
open System.Text
open System.Text.Json
open System.Threading
open System.Xml.Linq
open Xunit
open FSharp.Compiler
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.Diagnostics.ExtendedData
open FSharp.Compiler.Text
open FSharp.Analyzers.Cli
open FSharp.Test
open FSharp.Test.Compiler

let private contentHash text =
    AnalyzerTree.Source("Code.fs", lazy SourceText.ofString text).ContentHash

/// A fix "title:line,column,endLine,endColumn,oldText,newText" with '|' between edits.
let private fix text (spec: string) =
    let title, edits = spec.Split(':', 2)[0], spec.Split(':', 2)[1]

    {
        Fixes.DiagnosticId = "ID"
        Fixes.Title = title
        Fixes.Edits =
            [
                for edit in edits.Split '|' ->
                    let parts = edit.Split ','

                    {
                        Range =
                            Range.mkRange
                                "Code.fs"
                                (Position.mkPos (int parts[0]) (int parts[1]))
                                (Position.mkPos (int parts[2]) (int parts[3]))
                        OldText = parts[4]
                        NewText = parts[5]
                        ContentHash = contentHash text
                        IsNewFile = false
                        MergeLines = false
                    }
            ]
    }

[<Theory>]
[<InlineData("let a = 1", "A:1,8,1,9,1,2", "let a = 2", "")>]
[<InlineData("a\r\nbb\r\nc", "A:2,0,2,2,bb,x;B:3,0,3,1,c,y", "a\r\nx\r\ny", "")>]
[<InlineData("a\rbb\rc", "A:1,2,1,4,bb,x;B:1,5,1,6,c,y", "a\rx\ry", "")>]
[<InlineData("abc", "A:1,0,1,2,ab,x;B:1,1,1,3,bc,y", "xc", "B: it overlaps another fix")>]
[<InlineData("abc", "A:1,0,1,1,z,x", "abc", "A: the source changed since it was checked")>]
[<InlineData("abc", "A:1,1,1,1,,x;B:1,1,1,1,,y", "axbc", "B: it overlaps another fix")>]
[<InlineData("abc", "A:1,0,1,1,a,x;B:1,1,1,1,,y", "xybc", "")>]
[<InlineData("abc", "A:1,0,1,1,a,x|1,2,1,3,c,z", "xbz", "")>]
[<InlineData("abc", "A:1,0,1,1,a,x|1,5,1,6,q,z", "abc", "A: the source changed since it was checked")>]
let ``Fixes apply in one pass unless stale or overlapping`` (text: string, fixes: string, expected: string, refused: string) =
    let accepted, refusals =
        Fixes.planFiles (Map [ "Code.fs", Some text ]) [ for spec in fixes.Split ';' -> fix text spec ]

    let applied = AnalyzerFixPlanner.apply (Map [ "Code.fs", Some text ]) accepted
    Assert.Equal(expected, Map.tryFind "Code.fs" applied |> Option.defaultValue text)

    Assert.Equal(
        refused,
        refusals
        |> List.map (fun r -> $"{r.Fix.Title}: {r.Reason}")
        |> String.concat "\n"
    )

[<Theory>]
[<InlineData("utf-8", false)>]
[<InlineData("utf-8", true)>]
[<InlineData("utf-16", true)>]
let ``Fixed files keep their encoding`` (name: string, bom: bool) =
    let encoding: Encoding =
        if name = "utf-8" then
            UTF8Encoding(bom)
        else
            UnicodeEncoding(false, bom)

    let path =
        Path.Combine(TestFramework.createTemporaryDirectory().FullName, "Code.fs")

    File.WriteAllText(path, "let s = \"é\"\n", encoding)
    let text, _ = Fixes.read path
    Assert.True(Fixes.writeFiles (Map [ path, Some text ]) (Map [ path, text.Replace("é", "ü") ]))
    Assert.Equal<byte>(Array.append (encoding.GetPreamble()) (encoding.GetBytes "let s = \"ü\"\n"), File.ReadAllBytes path)

[<Fact>]
let ``A stale file is not overwritten`` () =
    let path =
        Path.Combine(TestFramework.createTemporaryDirectory().FullName, "Code.fs")

    File.WriteAllText(path, "edited")
    Assert.False(Fixes.writeFiles (Map [ path, Some "checked" ]) (Map [ path, "fixed" ]))
    Assert.Equal("edited", File.ReadAllText path)

[<Theory>]
[<InlineData(true)>]
[<InlineData(false)>]
let ``A multi-file fix keeps all targets when a later target is read-only or not text`` readOnly =
    Assert.SkipWhen(readOnly && not (OperatingSystem.IsWindows()), "Only Windows refuses to replace a read-only file.")
    let directory = TestFramework.createTemporaryDirectory().FullName
    let first, second = Path.Combine(directory, "A.fs"), Path.Combine(directory, "B.txt")
    File.WriteAllText(first, "a")

    if readOnly then
        File.WriteAllText(second, "b")
        File.SetAttributes(second, FileAttributes.ReadOnly)
    else
        File.WriteAllBytes(second, [| 0xC3uy |])

    try
        Assert.False(Fixes.writeFiles (Map [ first, Some "a"; second, Some "b" ]) (Map [ first, "x"; second, "y" ]))
        Assert.Equal("a", File.ReadAllText first)
    finally
        File.SetAttributes(second, FileAttributes.Normal)

[<Fact>]
let ``Cross-file fixes refuse as a unit and line insertions batch without duplicates`` () =
    let source, api = "Code.fs", "PublicAPI.Unshipped.txt"

    let make name =
        let code = fix "abc" "Change:1,0,1,1,a,A"

        let edit =
            { code.Edits.Head with
                Range = Range.mkRange api (Position.mkPos 1 0) (Position.mkPos 1 0)
                OldText = ""
                NewText = name + "\r\n"
                ContentHash = contentHash ""
                IsNewFile = true
                MergeLines = true
            }

        { code with Edits = [ edit ] }

    let files = Map [ source, Some "abc"; api, None ]

    let accepted, refused =
        Fixes.planFiles files [ make "Zulu"; make "alpha"; make "Zulu" ]

    Assert.Empty refused
    Assert.Equal("alpha\r\nZulu\r\n", (AnalyzerFixPlanner.apply files accepted)[api])

    let both =
        { make "member" with
            Edits = (fix "abc" "Change:1,0,1,1,a,A").Edits @ (make "member").Edits
        }

    let stale = files.Add(api, Some "other")
    let accepted, refused = Fixes.planFiles stale [ both ]
    Assert.Empty accepted
    Assert.Single refused |> ignore

[<Fact>]
let ``Line insertions keep a leading break in any line ending`` () =
    let insert line =
        let code = fix "x" $"Add:1,1,1,1,,{line}"
        { code with Edits = [ { code.Edits.Head with MergeLines = true } ] }

    let files = Map [ "Code.fs", Some "x" ]
    let accepted, refused = Fixes.planFiles files [ insert "a\n"; insert "\r\nb\r\n" ]
    Assert.Empty refused
    Assert.Equal("x\na\nb\n", (AnalyzerFixPlanner.apply files accepted)["Code.fs"])

let private emptyStringRule =
    """
open FSharp.Analyzers

[<AnalyzerExport>]
let register () =
    analyzer
        [ rule "CLI0001" {
              title "Empty string"
              category "Style"
              description "Use a named empty string value"
              helpLink "https://example.test/CLI0001"
              onSyntax (fun (c: Context<ISynConstString>) ->
                  if Some c.Node.Text = Some "" then
                      Diagnostic.create c.Span MESSAGE
                      |> Diagnostic.withFix "Use String.Empty" [ { Span = c.Span; NewText = "System.String.Empty" } ]
                      |> c.Emit)
          } ]
"""

/// The temp directory with symlinks resolved. MSBuild 18.10 spells a symlinked root both ways (macOS $TMPDIR, dotnet/msbuild#15801).
let private tempRoot =
    let rec resolve (path: string) =
        match Path.GetDirectoryName path with
        | null -> path
        | parent ->
            let path = Path.Combine(resolve parent, Path.GetFileName path)

            match Directory.ResolveLinkTarget(path, true) with
            | null -> path
            | target -> target.FullName

    resolve (Path.TrimEndingDirectorySeparator(Path.GetTempPath()))

let private inNewDirectory test =
    let directory =
        Directory.CreateDirectory(Path.Combine(tempRoot, $"fsharp-analyze-{Guid.NewGuid():N}")).FullName

    try
        for file in [ "Directory.Build.props"; "Directory.Build.targets"; "Directory.Packages.props" ] do
            File.WriteAllText(Path.Combine(directory, file), "<Project />")

        test directory
    finally
        Directory.Delete(directory, true)

let private repoRoot =
    Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "..", "..", ".."))

let private writeProject (path: string) (properties: string) (items: string) =
    File.WriteAllText(
        path,
        $"""<Project Sdk="Microsoft.NET.Sdk">
  <!-- The compiler and F# targets of this repository, as the SDK of a release that ships them. -->
  <PropertyGroup>
    <LoadLocalFSharpBuild>True</LoadLocalFSharpBuild>
    <LocalFSharpCompilerPath>{repoRoot}</LocalFSharpCompilerPath>
    <LocalFSharpCompilerConfiguration>{TestFramework.initialConfig.BUILD_CONFIG}</LocalFSharpCompilerConfiguration>
  </PropertyGroup>
  <Import Project="{Path.Combine(repoRoot, "UseLocalCompiler.Directory.Build.props")}" />
  <PropertyGroup>
    {properties}
    <TargetFramework Condition="'$(TargetFrameworks)' == ''">net{Environment.Version.Major}.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    {items}
  </ItemGroup>
</Project>"""
    )

let private writeApp directory (source: string) bom items =
    let project, code = Path.Combine(directory, "App.fsproj"), Path.Combine(directory, "Code.fs")
    writeProject project "" ($"""<Compile Include="Code.fs" />""" + items)
    File.WriteAllText(code, source, UTF8Encoding bom)
    project, code

let private dotnetResult (arguments: string) =
    let start =
        ProcessStartInfo("dotnet", arguments, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true)

    use child = Process.Start start
    let output = child.StandardOutput.ReadToEnd()
    child.WaitForExit()
    child.ExitCode, output

let private dotnetOutput arguments =
    let exitCode, output = dotnetResult arguments
    Assert.True((exitCode = 0), output)
    output

let private dotnet (arguments: string) =
    dotnetOutput (arguments + " -nr:false") |> ignore

[<Fact>]
let ``Contracts dependencies keep FCS consumers Roslyn free`` () =
    inNewDirectory (fun directory ->
        let project =
            Path.Combine(repoRoot, "src", "FSharp.Analyzers.Contracts", "FSharp.Analyzers.Contracts.fsproj")
        dotnet $"pack \"{project}\" -c {TestFramework.initialConfig.BUILD_CONFIG} --no-build -o \"{directory}\" -p:BuildProjectReferences=false"
        use package = ZipFile.OpenRead(Directory.GetFiles(directory, "*.nupkg") |> Array.exactlyOne)
        use manifest = package.GetEntry("FSharp.Analyzers.Contracts.nuspec").Open()
        let dependencies =
            XDocument.Load(manifest).Descendants()
            |> Seq.filter (fun element -> element.Name.LocalName = "dependency")
            |> Seq.map (fun element -> element.Attribute(XName.Get "id").Value)
            |> Seq.toList
        Assert.Equal<string list>([ "FSharp.Core" ], dependencies))

/// .NET SDK 12 resolves the analyzers/dotnet/fs assets of packages for F# projects.
let private sdkResolvesFSharpAnalyzers () =
    int ((dotnetOutput "--version").Split('.')[0]) >= 12

let private runJson project args =
    use out = new StringWriter()
    use error = new StringWriter()

    let exitCode =
        Program.run (project :: "--format" :: "json" :: args) out error CancellationToken.None

    exitCode, string out, string error

/// The IDs of the project's CLI0001 diagnostics and of the applied fixes.
let private analyze project args =
    let exitCode, output, error = runJson project args
    Assert.True((exitCode = 0), error)
    use json = JsonDocument.Parse output

    let ids name =
        [
            for item in json.RootElement.GetProperty(name: string).EnumerateArray() -> item.GetProperty("id").GetString()
        ]

    ids "diagnostics" |> List.filter _.StartsWith("CLI"), ids "applied"

[<Fact>]
let ``The CLI reports analyzer diagnostics of an SDK project and applies their fixes`` () =
    let analyzer =
        compileAnalyzer
            "CliAnalyzer"
            ("module CliAnalyzer\n"
             + emptyStringRule.Replace("MESSAGE", "\"Use String.Empty\""))

    inNewDirectory (fun directory ->
        let library = Path.Combine(directory, "Lib", "Lib.fsproj")
        Directory.CreateDirectory(Path.GetDirectoryName library) |> ignore
        writeProject library "<TargetFramework>netstandard2.0</TargetFramework>" """<Compile Include="Lib.fs" />"""
        File.WriteAllText(Path.Combine(directory, "Lib", "Lib.fs"), "module Lib\nlet value = 1\n")

        // The unbuilt project reference must be built, or Lib.value would not resolve and the check would fail.
        let project, code =
            writeApp directory "module Code\nlet a = \"\"\nlet b = \"\"\nlet c = Lib.value\n" true
                $"""<ProjectReference Include="{library}" /><Analyzer Include="{analyzer}" />"""

        // A built project has an up-to-date compilation, which design-time builds must not skip.
        dotnet $"build \"{project}\""
        Assert.Equal(([ "CLI0001"; "CLI0001" ], []), analyze project [])
        Assert.Equal((([]: string list), [ "CLI0001"; "CLI0001" ]), analyze project [ "--fix" ])
        Assert.Equal("module Code\nlet a = System.String.Empty\nlet b = System.String.Empty\nlet c = Lib.value\n", File.ReadAllText code)
        Assert.Equal<byte>(UTF8Encoding(true).GetPreamble(), File.ReadAllBytes(code)[0..2]))

[<Fact>]
let ``MSBuild and CLI honor linked source editorconfigs and generated global options`` () =
    let analyzer =
        compileAnalyzer
            "CliConfigAnalyzer"
            ("module CliConfigAnalyzer\n"
             + emptyStringRule.Replace(
                 "MESSAGE",
                 """(match c.GlobalOptions.TryGetValue "build_property.ConfiguredName", c.Options.TryGetValue "build_metadata.Compile.ConfiguredMetadata" with ValueSome "Visible", ValueSome "FromMetadata" -> "Configured" | _ -> failwith "Missing generated options")"""
             ))

    inNewDirectory (fun directory ->
        let projectDirectory = Directory.CreateDirectory(Path.Combine(directory, "app")).FullName
        let sourceDirectory = Directory.CreateDirectory(Path.Combine(directory, "linked source")).FullName
        let project = Path.Combine(projectDirectory, "App.fsproj")
        let config = Path.Combine(sourceDirectory, ".editorconfig")
        File.WriteAllText(Path.Combine(sourceDirectory, "Code.fs"), "module Code\nlet a = \"\"")
        File.WriteAllText(Path.Combine(directory, ".globalconfig"), "dotnet_diagnostic.CLI0001.severity = suggestion")

        writeProject
            project
            "<ConfiguredName>Visible</ConfiguredName>"
            $"""<Compile Include="../linked source/Code.fs" ConfiguredMetadata="FromMetadata" /><Analyzer Include="{analyzer}" /><CompilerVisibleProperty Include="ConfiguredName" /><CompilerVisibleItemMetadata Include="Compile" MetadataName="ConfiguredMetadata" />"""

        for configured, expected in [ "none", ""; "warning", "warning"; "error", "error"; "silent", ""; "suggestion", "info" ] do
            File.WriteAllText(config, $"[*.fs]\ndotnet_diagnostic.CLI0001.severity = {configured}")

            let exitCode, output = dotnetResult $"build \"{project}\" -nr:false"
            Assert.Equal((if expected = "error" then 1 else 0), exitCode)
            Assert.DoesNotContain("AD0001", output)

            if expected = "warning" || expected = "error" then
                Assert.Contains($"{expected} CLI0001", output)

            let exitCode, stdout, stderr = runJson project []
            Assert.Equal((if expected = "error" then 1 else 0), exitCode)
            Assert.DoesNotContain("AD0001", stdout + stderr)
            use json = JsonDocument.Parse stdout

            let severities =
                [ for diagnostic in json.RootElement.GetProperty("diagnostics").EnumerateArray() do
                      if diagnostic.GetProperty("id").GetString() = "CLI0001" then
                          Assert.Equal("Empty string", diagnostic.GetProperty("title").GetString())
                          Assert.Equal("Style", diagnostic.GetProperty("category").GetString())
                          Assert.Equal("Use a named empty string value", diagnostic.GetProperty("description").GetString())
                          Assert.Equal("https://example.test/CLI0001", diagnostic.GetProperty("helpLink").GetString())
                          diagnostic.GetProperty("severity").GetString() ]

            Assert.Equal<string list>((if expected = "" then [] else [ expected ]), severities)

        File.Delete config
        Assert.Equal(([ "CLI0001" ], []), analyze project [])
        let exitCode, output = dotnetResult $"build \"{project}\" -nr:false"
        Assert.Equal(0, exitCode)
        Assert.DoesNotContain("warning CLI0001", output)
        Assert.DoesNotContain("error CLI0001", output))

[<Theory>]
[<InlineData(null, "#nullable enable\nmodule Code\nval Code.a : string\nval Code.z : int\n")>]
[<InlineData("module Code", "module Code\nval Code.a : string\nval Code.z : int\n")>]
let ``The shipped PublicApi fix writes separate sorted entries without editing source`` original expected =
    inNewDirectory (fun directory ->
        let shipped = Path.Combine(directory, "PublicAPI.Shipped.txt")
        let unshipped = Path.Combine(directory, "PublicAPI.Unshipped.txt")

        if not (isNull original) then
            File.WriteAllText(shipped, "")
            File.WriteAllText(unshipped, original)

        let analyzer =
            Path.Combine(AppContext.BaseDirectory, "FSharp.Analyzers.PublicApi.dll")

        let source = "module Code\nlet z = 1\nlet a = \"a\"\n"
        let project, code = writeApp directory source false $"""<Analyzer Include="{analyzer}" />"""

        let defaults =
            Path.Combine(repoRoot, "src", "FSharp.Analyzers.PublicApi", "buildTransitive", "FSharp.Analyzers.PublicApi.targets")

        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", $"""<Import Project="{defaults}" /></Project>"""))
        let result, output, error = runJson project [ "--fix" ]

        Assert.True((result = 0), output + error)
        Assert.True(File.Exists shipped, output + error)
        Assert.Equal("", File.ReadAllText shipped)
        Assert.Equal(expected, File.ReadAllText unshipped)
        Assert.Equal(source, File.ReadAllText code)
        use json = JsonDocument.Parse output

        Assert.DoesNotContain(
            json.RootElement.GetProperty("diagnostics").EnumerateArray(),
            fun diagnostic -> diagnostic.GetProperty("id").GetString() = "RS0016"
        ))

[<Theory>]
[<InlineData("BannedApi")>]
[<InlineData("PublicApi")>]
let ``Shipped analyzer projects pack analyzer assets rather than compiler dependencies`` name =
    inNewDirectory (fun directory ->
        let project =
            Path.Combine(repoRoot, "src", "FSharp.Analyzers." + name, "FSharp.Analyzers." + name + ".fsproj")

        // The test project builds the contracts in its own configuration, so the analyzer packs against those.
        dotnet $"pack \"{project}\" -c {TestFramework.initialConfig.BUILD_CONFIG} -o \"{directory}\" -p:BuildProjectReferences=false"

        use package =
            ZipFile.OpenRead(Directory.GetFiles(directory, "*.nupkg") |> Array.exactlyOne)

        let paths = package.Entries |> Seq.map _.FullName |> Seq.toList
        use manifest =
            package.Entries
            |> Seq.find (fun entry -> entry.FullName.EndsWith(".nuspec", StringComparison.Ordinal))
            |> _.Open()
        let dependencies =
            XDocument.Load(manifest).Descendants()
            |> Seq.filter (fun element -> element.Name.LocalName = "dependency")
            |> Seq.map (fun element -> element.Attribute(XName.Get "id").Value)
            |> Seq.toList
        Assert.Equal<string list>([], dependencies)
        Assert.Contains($"analyzers/dotnet/fs/FSharp.Analyzers.{name}.dll", paths)
        Assert.DoesNotContain(paths, fun path -> path.EndsWith("FSharp.Compiler.Service.dll", StringComparison.Ordinal))
        Assert.DoesNotContain(paths, fun path -> path.EndsWith("FSharp.Core.dll", StringComparison.Ordinal))
        Assert.DoesNotContain(paths, fun path -> path.EndsWith("FSharp.Analyzers.Contracts.dll", StringComparison.Ordinal))

        Assert.DoesNotContain(
            paths,
            fun path ->
                path.StartsWith("analyzers/dotnet/fs/Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("analyzers/dotnet/fs/System.Composition", StringComparison.OrdinalIgnoreCase)
        )

        if name = "PublicApi" then
            Assert.Contains("buildTransitive/FSharp.Analyzers.PublicApi.targets", paths))

[<Fact>]
let ``An analyzer project packs into a package that consumers activate without MSBuild authoring`` () =
    let helper =
        compileAnalyzer "AnalyzerHelper" "module AnalyzerHelper\nlet message () = \"Use String.Empty\""

    let contracts = typeof<FSharp.Analyzers.AnalyzerExportAttribute>.Assembly.Location

    let targets folder =
        Path.GetFullPath(
            Path.Combine(
                __SOURCE_DIRECTORY__,
                "..",
                "..",
                "..",
                "src",
                "FSharp.Analyzers.Authoring",
                folder,
                "FSharp.Analyzers.Authoring.targets"
            )
        )

    inNewDirectory (fun directory ->
        let author = Path.Combine(directory, "Author", "Author.fsproj")
        Directory.CreateDirectory(Path.GetDirectoryName author) |> ignore

        File.WriteAllText(
            Path.Combine(directory, "Author", "Analyzer.fs"),
            "module SampleAnalyzer\n"
            + emptyStringRule.Replace("MESSAGE", "(AnalyzerHelper.message ())")
        )

        writeProject
            author
            $"""<TargetFrameworks>netstandard2.1;net{Environment.Version.Major}.0</TargetFrameworks><PackageId>Sample.Analyzer</PackageId><Version>1.0.0</Version><AssemblyName>Sample.Analyzer</AssemblyName>
    <CustomAfterMicrosoftCommonTargets>{targets "build"}</CustomAfterMicrosoftCommonTargets>
    <CustomAfterMicrosoftCommonCrossTargetingTargets>{targets "buildMultiTargeting"}</CustomAfterMicrosoftCommonCrossTargetingTargets>"""
            $"""<Compile Include="Analyzer.fs" /><Reference Include="{contracts}" /><Reference Include="{helper}" />"""

        let pack feed options =
            dotnet $"pack \"{author}\" -c Release -o \"{feed}\" {options}"
            use package = ZipFile.OpenRead(Path.Combine(feed, "Sample.Analyzer.1.0.0.nupkg"))
            use nuspec = new StreamReader(package.GetEntry("Sample.Analyzer.nuspec").Open())
            Assert.DoesNotContain("<dependency", nuspec.ReadToEnd())

            [
                for entry in package.Entries do
                    if
                        entry.FullName.StartsWith "analyzers/"
                        || entry.FullName.StartsWith "build"
                        || entry.FullName.StartsWith "lib/"
                    then
                        entry.FullName
            ]
            |> List.sort
            |> String.concat " "

        let feed = Path.Combine(directory, "feed")

        let expected =
            "analyzers/dotnet/fs/AnalyzerHelper.dll analyzers/dotnet/fs/Sample.Analyzer.dll"

        Assert.Equal(expected, pack feed "")
        Assert.Equal(expected, pack (Path.Combine(directory, "feed-no-build")) "--no-build")

        let consumer = Path.Combine(directory, "Consumer", "Consumer.fsproj")
        Directory.CreateDirectory(Path.GetDirectoryName consumer) |> ignore
        File.WriteAllText(Path.Combine(directory, "Consumer", "Code.fs"), "module Code\nlet a = \"\"\n")

        let writeConsumer excluded =
            writeProject
                consumer
                $"""<RestoreSources>{feed}</RestoreSources><RestorePackagesPath>{Path.Combine(directory, "packages")}</RestorePackagesPath>"""
                $"""<Compile Include="Code.fs" /><PackageReference Include="Sample.Analyzer" Version="1.0.0" {excluded} />"""

        writeConsumer ""
        // Earlier SDKs do not resolve F# analyzer assets; the platform targets SDK 12 and later.
        Assert.Equal(((if sdkResolvesFSharpAnalyzers () then [ "CLI0001" ] else []), []), analyze consumer [])

        // A reference that excludes analyzer assets turns the package's analyzer off, as for Roslyn analyzers.
        writeConsumer """ExcludeAssets="analyzers" """
        Assert.Equal(([], []), analyze consumer []))

[<Fact>]
let ``Fixes of several rules apply one ID at a time, each after a new check, as dotnet format applies them`` () =
    // CLI0001 and CLI0002 undo each other; CLI0003 is an info diagnostic.
    let analyzer =
        compileAnalyzerModule
            "SweepAnalyzer"
            """
let private replace id level (oldText: string) (newText: string) =
    rule id {
        onSyntax (fun (c: Context<ISynConstString>) ->
            if Some c.Node.Text = Some oldText then
                Diagnostic.create c.Span id
                |> Diagnostic.withSeverity level
                |> Diagnostic.withFix id [ { Span = c.Span; NewText = $"\"{newText}\"" } ]
                |> c.Emit)
    }

[<AnalyzerExport>]
let register () =
    analyzer [ replace "CLI0002" Severity.Warning "x" ""; replace "CLI0001" Severity.Warning "" "x"; replace "CLI0003" Severity.Info "i" "j" ]
"""

    inNewDirectory (fun directory ->
        let project, code =
            writeApp directory "module Code\nlet a = \"\"\nlet b = \"x\"\nlet c = \"i\"\n" false $"""<Analyzer Include="{analyzer}" />"""
        dotnet $"build \"{project}\""
        Assert.Equal(([ "CLI0001"; "CLI0002"; "CLI0003" ], []), analyze project [ "--fix:CLI0003" ])
        Assert.Equal("module Code\nlet a = \"\"\nlet b = \"x\"\nlet c = \"i\"\n", File.ReadAllText code)
        Assert.Equal(([ "CLI0001"; "CLI0001"; "CLI0003" ], [ "CLI0001"; "CLI0002"; "CLI0002" ]), analyze project [ "--fix" ])
        Assert.Equal("module Code\nlet a = \"\"\nlet b = \"\"\nlet c = \"i\"\n", File.ReadAllText code)
        Assert.Equal(([ "CLI0002"; "CLI0002" ], [ "CLI0001"; "CLI0001"; "CLI0003" ]), analyze project [ "--fix"; "--severity"; "info" ])
        Assert.Equal("module Code\nlet a = \"x\"\nlet b = \"x\"\nlet c = \"j\"\n", File.ReadAllText code))

[<Fact>]
let ``Fixes are not applied when an analyzer input changed during the check`` () =
    // The rule rewrites its input as a concurrent edit would, so the check saw an input that is no longer on disk.
    let analyzer =
        compileAnalyzerModule
            "InputAnalyzer"
            """
[<AnalyzerExport>]
let register () =
    configured [ "CLI0001" ] (fun project ->
        [ rule "CLI0001" {
              onSyntax (fun (c: Context<ISynConstString>) ->
                  System.IO.File.AppendAllText(project.AdditionalFiles.Head.Path, "x")

                  if Some c.Node.Text = Some "" then
                      Diagnostic.create c.Span "Use String.Empty"
                      |> Diagnostic.withFix "Use String.Empty" [ { Span = c.Span; NewText = "System.String.Empty" } ]
                      |> c.Emit)
          } ])
"""

    inNewDirectory (fun directory ->
        let source = "module Code\nlet a = \"\"\n"
        let project, code =
            writeApp directory source false $"""<Analyzer Include="{analyzer}" /><AdditionalFiles Include="input.txt" />"""
        File.WriteAllText(Path.Combine(directory, "input.txt"), "")

        dotnet $"build \"{project}\""
        Assert.Equal(([ "CLI0001" ], []), analyze project [ "--fix" ])
        Assert.Equal(source, File.ReadAllText code))
