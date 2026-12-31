[<Xunit.Collection(nameof FSharp.Test.NotThreadSafeResourceCollection)>]
module FSharpChecker.ProjectSnapshot

open System
open System.IO
open System.Threading.Tasks
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.CodeAnalysis.ProjectSnapshot
open FSharp.Compiler.IO
open Xunit

#nowarn "57"

let private projectOptions projectFileName references referencedProjects =
    {
        ProjectFileName = projectFileName
        ProjectId = None
        SourceFiles = [| Path.ChangeExtension(projectFileName, ".fs") |]
        OtherOptions = [| for path in references -> $"-r:{path}" |]
        ReferencedProjects = referencedProjects
        IsIncompleteTypeCheckEnvironment = false
        UseScriptResolutionRules = false
        LoadTime = DateTime.UtcNow
        UnresolvedReferences = None
        OriginalLoadReferences = []
        Stamp = None
    }

let private emptySource _ path =
    async { return FSharpFileSnapshot.CreateFromString(path, "") }

let private january = DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
let private february = DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc)

let private fileSystemAnswering (stamp: DateTime) =
    { new DefaultFileSystem() with
        override _.GetLastWriteTimeShim _ = stamp
    }

let private fileSystemRejectingStats =
    { new DefaultFileSystem() with
        override _.GetLastWriteTimeShim _ = failwith "unexpected reference stat"
    }

let private withFileSystem (fileSystem: IFileSystem) (test: unit -> Task) : Task =
    task {
        let current = FileSystem

        try
            FileSystem <- fileSystem
            do! test ()
        finally
            FileSystem <- current
    }

let private mainWithLib () =
    let lib = projectOptions "Lib.fsproj" [ "LibRef.dll" ] [||]
    projectOptions "Main.fsproj" [ "MainRef.dll" ] [| FSharpReferencedProject.FSharpReference("Lib.dll", lib) |]

let private assertReferencesOnDisk (snapshot: FSharpProjectSnapshot) mainStamp libStamp =
    let libSnapshot =
        match snapshot.ReferencedProjects with
        | [| FSharpReferencedProjectSnapshot.FSharpReference(_, lib) |] -> lib
        | other -> failwith $"Expected one referenced project, got %A{other}"

    Assert.Equal<ReferenceOnDisk>([| { Path = "MainRef.dll"; LastModified = mainStamp } |], List.toArray snapshot.ReferencesOnDisk)
    Assert.Equal<ReferenceOnDisk>([| { Path = "LibRef.dll"; LastModified = libStamp } |], List.toArray libSnapshot.ReferencesOnDisk)

[<Fact>]
let ``Reference stamps come from the host when it gives them and from the file system current at build time when not`` () : Task =
    withFileSystem fileSystemRejectingStats (fun () ->
        task {
            let stamps = dict [ "MainRef.dll", january; "LibRef.dll", february ]

            let! hosted =
                FSharpProjectSnapshot.FromOptionsWithReferenceStamps(mainWithLib (), emptySource, (fun path -> stamps[path]))

            assertReferencesOnDisk hosted january february

            FileSystem <- fileSystemAnswering january
            let work = FSharpProjectSnapshot.FromOptions(mainWithLib (), emptySource)
            FileSystem <- fileSystemAnswering february

            let! built = work

            assertReferencesOnDisk built february february
        })

let private createSnapshot projectFileName referencedProjects =
    FSharpProjectSnapshot.Create(
        projectFileName = projectFileName,
        outputFileName = None,
        projectId = None,
        sourceFiles = [| FSharpFileSnapshot.CreateFromString("A.fs", "module A") |],
        referencesOnDisk = [],
        otherOptions = [],
        referencedProjects = referencedProjects,
        isIncompleteTypeCheckEnvironment = false,
        useScriptResolutionRules = false,
        loadTime = DateTime(1234, 5, 6),
        unresolvedReferences = None,
        originalLoadReferences = [],
        stamp = None
    )

let private ilModuleReference outputFile =
    FSharpReferencedProjectSnapshot.ILModuleReference(outputFile, (fun () -> DateTime(1234, 5, 6)), (fun () -> failwith "Not read"))

let private libA = createSnapshot "LibA.fsproj" [||]
let private libB = createSnapshot "LibB.fsproj" [||]

let private referencingProject () =
    createSnapshot
        "App.fsproj"
        [|
            FSharpReferencedProjectSnapshot.FSharpReference("LibA.dll", libA)
            FSharpReferencedProjectSnapshot.FSharpReference("LibB.dll", libB)
            ilModuleReference "LibC.dll"
        |]

[<Fact>]
let ``Replace referenced projects replaces references with the same output file`` () =
    let snapshot = referencingProject ()
    let newLibA = createSnapshot "LibA.fsproj" [||]
    let newLibC = ilModuleReference "LibC.dll"

    let result =
        snapshot.Replace([| FSharpReferencedProjectSnapshot.FSharpReference("LibA.dll", newLibA); newLibC |])

    match result.ReferencedProjects with
    | [| FSharpReferencedProjectSnapshot.FSharpReference("LibA.dll", a)
         FSharpReferencedProjectSnapshot.FSharpReference("LibB.dll", b)
         c |] ->
        Assert.Same(newLibA, a)
        Assert.Same(libB, b)
        Assert.Same(newLibC, c)
    | references -> failwith $"Unexpected references: %A{references}"

    Assert.Same(snapshot.ProjectConfig, result.ProjectConfig)
    Assert.Same(snapshot.SourceFiles, result.SourceFiles)

[<Fact>]
let ``Replace referenced projects can change the kind of a reference`` () =
    let snapshot = referencingProject ()
    let newLibB = ilModuleReference "LibB.dll"

    let result = snapshot.Replace([| newLibB |])

    Assert.Same(snapshot.ReferencedProjects[0], result.ReferencedProjects[0])
    Assert.Same(newLibB, result.ReferencedProjects[1])
    Assert.Same(snapshot.ReferencedProjects[2], result.ReferencedProjects[2])

[<Fact>]
let ``Replace referenced projects ignores references with other output files`` () =
    let snapshot = referencingProject ()

    let result =
        snapshot.Replace([| FSharpReferencedProjectSnapshot.FSharpReference("Other.dll", libA) |])

    Assert.Same(snapshot.ReferencedProjects, result.ReferencedProjects)
