// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace EmittedIL

open System.Reflection.Metadata
open Xunit
open FSharp.Test
open FSharp.Test.Compiler
open FSharp.Test.Utilities

module CodeGenRegressions_Observations =
    // https://github.com/dotnet/fsharp/issues/13100
    [<Fact>]
    let ``Issue_13100_PlatformCharacteristic`` () =
        let source = """
module PlatformTest

[<EntryPoint>]
let main _ = 0
"""
        FSharp source
        |> asExe
        |> withPlatform ExecutionPlatform.X64
        |> compile
        |> shouldSucceed
        |> withPeReader (fun rdr ->
            let characteristics = rdr.PEHeaders.CoffHeader.Characteristics
            if not (characteristics.HasFlag(System.Reflection.PortableExecutable.Characteristics.LargeAddressAware)) then
                failwith $"x64 binary should have LargeAddressAware flag. Found: {characteristics}"
            if characteristics.HasFlag(System.Reflection.PortableExecutable.Characteristics.Bit32Machine) then
                failwith $"x64 binary should NOT have Bit32Machine flag. Found: {characteristics}")
        |> ignore


    // https://github.com/dotnet/fsharp/issues/11935
    [<Fact>]
    let ``Issue_11935_UnmanagedConstraintInterop`` () =
        let source = """
module Test

let test<'T when 'T : unmanaged> (x: 'T) = x
"""
        FSharp source
        |> asLibrary
        |> withLangVersion10
        |> compile
        |> shouldSucceed
        |> verifyILContains [
            ".method public static !!T  test<valuetype (class [runtime]System.ValueType modreq([runtime]System.Runtime.InteropServices.UnmanagedType)) T>(!!T x) cil managed"
        ]
        |> shouldSucceed


    [<Fact>]
    let ``Issue_11935_UnmanagedConstraintInterop_ClassType`` () =
        let source = """
module Test

type Container<'T when 'T : unmanaged>() =
    member _.GetDefault() : 'T = Unchecked.defaultof<'T>
"""
        FSharp source
        |> asLibrary
        |> withLangVersion10
        |> compile
        |> shouldSucceed
        |> verifyILContains [
            "Container`1<valuetype (class [runtime]System.ValueType modreq([runtime]System.Runtime.InteropServices.UnmanagedType)) T>"
        ]
        |> shouldSucceed


    [<Fact>]
    let ``Issue_11935_UnmanagedConstraintInterop_StructType`` () =
        let source = """
module Test

[<Struct>]
type StructContainer<'T when 'T : unmanaged> =
    val Value : 'T
    new(v) = { Value = v }
"""
        FSharp source
        |> asLibrary
        |> withLangVersion10
        |> compile
        |> shouldSucceed
        |> verifyILContains [
            "StructContainer`1<valuetype (class [runtime]System.ValueType modreq([runtime]System.Runtime.InteropServices.UnmanagedType)) T>"
        ]
        |> shouldSucceed


    [<Fact>]
    let ``Issue_11935_UnmanagedConstraintInterop_InstanceMethod`` () =
        let source = """
module Test

type Processor() =
    member _.Process<'T when 'T : unmanaged>(x: 'T) = x
"""
        FSharp source
        |> asLibrary
        |> withLangVersion10
        |> compile
        |> shouldSucceed
        |> verifyILContains [
            ".method public hidebysig instance !!T Process<valuetype (class [runtime]System.ValueType modreq([runtime]System.Runtime.InteropServices.UnmanagedType)) T>(!!T x) cil managed"
        ]
        |> shouldSucceed


    [<Fact>]
    let ``Issue_11935_UnmanagedConstraintInterop_MultipleTypeParams`` () =
        let source = """
module Test

let combine<'T, 'U when 'T : unmanaged and 'U : unmanaged> (x: 'T) (y: 'U) = struct(x, y)
"""
        FSharp source
        |> asLibrary
        |> withLangVersion10
        |> compile
        |> shouldSucceed
        |> verifyILContains [
            "combine<valuetype (class [runtime]System.ValueType modreq([runtime]System.Runtime.InteropServices.UnmanagedType)) T,valuetype (class [runtime]System.ValueType modreq([runtime]System.Runtime.InteropServices.UnmanagedType)) U>(!!T x, !!U y) cil managed"
        ]
        |> shouldSucceed


    // https://github.com/dotnet/fsharp/issues/7861
    [<Fact>]
    let ``Issue_7861_AttributeTypeReference`` () =
        let source = """
module Test

open System

type TypedAttribute(t: Type) =
    inherit Attribute()
    member _.TargetType = t

[<Typed(typeof<System.Xml.XmlDocument>)>]
type MyClass() = class end
"""
        FSharp source
        |> asLibrary
        |> compile
        |> shouldSucceed
        |> verifyAssemblyReference "System.Xml"
        |> ignore


    [<Fact>]
    let ``Issue_7861_NamedAttributeArgument`` () =
        let source = """
module Test

open System

type TypePropertyAttribute() =
    inherit Attribute()
    member val TargetType : Type = null with get, set

[<TypeProperty(TargetType = typeof<System.Xml.XmlDocument>)>]
type MyClass() = class end
"""
        FSharp source
        |> asLibrary
        |> compile
        |> shouldSucceed
        |> verifyAssemblyReference "System.Xml"
        |> ignore


    [<Fact>]
    let ``Issue_7861_AttributeOnMethod`` () =
        let source = """
module Test

open System

type TypedAttribute(t: Type) =
    inherit Attribute()
    member _.TargetType = t

type MyClass() =
    [<Typed(typeof<System.Xml.XmlDocument>)>]
    member _.MyMethod() = ()
"""
        FSharp source
        |> asLibrary
        |> compile
        |> shouldSucceed
        |> verifyAssemblyReference "System.Xml"
        |> ignore


    // https://github.com/dotnet/fsharp/issues/19428
    [<Fact>]
    let ``Issue_19428_CompilationMappingOnGenericValue`` () =
        FSharp """
module GenericValueTest

let l = []
let empty<'T> = Seq.empty<'T>
"""
        |> compile
        |> shouldSucceed
        |> verifyIL [
            """
  .method public static class [FSharp.Core]Microsoft.FSharp.Collections.FSharpList`1<!!a> l<a>() cil managed
  {
    .custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationMappingAttribute::.ctor(valuetype [FSharp.Core]Microsoft.FSharp.Core.SourceConstructFlags) = ( 01 00 09 00 00 00 00 00 )
"""
            """
  .method public static class [runtime]System.Collections.Generic.IEnumerable`1<!!T> empty<T>() cil managed
  {
    .custom instance void [FSharp.Core]Microsoft.FSharp.Core.CompilationMappingAttribute::.ctor(valuetype [FSharp.Core]Microsoft.FSharp.Core.SourceConstructFlags) = ( 01 00 09 00 00 00 00 00 )
"""
        ]

    [<Theory>]
    [<InlineData(40, "C3 _ -> 1 | C38 _ -> 2", "(f (C3 0), f (C38 0), f (C5 0), f (C39 0)) = (1, 2, 0, 0)", 40)>]
    [<InlineData(140, "C3 _ -> 1 | C138 _ -> 2", "(f (C3 0), f (C138 0), f (C5 0), f (C139 0)) = (1, 2, 0, 0)", 0)>]
    [<InlineData(64, "C0 _ -> 1 | C1 _ -> 2", "(f (C0 0), f (C1 0), f (C2 0), f (C63 0)) = (1, 2, 0, 0)", 0)>]
    [<InlineData(140, "C0 _ -> 1 | C2 _ -> 2 | C5 _ -> 3 | C7 _ -> 4 | C9 _ -> 5", "(f (C2 0), f (C9 0), f (C3 0), f (C139 0)) = (2, 5, 0, 0)", 10)>]
    [<InlineData(140, "C135 _ -> 1 | C136 _ -> 2 | C139 _ -> 3", "(f (C135 0), f (C139 0), f (C137 0), f (C0 0)) = (1, 3, 0, 0)", 5)>]
    [<InlineData(140, "C0 _ -> 1 | C50 _ -> 2 | C100 _ -> 3", "(f (C50 0), f (C100 0), f (C1 0), f (C139 0)) = (2, 3, 0, 0)", 140)>]
    let ``Union case tests compact the jump table only when it saves 64 entries`` (caseCount: int) (arms: string) (check: string) (tableLength: int) =
        let cases = [ for i in 0 .. caseCount - 1 -> $"C{i} of int" ] |> String.concat " | "
        FSharp $"""
module Test
type U = {cases}
let f u = match u with {arms} | _ -> 0
[<EntryPoint>]
let main _ =
    if not ({check}) then failwith "f"
    0
"""
        |> withOptimize
        |> compileExeAndRun
        |> shouldSucceed
        |> withPeReader (fun pe ->
            let md = pe.GetMetadataReader()
            let f = md.MethodDefinitions |> Seq.map md.GetMethodDefinition |> Seq.find (fun m -> md.GetString m.Name = "f")
            let il = pe.GetMethodBody(f.RelativeVirtualAddress).GetILBytes()
            let count i = if i + 5 <= il.Length then System.BitConverter.ToInt32(il, i + 1) else -1
            let isSwitch i = il[i] = 0x45uy && count i > 0 && count i <= caseCount && i + 5 + 4 * count i <= il.Length
            let switchLength = [ 0 .. il.Length - 1 ] |> List.tryFind isSwitch |> Option.map count
            Assert.Equal(tableLength, defaultArg switchLength 0))
