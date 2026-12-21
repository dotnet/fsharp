namespace EmittedIL

open System.IO
open System.Reflection.Metadata
open System.Reflection.PortableExecutable
open Xunit
open FSharp.Test
open FSharp.Test.Compiler

module DebugPointsOnStack =

    // A debug point must be emitted at an empty evaluation stack so a debugger can bind a breakpoint to it.
    // The baseline shows the operand pending across 'System.Console.WriteLine()' spilled to a local for that.
    [<Theory; FileInlineData("DebugPointInOperandPosition.fs")>]
    let ``DebugPointInOperandPosition_fs`` compilation =
        compilation
        |> getCompilation
        |> withNoOptimize
        |> withEmbeddedPdb
        |> ignoreWarnings
        |> compile
        |> verifyILBaseline

    // https://github.com/dotnet/fsharp/issues/20910
    [<Theory; InlineData(false, true); InlineData(true, true); InlineData(false, false)>]
    let ``Decision tree target bindings use the incoming stack`` optimize debug =
        FSharp """
module DecisionTreeTargetStack

let (|Add|) (k: int) (x: int) = x + k

let emptyStack x =
    Some (match x with Add 1 0 -> 0 | Add 2 y -> y)

let pendingOperands x =
    struct ("pending", 42L, match x with Add 1 0 -> 0 | Add 2 y -> y)

let sharedTarget tag x =
    Some (
        match tag, x with
        | (0, Add 1 y)
        | (1, Add 2 y) -> y
        | (_, Add 3 y) -> y)

[<EntryPoint>]
let main _ =
    if emptyStack -1 <> Some 0 then failwith "first target"
    if emptyStack 3 <> Some 5 then failwith "last target"
    if pendingOperands -1 <> struct ("pending", 42L, 0) then failwith "first target with pending operands"
    if pendingOperands 3 <> struct ("pending", 42L, 5) then failwith "last target with pending operands"
    if sharedTarget 0 3 <> Some 4 then failwith "shared target before bindings"
    if sharedTarget 1 3 <> Some 5 then failwith "shared target after bindings"
    if sharedTarget 2 3 <> Some 6 then failwith "last target after shared target"
    0
"""
        |> asExe
        |> (if optimize then withOptimize else withNoOptimize)
        |> (if debug then withDebug else withNoDebug)
        |> compileAndRun
        |> shouldSucceed

    let private manyPendingFieldsSource kind n =
        let fs = [ for i in 0 .. n - 1 -> $"Field%03d{i}" ]
        let fields sep (f: string -> string) = fs |> List.map f |> String.concat sep
        let lb, rb = if kind = "anon" then "{|", "|}" else "{", "}"

        let body =
            match kind with
            | "call" ->
                [ "    C.M("
                  for f in fs do
                      $"        (let x = source.{f}"
                      $"""         x.Value){if f = List.last fs then ")" else ","}""" ]
            | _ ->
                [ if kind = "construct" then "    {" else $"    {lb} initial with"
                  for f in fs do
                      $"        {f} ="
                      $"            let x = source.{f}"
                      "            x.Value"
                  $"    {rb}" ]

        [ "module Repro"
          "type Box = { Value: int }"
          if kind = "struct" then "[<Struct>]"
          "type R = { " + fields "; " (fun f -> f + ": int") + " }"
          "type S = { " + fields "; " (fun f -> f + ": Box") + " }"
          "type A = {| " + fields "; " (fun f -> f + ": int") + " |}"
          "type C = static member M(" + fields ", " (fun f -> f + ": int") + ") : R = { " + fields "; " (fun f -> f + " = " + f) + " }"
          (if kind = "anon" then "let update (source: S) (initial: A) =" else "let update (source: S) (initial: R) : R =") ]
        @ body
        @ [ "[<EntryPoint>]"
            "let main _ ="
            "    let source = { " + fields "; " (fun f -> f + " = { Value = " + string (int f[5..]) + " }") + " }"
            $"    let r = update source {lb} " + fields "; " (fun f -> f + " = -1") + $" {rb}"
            $"    if r.Field000 <> 0 || r.Field%03d{n - 1} <> {n - 1} then failwith \"wrong field values\""
            "    0" ]
        |> String.concat "\n"

    let private updateLocalCount assemblyPath =
        use peReader = new PEReader(File.OpenRead assemblyPath)
        let reader = peReader.GetMetadataReader()

        let body =
            reader.MethodDefinitions
            |> Seq.map reader.GetMethodDefinition
            |> Seq.find (fun md -> reader.GetString md.Name = "update")
            |> fun md -> peReader.GetMethodBody md.RelativeVirtualAddress

        if body.LocalSignature.IsNil then
            0
        else
            let mutable blob =
                reader.GetBlobReader((reader.GetStandaloneSignature body.LocalSignature).Signature)

            blob.ReadByte() |> ignore
            blob.ReadCompressedInteger()

    // https://github.com/dotnet/fsharp/issues/21096
    [<Theory>]
    [<InlineData("copy", 257, false)>]
    [<InlineData("copy", 256, false)>]
    [<InlineData("copy", 400, false)>]
    [<InlineData("copy", 257, true)>]
    [<InlineData("anon", 257, false)>]
    [<InlineData("construct", 257, false)>]
    [<InlineData("struct", 257, false)>]
    [<InlineData("call", 300, false)>]
    let ``Spill locals for debug points are reused across many pending operands`` kind n optimize =
        let result =
            FSharp(manyPendingFieldsSource kind n)
            |> asExe
            |> withDebug
            |> (if optimize then withOptimize else withNoOptimize)
            |> compileAndRun
            |> shouldSucceed

        Assert.True(updateLocalCount result.OutputPath.Value < 1000)
