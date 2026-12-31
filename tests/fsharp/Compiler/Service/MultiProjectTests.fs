// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Compiler.UnitTests

open System
open System.IO
open System.Threading
open FSharp.Compiler.Diagnostics
open Xunit
open FSharp.Test
open FSharp.Test.Utilities
open FSharp.Test.Compiler
open FSharp.Compiler.CodeAnalysis
open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CSharp
open FSharp.Compiler.Text
open TestFramework


module MultiProjectTests =

    let AssertInMemoryCSharpReferenceIsValid () =
        let csSrc =
            """
namespace CSharpTest
{
    public class CSharpClass
    {
    }
}
            """

        let csOptions = CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        let csSyntax = CSharpSyntaxTree.ParseText(csSrc)
        let csReferences = TargetFrameworkUtil.getReferences TargetFramework.NetStandard20
        let cs = CSharpCompilation.Create("csharp_test.dll", references = csReferences.As<MetadataReference>(), syntaxTrees = [csSyntax], options = csOptions)

        let ms = new MemoryStream()
        let getStream =
            fun ct ->
                cs.Emit(ms, cancellationToken = ct) |> ignore
                ms.Position <- 0L
                ms :> Stream
                |> Some

        let stamp = DateTime.UtcNow
        let csRefProj = FSharpReferencedProject.PEReference((fun () -> stamp), DelayedILModuleReader("""Z:\csharp_test.dll""", getStream))

        let fsOptions = CompilerAssert.DefaultProjectOptions TargetFramework.Current
        let fsOptions =
            { fsOptions with
                ProjectId = Some(Guid.NewGuid().ToString())
                OtherOptions = Array.append fsOptions.OtherOptions [|"""-r:Z:\csharp_test.dll"""|]
                ReferencedProjects = [|csRefProj|] }

        let fsText =
            """
module FSharpTest

open CSharpTest

let test() =
    CSharpClass()
            """
            |> SourceText.ofString
        let _, checkAnswer =
            CompilerAssert.Checker.ParseAndCheckFileInProject("test.fs", 0, fsText, fsOptions)
            |> Async.RunSynchronouslyImmediate


        match checkAnswer with
        | FSharpCheckFileAnswer.Aborted -> failwith "check file aborted"
        | FSharpCheckFileAnswer.Succeeded(checkResults) ->
            Assert.shouldBeEmpty(checkResults.Diagnostics)
            WeakReference(ms)

    let compileFileAsDll (checker: FSharpChecker) filePath outputFilePath =
        try
            let result, _ =
                checker.Compile([|"fsc.dll";filePath;$"-o:{ outputFilePath }";"--deterministic+";"--optimize+";"--target:library"|])
                |> Async.RunSynchronouslyImmediate

            if result.Length > 0 then
                failwith "Compilation has errors."
        with
        | _ ->
            try File.Delete(outputFilePath) with | _ -> ()
            reraise()

    let createOnDisk (src: string) =
        let tmpFilePath = getTemporaryFileName ()
        let tmpRealFilePath = Path.ChangeExtension(tmpFilePath, ".fs")
        try File.Delete(tmpFilePath) with | _ -> ()
        File.WriteAllText(tmpRealFilePath, src)
        tmpRealFilePath

    let createOnDiskCompiledAsDll checker (src: string) =
        let tmpFilePath = getTemporaryFileName ()
        let tmpRealFilePath = Path.ChangeExtension(tmpFilePath, ".fs")
        try File.Delete(tmpFilePath) with | _ -> ()
        File.WriteAllText(tmpRealFilePath, src)

        let outputFilePath = Path.ChangeExtension(tmpRealFilePath, ".dll")

        try
            compileFileAsDll checker tmpRealFilePath outputFilePath
            outputFilePath
        finally
            try File.Delete(tmpRealFilePath) with | _ -> ()

    let updateFileOnDisk filePath (src: string) =
        File.WriteAllText(filePath, src)

    let updateCompiledDllOnDisk checker (dllPath: string) src =
        if not (File.Exists dllPath) then
            failwith $"File {dllPath} does not exist."

        let filePath = createOnDisk src

        try
            compileFileAsDll checker filePath dllPath
        finally
            try File.Delete(filePath) with | _ -> ()

    [<Fact>]
    let ``Using a CSharp reference project in-memory``() =
        AssertInMemoryCSharpReferenceIsValid() |> ignore

    [<Fact>]
    let ``Using a CSharp reference project in-memory and it gets GCed``() =
        let weakRef = AssertInMemoryCSharpReferenceIsValid()
        CompilerAssert.Checker.ClearLanguageServiceRootCachesAndCollectAndFinalizeAllTransients()
        GC.Collect(2, GCCollectionMode.Forced, true)
        Assert.shouldBeFalse(weakRef.IsAlive)

    [<Fact>]
    let ``Using compiler service, file referencing a DLL will correctly update when the referenced DLL file changes``() =
        let checker = CompilerAssert.Checker

        // Create an assembly with the module Script1 and function x.
        let dllPath1 =
            createOnDiskCompiledAsDll checker
                """
module Script1

let x = 1
                """

        // Create script with that uses Script1 and function x
        let filePath1 =
            createOnDisk
                """
module Script2

let x = Script1.x
                """

        try
            let fsOptions1 = CompilerAssert.DefaultProjectOptions TargetFramework.Current
            let fsOptions1 =
                { fsOptions1 with
                    ProjectId = Some(Guid.NewGuid().ToString())
                    OtherOptions = [|"-r:" + dllPath1|]
                    ReferencedProjects = [||]
                    SourceFiles = [|filePath1|] }

            // Verify that a script using Script1.x works
            let checkProjectResults1 =
                checker.ParseAndCheckProject(fsOptions1)
                |> Async.RunSynchronouslyImmediate

            Assert.Empty(checkProjectResults1.Diagnostics)

            // Create script with that uses Script1 and function x and function y
            updateFileOnDisk filePath1
                """
module Script2

let x = Script1.x
let y = Script1.y
                """

            // Verify that a script using Script1.x and Script1.y fails
            let checkProjectResults2 =
                checker.ParseAndCheckProject(fsOptions1)
                |> Async.RunSynchronouslyImmediate

            Assert.NotEmpty(checkProjectResults2.Diagnostics)

            // Create an assembly with the module Script1 and function x and function y
            updateCompiledDllOnDisk checker dllPath1
                """
module Script1

let x = 1
let y = 1
                """

            // Verify that a script using Script1.x and Script1.y fails
            let checkProjectResults3 =
                checker.ParseAndCheckProject(fsOptions1)
                |> Async.RunSynchronouslyImmediate

            Assert.Empty(checkProjectResults3.Diagnostics)

        finally
            try File.Delete(dllPath1) with | _ -> ()
            try File.Delete(filePath1) with | _ -> ()





    let private mkCountedCSharpPEReference (stamp: DateTime) =
        let csSrc =
            """
namespace CSharpTest
{
    public class CSharpClass
    {
    }
}
            """

        let csOptions = CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        let csSyntax = CSharpSyntaxTree.ParseText(csSrc)
        let csReferences = TargetFrameworkUtil.getReferences TargetFramework.NetStandard20
        let cs = CSharpCompilation.Create("csharp_test.dll", references = csReferences.As<MetadataReference>(), syntaxTrees = [csSyntax], options = csOptions)

        let mutable emitCount = 0

        let getStream ct =
            Interlocked.Increment(&emitCount) |> ignore
            let ms = new MemoryStream()
            cs.Emit(ms, cancellationToken = ct) |> ignore
            ms.Position <- 0L
            ms :> Stream |> Some

        let csRefProj = FSharpReferencedProject.PEReference((fun () -> stamp), DelayedILModuleReader("""Z:\csharp_test.dll""", getStream))

        csRefProj, (fun () -> emitCount)

    let private projectReferencing (csRefProj: FSharpReferencedProject) =
        let fsOptions = CompilerAssert.DefaultProjectOptions TargetFramework.Current

        { fsOptions with
            ProjectId = Some(Guid.NewGuid().ToString())
            OtherOptions = Array.append fsOptions.OtherOptions [|"""-r:Z:\csharp_test.dll"""|]
            ReferencedProjects = [|csRefProj|] }

    let private checkUsesCSharpClass (checker: FSharpChecker) (options: FSharpProjectOptions) =
        let fsText =
            """
module FSharpTest

open CSharpTest

let test() =
    CSharpClass()
            """
            |> SourceText.ofString

        match
            checker.ParseAndCheckFileInProject("test.fs", 0, fsText, options)
            |> Async.RunSynchronouslyImmediate
            |> snd
        with
        | FSharpCheckFileAnswer.Aborted -> failwith "check file aborted"
        | FSharpCheckFileAnswer.Succeeded checkResults -> Assert.shouldBeEmpty checkResults.Diagnostics

    // Own checker: other tests evict or clear the shared one, which recreates the incremental builder.
    let private isolatedChecker () =
        FSharpChecker.Create(useTransparentCompiler = CompilerAssert.UseTransparentCompiler)

    [<Fact>]
    let ``Reusing a CSharp reference's stamp avoids re-emitting a recreated Compilation``() =
        let checker = isolatedChecker ()
        let stamp = DateTime(2024, 1, 1)
        let csRefProj, emitCount = mkCountedCSharpPEReference stamp
        let recreatedRefProj, recreatedEmitCount = mkCountedCSharpPEReference stamp

        // A dedicated checker: concurrently running tests evict the shared checker's builder cache.
        let checker = FSharpChecker.Create(useTransparentCompiler = CompilerAssert.UseTransparentCompiler)
        let fsOptions = projectReferencing csRefProj
        checkUsesCSharpClass checker fsOptions
        Assert.Equal(1, emitCount())

        checkUsesCSharpClass checker { fsOptions with ReferencedProjects = [|recreatedRefProj|] }
        Assert.Equal(0, recreatedEmitCount())

    [<Fact>]
    let ``Changing a CSharp reference's stamp does re-emit the new Compilation``() =
        let checker = isolatedChecker ()
        let csRefProj, _ = mkCountedCSharpPEReference (DateTime(2024, 1, 1))
        let changedRefProj, changedEmitCount = mkCountedCSharpPEReference (DateTime(2024, 1, 2))

        let checker = FSharpChecker.Create(useTransparentCompiler = CompilerAssert.UseTransparentCompiler)
        let fsOptions = projectReferencing csRefProj
        checkUsesCSharpClass checker fsOptions

        checkUsesCSharpClass checker { fsOptions with ReferencedProjects = [|changedRefProj|] }
        Assert.True(changedEmitCount() >= 1)
