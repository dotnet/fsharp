// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Compiler.Service.Tests.SurfaceArea

open System.IO
open System.Reflection
open System.Reflection.Metadata
open System.Reflection.PortableExecutable
open FSharp.Compiler.CodeAnalysis
open Xunit

module private ActivitySourceFixture =
    let oneArg () = new System.Diagnostics.ActivitySource("a")
    let twoArgs () = new System.Diagnostics.ActivitySource("a", "")

type SurfaceAreaTest() =
    static let typeNames =
        { new ISignatureTypeProvider<string, unit> with
            member _.GetPrimitiveType code = string code
            member _.GetTypeFromDefinition(md, h, _) = md.GetString(md.GetTypeDefinition(h).Name)
            member _.GetTypeFromReference(md, h, _) = md.GetString(md.GetTypeReference(h).Name)
            member _.GetTypeFromSpecification(_, _, _, _) = "typespec"
            member _.GetGenericInstantiation(t, args) = t + "<" + String.concat "," args + ">"
            member _.GetSZArrayType t = t + "[]"
            member _.GetArrayType(t, _) = t + "[*]"
            member _.GetByReferenceType t = t + "&"
            member _.GetPointerType t = t + "*"
            member _.GetPinnedType t = t
            member _.GetModifiedType(_, t, _) = t
            member _.GetFunctionPointerType _ = "fnptr"
            member _.GetGenericTypeParameter(_, i) = $"!{i}"
            member _.GetGenericMethodParameter(_, i) = $"!!{i}" }

    static let activitySourceCtors (path: string) =
        use pe = new PEReader(File.OpenRead path)
        let md = pe.GetMetadataReader()

        [ for h in md.MemberReferences do
              let mr = md.GetMemberReference h

              if md.GetString mr.Name = ".ctor" && mr.Parent.Kind = HandleKind.TypeReference then
                  let tr = md.GetTypeReference(TypeReferenceHandle.op_Explicit mr.Parent)

                  if md.GetString tr.Namespace = "System.Diagnostics" && md.GetString tr.Name = "ActivitySource" then
                      String.concat "," (mr.DecodeMethodSignature(typeNames, ()).ParameterTypes) ]
        |> List.distinct
        |> List.sort

    // This relies on a set of baselines to update the baseline set an environment variable before running the tests, then on failure the baselines will be updated
    // Handled by SurfaceArea.verify
    //
    // CMD:
    //    set TEST_UPDATE_BSL=1
    // PowerShell:
    //    $env:TEST_UPDATE_BSL=1
    // Linux/macOS:
    //    export TEST_UPDATE_BSL=1

    [<Fact>]
    member _.VerifySurfaceAreaFSharpCompilerService() =
        // System.Environment.SetEnvironmentVariable("TEST_UPDATE_BSL", "1")

        let platform = "netstandard20"

        let assembly =
            let path = Path.Combine(Path.GetDirectoryName(typeof<int list>.Assembly.Location), "FSharp.Compiler.Service.dll")
            Assembly.LoadFrom path

        let baseline = Path.Combine(__SOURCE_DIRECTORY__, $"FSharp.Compiler.Service.SurfaceArea.{platform}.bsl")
        FSharp.Test.SurfaceArea.verify assembly baseline

    // https://github.com/dotnet/fsharp/issues/19174: .NET 8 ships only ActivitySource..ctor(String, String).
    [<Theory>]
    [<InlineData("FCS", "String,String")>]
    [<InlineData("fixture", "String;String,String")>]
    member _.``ActivitySource constructor references``(case: string, expected: string) =
        let path =
            match case with
            | "FCS" -> typeof<FSharpChecker>.Assembly.Location
            | _ -> Assembly.GetExecutingAssembly().Location

        Assert.Equal<string list>(List.ofArray (expected.Split ';'), activitySourceCtors path)
