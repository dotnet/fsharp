// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.FrameworkVersionLookupTests

#nowarn "44" // LegacyReferenceResolver is obsolete

open System.IO
open System.Threading
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Service.Tests.Common
open FSharp.Compiler.Text
open FSharp.Test.Assert
open TestFramework
open Xunit

type private LookupCountingResolver() =
    let resolver = SimulatedMSBuildReferenceResolver.getResolver().Impl
    let mutable lookupCount = 0

    member _.LookupCount = lookupCount

    interface ILegacyReferenceResolver with
        member _.HighestInstalledNetFrameworkVersion() =
            Interlocked.Increment &lookupCount |> ignore
            resolver.HighestInstalledNetFrameworkVersion()

        member _.DotNetFrameworkReferenceAssembliesRootDirectory =
            resolver.DotNetFrameworkReferenceAssembliesRootDirectory

        member _.Resolve(environment, references, version, directories, architecture, fsharpCoreDir, includeDirs, implicitIncludeDir, logMessage, logDiagnostic) =
            resolver.Resolve(environment, references, version, directories, architecture, fsharpCoreDir, includeDirs, implicitIncludeDir, logMessage, logDiagnostic)

let private createProject (checker: FSharpChecker) referenceArgs =
    let dir = createTemporaryDirectory().FullName
    let fileNames = [| for i in 1 .. 3 -> Path.Combine(dir, $"File{i}.fs") |]
    fileNames |> Array.iteri (fun i fileName -> File.WriteAllText(fileName, $"module File{i + 1}\nlet x = 1\n"))

    let args =
        [| yield! mkProjectCommandLineArgsSilent (Path.Combine(dir, "Project.dll"), []) |> Array.except [ "--simpleresolution" ]
           yield! referenceArgs |]

    { checker.GetProjectOptionsFromCommandLineArgs(Path.Combine(dir, "Project.fsproj"), args) with SourceFiles = fileNames }

// For a .NET Framework project the compiler also searches for netstandard.dll by name, which needs the version.
let private netStandardSearchLookups =
#if NETCOREAPP
    0
#else
    1
#endif

[<Fact>]
let ``Files and resolved references do not add framework version lookups`` () =
    let resolver = LookupCountingResolver()
    let checker = FSharpChecker.Create(legacyReferenceResolver = LegacyReferenceResolver resolver, useTransparentCompiler = false)
    let options = createProject checker []

    let projectResults = checker.ParseAndCheckProject options |> Async.RunSynchronouslyImmediate
    projectResults.Diagnostics |> shouldBeEmpty

    for fileName in options.SourceFiles do
        let source = SourceText.ofString (File.ReadAllText fileName + "let y = 2\n")
        let _, answer = checker.ParseAndCheckFileInProject(fileName, 1, source, options) |> Async.RunSynchronouslyImmediate

        match answer with
        | FSharpCheckFileAnswer.Succeeded fileResults -> fileResults.Diagnostics |> shouldBeEmpty
        | FSharpCheckFileAnswer.Aborted -> failwith $"The check of {fileName} was aborted"

    resolver.LookupCount |> shouldEqual netStandardSearchLookups

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``An unresolved reference looks up the framework version once per project`` useTransparentCompiler =
    let resolver = LookupCountingResolver()
    let checker = FSharpChecker.Create(legacyReferenceResolver = LegacyReferenceResolver resolver, useTransparentCompiler = useTransparentCompiler)
    let options = createProject checker [ "-r:Missing.Assembly.dll" ]

    checker.ParseAndCheckProject options |> Async.RunSynchronouslyImmediate |> ignore

    resolver.LookupCount |> shouldEqual 1
