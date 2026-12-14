module FSharp.Compiler.Service.Tests.TypeProviderDesignTimeLookupTests

open System.IO
open Xunit
open Internal.Utilities.FSharpEnvironment

let private bestHostFramework =
    toolingCompatiblePaths () |> List.head |> Path.GetFileName

let private toPath root (relativePath: string) =
    Path.Combine(Array.append [| root |] (relativePath.Replace("{best}", bestHostFramework).Split('/')))

[<Theory>]
[<InlineData("pkg/lib/net45/P.DesignTime.dll;pkg/typeproviders/fsharp41/netstandard2.0/P.DesignTime.dll",
             "pkg/typeproviders/fsharp41/netstandard2.0/P.DesignTime.dll")>]
[<InlineData("pkg/tools/fsharp41/netstandard2.0/P.DesignTime.dll;pkg/typeproviders/fsharp41/{best}/P.DesignTime.dll",
             "pkg/typeproviders/fsharp41/{best}/P.DesignTime.dll")>]
[<InlineData("typeproviders/fsharp41/{best}/P.DesignTime.dll;pkg/typeproviders/fsharp41/netstandard2.0/P.DesignTime.dll",
             "pkg/typeproviders/fsharp41/netstandard2.0/P.DesignTime.dll")>]
[<InlineData("typeproviders/fsharp41/{best}/P.DesignTime.dll;P.DesignTime.dll", "")>]
let ``Design-time assembly lookup prefers the nearest tool folder and best host framework, within two levels`` (existingFiles: string, expected: string) =
    let root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())

    try
        for file in existingFiles.Split(';') do
            let path = toPath root file
            Directory.CreateDirectory(Path.GetDirectoryName path) |> ignore
            File.WriteAllText(path, "")

        let candidates =
            getTypeProviderAssemblyCandidates (toPath root "pkg/lib/net45/P.dll", "P.DesignTime.dll", [])

        let expected = if expected = "" then None else Some(toPath root expected)
        Assert.Equal(expected, Seq.tryHead candidates)
    finally
        Directory.Delete(root, true)
