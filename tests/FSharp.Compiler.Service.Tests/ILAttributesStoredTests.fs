module FSharp.Compiler.Service.Tests.ILAttributesStoredTests

open FSharp.Compiler.AbstractIL.IL
open Xunit

[<Theory>]
[<InlineData(true, true)>]
[<InlineData(true, false)>]
[<InlineData(false, true)>]
[<InlineData(false, false)>]
let ``Nullable and context flags are each computed once and cached separately`` (nullableFound: bool, contextFound: bool) =
    let attrs = ILAttributesStored.CreateGiven ILAttributes.Empty
    let nullableFlags = if nullableFound then ValueSome [| 1uy |] else ValueNone
    let contextFlags = if contextFound then ValueSome [| 2uy |] else ValueNone
    let computed = ResizeArray<string>()

    let compute (name: string, flags: byte[] voption) : ILAttributes -> byte[] voption =
        fun _ ->
            computed.Add name
            flags

    for _ in 1..2 do
        Assert.Equal(nullableFlags, attrs.GetOrComputeNullableFlags(compute ("nullable", nullableFlags)))
        Assert.Equal(contextFlags, attrs.GetOrComputeNullableContextFlags(compute ("context", contextFlags)))

    Assert.Equal<string list>([ "nullable"; "context" ], List.ofSeq computed)
