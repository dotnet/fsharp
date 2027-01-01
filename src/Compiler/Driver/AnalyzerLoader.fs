// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal FSharp.Compiler.AnalyzerLoader

open System
open System.Collections.Concurrent
open System.IO
open System.Reflection
open System.Security.Cryptography
open System.Text
open System.Threading
open Internal.Utilities.Library
open FSharp.Compiler.IO

let pathComparer =
    if Path.DirectorySeparatorChar = '\\' then
        StringComparer.OrdinalIgnoreCase
    else
        StringComparer.Ordinal

let private assemblies = ConcurrentDictionary<string, Lazy<Assembly>>(pathComparer)
let private copies = ConcurrentDictionary<string, Lazy<string>>(pathComparer)
let private shadowRoot = Path.Combine(Path.GetTempPath(), "FSharp.Analyzers")
let private ownerMutex (id: string) = "FSharp.Analyzers-" + id

/// This process's shadow directory and the named mutex that marks it as in use until the process ends.
let private owner =
    lazy
        (let id = Guid.NewGuid().ToString "N"
         let mutex = new Mutex(false, ownerMutex id)
         Directory.CreateDirectory(Path.Combine(shadowRoot, id)).FullName, mutex)

/// Deletes the shadow directories whose owner mutex no longer exists, because their process ended.
let private pruneShadowDirectories () =
    for directory in Directory.GetDirectories shadowRoot do
        match Mutex.TryOpenExisting(ownerMutex (Path.GetFileName directory)) with
        | true, owner -> owner |> Option.ofObj |> Option.iter _.Dispose()
        | _ ->
            try
                Directory.Delete(directory, true)
            with
            | :? IOException
            | :? UnauthorizedAccessException -> ()

let private loadFile path =
    assemblies.GetOrAddLazy(path, Assembly.LoadFile)

let private resolveFromAnalyzerDirectory =
    ResolveEventHandler(fun _ args ->
        match args.RequestingAssembly, AssemblyName(args.Name).Name with
        | null, _
        | _, null -> null
        | requesting, _ when requesting.IsDynamic || not (assemblies.ContainsKey requesting.Location) -> null
        | requesting, name ->
            let candidate =
                Path.Combine(Path.GetDirectoryName requesting.Location |> nonNull, name + ".dll")

            if File.Exists candidate then loadFile candidate else null)

let private resolverInstalled =
    lazy AppDomain.CurrentDomain.add_AssemblyResolve resolveFromAnalyzerDirectory

/// A copy of directory per content, so a changed analyzer loads again while the original stays replaceable.
let private copyOf (directory: string) =
    let files = Directory.GetFiles(directory, "*.dll") |> Array.sort

    let stamp =
        [
            yield directory
            for file in files do
                let info = FileInfo file
                yield $"{info.Name}:{info.Length}:{info.LastWriteTimeUtc.Ticks}"
        ]
        |> String.concat "|"

    use sha = SHA256.Create()

    let name =
        BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes stamp), 0, 16).Replace("-", "")

    copies.GetOrAddLazy(
        name,
        fun name ->
            let copy = Directory.CreateDirectory(Path.Combine(fst owner.Value, name)).FullName

            for file in files do
                File.Copy(file, Path.Combine(copy, Path.GetFileName file))

            pruneShadowDirectories ()
            copy
    )

let mutable private inPlace = false

let loadInPlace () = inPlace <- true

let load path =
    let path = Path.GetFullPath path

    if not (File.Exists path) then
        raise (FileNotFoundException(null, path))

    resolverInstalled.Force()

    if inPlace then
        loadFile path
    else
        loadFile (Path.Combine(copyOf (Path.GetDirectoryName path |> nonNull), Path.GetFileName path))

let dependencies (path: string) =
    let path = Path.GetFullPath path
    let directory = Path.GetDirectoryName path |> nonNull

    let dlls =
        try
            Directory.GetFiles(directory, "*.dll")
        with
        | :? IOException
        | :? UnauthorizedAccessException -> [||]

    Array.distinct [| yield path; yield directory; yield! dlls |]

let optionStamps (directory: string) (options: string seq) =
    let value (prefix: string) (option: string) =
        Path.Combine(directory, option.Substring(prefix.Length).Replace("\"", ""))

    seq {
        for option in options do
            if option.StartsWith("--analyzer:", StringComparison.Ordinal) then
                yield! dependencies (value "--analyzer:" option)
            elif option.StartsWith("--additionalfile:", StringComparison.Ordinal) then
                yield value "--additionalfile:" option
            elif option.StartsWith("--analyzerconfig:", StringComparison.Ordinal) then
                yield value "--analyzerconfig:" option
    }
    |> Seq.map FileSystem.GetLastWriteTimeShim
