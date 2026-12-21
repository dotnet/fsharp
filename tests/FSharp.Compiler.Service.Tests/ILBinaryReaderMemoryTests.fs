// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.ILBinaryReaderMemoryTests

open System
open System.Collections.Generic
open System.IO
open System.IO.MemoryMappedFiles
open System.Reflection
open FSharp.Compiler.AbstractIL.ILBinaryReader
open FSharp.Compiler.IO
open Xunit

let private instanceFields =
    BindingFlags.Instance ||| BindingFlags.Public ||| BindingFlags.NonPublic

let rec private allFields (ty: Type | null) =
    match ty with
    | Null -> Seq.empty
    | NonNull ty -> Seq.append (ty.GetFields instanceFields) (allFields ty.BaseType)

/// Calls `visit` with the path of every object reachable from `root` through instance fields and array items, each once.
/// The walk does not go below an object for which `visit` returns false.
/// Weakly held data is not reached: a weak reference has no field pointing to its target.
let private walkReachable (root: obj) (visit: string -> obj -> bool) =
    let visited = HashSet<obj>(HashIdentity.Reference)
    let queue = Queue<obj * string>()

    let enqueue path (value: objnull) =
        match value with
        | NonNull value when not (value.GetType().IsPrimitive) && visited.Add value -> queue.Enqueue(value, path)
        | _ -> ()

    enqueue (root.GetType().Name) root

    while queue.Count > 0 do
        let value, path = queue.Dequeue()

        if visit path value then
            match value with
            | :? Array as array -> array |> Seq.cast<obj> |> Seq.iteri (fun i o -> enqueue $"{path}[{i}]" o)
            | value ->
                for field in allFields (value.GetType()) do
                    enqueue $"{path}.{field.Name}" (field.GetValue value)

/// The metadata of a stable file is held weakly (see `WeakByteFile`) so that it can be dropped under memory
/// pressure and re-read on demand. Capturing a view over it, for example in a lazy value, defeats that.
let private assertDoesNotRetainMetadata (root: obj) =
    walkReachable root (fun path value ->
        match value with
        | :? ByteMemory -> failwith $"The metadata view is retained by: {path}"
        | _ -> true)

let private readerOptions =
    {
        pdbDirPath = None
        reduceMemoryUsage = ReduceMemoryFlag.Yes
        metadataOnly = MetadataOnlyFlag.Yes
        tryGetMetadataSnapshot = fun _ -> None
    }

let private withCopyInPackagesDirectory (source: string) (action: string -> unit) =
    // The bytes are only held weakly for files that look stable, which is decided by location (`IsStableFileHeuristic`).
    let directory =
        Path.Combine(FileSystem.GetTempPathShim(), "packages", Guid.NewGuid().ToString())
        |> FileSystem.DirectoryCreateShim

    let path = Path.Combine(directory, "TestAssembly.dll")
    FileSystem.CopyShim(source, path, false)

    try
        action path
    finally
        FileSystem.FileDeleteShim path
        FileSystem.DirectoryDeleteShim directory

[<Fact>]
let ``Reading type defs does not retain the metadata view`` () =
    withCopyInPackagesDirectory typeof<FactAttribute>.Assembly.Location (fun path ->
        let reader = OpenILModuleReader path readerOptions

        // The lazily read parts of the type defs, such as the interface impls, are left unforced on purpose.
        assertDoesNotRetainMetadata (reader.ILModuleDef.TypeDefs.AsArray()))

[<Fact>]
let ``Manifest resources of an assembly are slices of one memory mapped file`` () =
    let assembly = typeof<option<int>>.Assembly

    withCopyInPackagesDirectory assembly.Location (fun path ->
        let reader = OpenILModuleReader path readerOptions
        let resources = reader.ILModuleDef.Resources.AsList() |> List.filter _.Location.IsLocal

        Assert.True(resources.Length > 1, "The assembly needs several resources for the test to tell one section from many.")

        let sections = HashSet<MemoryMappedFile>(HashIdentity.Reference)

        walkReachable (resources |> List.map _.Location |> List.toArray) (fun _ value ->
            match value with
            | :? MemoryMappedFile as section ->
                sections.Add section |> ignore
                false
            | _ -> true)

        Assert.Equal(1, sections.Count)

        for resource in resources do
            match assembly.GetManifestResourceStream resource.Name with
            | null -> failwith $"{resource.Name} is not a manifest resource of {assembly}"
            | stream ->
                use stream = stream
                use expected = new MemoryStream()
                stream.CopyTo expected
                Assert.Equal<byte>(expected.ToArray(), resource.GetBytes().ToArray()))

[<Fact>]
let ``Manifest resources read before and after a collection share one view`` () =
    withCopyInPackagesDirectory typeof<option<int>>.Assembly.Location (fun path ->
        let reader = OpenILModuleReader path readerOptions

        let resources =
            reader.ILModuleDef.Resources.AsList() |> List.filter _.Location.IsLocal |> List.toArray

        // The first slice stays in use, as a lazily unpickled signature keeps one, while the collector runs.
        let first = resources[0].GetBytes()
        GC.Collect()
        GC.WaitForPendingFinalizers()
        GC.Collect()
        let second = resources[1].GetBytes()

        Assert.True(first.Length > 0 && second.Length > 0, "An empty slice points into no view.")

        let views = HashSet<MemoryMappedViewAccessor>(HashIdentity.Reference)

        walkReachable [| box first; box second |] (fun _ value ->
            match value with
            | :? MemoryMappedViewAccessor as view ->
                views.Add view |> ignore
                false
            | _ -> true)

        Assert.Equal(1, views.Count))
