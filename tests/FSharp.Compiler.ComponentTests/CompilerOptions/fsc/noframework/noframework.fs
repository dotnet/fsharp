// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace CompilerOptions.Fsc

open System
open System.IO
open System.Reflection.Metadata
open System.Reflection.PortableExecutable
open Xunit
open FSharp.Test
open FSharp.Test.Compiler

module Noframework =

    let private coreLibSource = """
module M
let f (a: int64) (b: float) : bool = true
let g (a: obj) (b: string) : unit = ()
let h (a: nativeint) (b: char) : byte = 0uy
let k (a: System.Guid) = a
type T() =
    [<DefaultValue>] static val mutable private IntField: int
    [<DefaultValue>] static val mutable private StringField: string
[<EntryPoint>]
let main argv =
    System.Console.WriteLine(Array.sum [| 1; 2; 3 |])
    0
"""

    let private isManaged (path: string) =
        use pe = new PEReader(File.OpenRead path)
        pe.HasMetadata

    /// Compiles coreLibSource with --noframework against the shared runtime and returns the hex signature
    /// blobs of its methods and fields. With renameCoreLib, System.Private.CoreLib.dll is referenced from a
    /// copy named MyCoreLib.dll, so its file name does not identify it as the core library.
    let private compileAgainstRuntime (renameCoreLib: bool) =
        let runtimeDir = Path.GetDirectoryName(typeof<obj>.Assembly.Location)
        let tempRoot = Path.Combine(Path.GetTempPath(), "fsharp-corelib-" + Guid.NewGuid().ToString("N"))
        // A directory named like the reference pack, so fsc imports MyCoreLib.dll as a framework assembly.
        let workDir = Path.Combine(tempRoot, "Microsoft.NETCore.App.Ref")
        Directory.CreateDirectory workDir |> ignore
        try
            let coreLib = Path.Combine(runtimeDir, "System.Private.CoreLib.dll")
            // mscorlib.dll also forwards System.Object to System.Private.CoreLib; leave it out so that only the
            // primary assembly, System.Runtime.dll, identifies the core library.
            let excluded = set [ coreLib; Path.Combine(runtimeDir, "mscorlib.dll") ]
            let coreLibRef =
                if renameCoreLib then
                    let copy = Path.Combine(workDir, "MyCoreLib.dll")
                    File.Copy(coreLib, copy)
                    copy
                else
                    coreLib
            let refs =
                [ yield!
                      Directory.EnumerateFiles(runtimeDir, "*.dll")
                      |> Seq.filter (fun p -> not (excluded.Contains p) && isManaged p)
                  yield coreLibRef
                  yield typeof<list<int>>.Assembly.Location ]
            let source = Path.Combine(workDir, "Program.fs")
            let out = Path.Combine(workDir, "Program.exe")
            let rsp = Path.Combine(workDir, "refs.rsp")
            File.WriteAllText(source, coreLibSource)
            File.WriteAllLines(rsp, refs |> List.map (fun r -> "-r:" + r))
            let result = runFscProcess [ "--nologo"; "--noframework"; "--targetprofile:netcore"; "-o:" + out; "@" + rsp; source ]
            if result.ExitCode <> 0 then
                failwith $"fsc exit {result.ExitCode}\nstdout:{result.StdOut}\nstderr:{result.StdErr}"
            use pe = new PEReader(File.OpenRead out)
            let md = pe.GetMetadataReader()
            let hex (blob: BlobHandle) = BitConverter.ToString(md.GetBlobBytes blob).Replace("-", "")
            [ for h in md.MethodDefinitions do
                  let m = md.GetMethodDefinition h
                  md.GetString m.Name, hex m.Signature
              for h in md.FieldDefinitions do
                  let f = md.GetFieldDefinition h
                  md.GetString f.Name, hex f.Signature ]
            |> Map.ofList
        finally
            try Directory.Delete(tempRoot, true) with _ -> ()

    let private signatures = Map.ofList [ for renamed in [ true; false ] -> renamed, lazy compileAgainstRuntime renamed ]

    // https://github.com/dotnet/fsharp/issues/20976
    [<TheoryForNETCOREAPP>]
    [<InlineData(true, "main", "^0001081D0E$")>]
    [<InlineData(true, "f", "^0002020A0D$")>]
    [<InlineData(true, "g", "^0002011C0E$")>]
    [<InlineData(true, "h", "^0002051803$")>]
    [<InlineData(true, "IntField@", "^0608$")>]
    [<InlineData(true, "StringField@", "^060E$")>]
    [<InlineData(true, "k", "^000111..11..$")>]
    [<InlineData(false, "main", "^0001081D0E$")>]
    [<InlineData(false, "f", "^0002020A0D$")>]
    [<InlineData(false, "g", "^0002011C0E$")>]
    [<InlineData(false, "h", "^0002051803$")>]
    [<InlineData(false, "IntField@", "^0608$")>]
    [<InlineData(false, "StringField@", "^060E$")>]
    [<InlineData(false, "k", "^000111..11..$")>]
    let ``issue 20976 - primitive types use short form when the core library file has another name`` (renameCoreLib: bool, memberName: string, expectedBlob: string) =
        let blob = signatures[renameCoreLib].Value[memberName]
        Assert.Matches(expectedBlob, blob)

    // This test was automatically generated (moved from FSharpQA suite - CompilerOptions/fsc/noframework)
    //<Expects status="success"></Expects>
    [<Theory; FileInlineData("noframework02.fs")>]
    let ``noframework - noframework02_fs - --noframework`` compilation =
        compilation
        |> getCompilation
        |> asFsx
        |> withOptions ["--noframework"]
        |> compile
        |> shouldSucceed
        |> ignore

