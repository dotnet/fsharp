// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module FSharp.Compiler.Service.Tests.AnalyzerArgumentTests

open FSharp.Analyzers
open Xunit

let private declarations = """module M
open System
open System.Linq
open System.Runtime.CompilerServices
type C =
    static member M(first:int, ?second:int) = first + defaultArg second 0
    static member P([<ParamArray>] values:int[]) = values.Length
    static member B(flag:bool) = flag
    static member Tuple(pair:int*int) = fst pair
[<Extension>]
type Extensions =
    [<Extension>]
    static member E(receiver:string, count:int) = receiver.PadLeft count
let flag = true
let curried first second = first + second
let tupled (first,second) = first + second
"""

let private flags (text: string) = text |> Seq.map ((=) '1') |> Seq.toList

[<Theory>]
[<InlineData("C.M(second=2, first=1)", "M", "first,second", "Explicit,Explicit", "11", "00")>]
[<InlineData("C.M(3)", "M", "first,second", "Explicit,DefaultValue", "00", "00")>]
[<InlineData("C.M(first=1, ?second=None)", "M", "first,second", "Explicit,Explicit", "11", "00")>]
[<InlineData("C.P(4,5)", "P", "values", "ParamArray", "0", "0")>]
[<InlineData("C.P()", "P", "values", "ParamArray", "0", "0")>]
[<InlineData("C.P([|4;5|])", "P", "values", "Explicit", "0", "0")>]
[<InlineData("[|4;5|] |> fun values -> C.P(values)", "P", "values", "Explicit", "0", "0")>]
[<InlineData("C.B((flag=true))", "B", "flag", "Explicit", "0", "0")>]
[<InlineData("C.Tuple((1,2))", "Tuple", "pair", "Explicit", "0", "0")>]
[<InlineData("curried 1 2", "curried", "first,second", "Explicit,Explicit", "00", "00")>]
[<InlineData("tupled (1,2)", "tupled", "first,second", "Explicit,Explicit", "00", "00")>]
[<InlineData("\"x\".E(count=8)", "E", "receiver,count", "Explicit,Explicit", "01", "10")>]
[<InlineData("Extensions.E(\"x\",8)", "E", "receiver,count", "Explicit,Explicit", "00", "00")>]
#if NETCOREAPP
[<InlineData("System.Text.Json.JsonSerializer.Serialize(1)", "Serialize", "value,options", "Explicit,DefaultValue", "00", "00")>]
#endif
[<InlineData("\"x\".PadLeft(paddingChar='.', totalWidth=3)", "PadLeft", "totalWidth,paddingChar", "Explicit,Explicit", "11", "00")>]
[<InlineData("System.String.Concat(box 1,box 2,box 3,box 4,box 5)", "Concat", "args", "ParamArray", "0", "0")>]
[<InlineData("([1;2] :> seq<int>).Count()", "Count", "source", "Explicit", "0", "1")>]
let ``Arguments retain formal parameters and source provenance`` (expression: string) methodName (names: string) kinds named receivers =
    let targetLine = declarations.Split('\n').Length
    let tree = AnalyzerTypedTests.root (declarations + "let result = " + expression)
    let call =
        Typed.descendantsOfType<IFSharpExprCall> tree
        |> Seq.find (fun call -> call.Span.StartLine = targetLine && call.Member.DisplayName = methodName)
    let arguments = call.Arguments
    Assert.Equal<string list>(names.Split(',') |> Array.toList, arguments |> List.map (fun argument -> argument.Parameter |> Option.bind _.Name |> Option.defaultValue "<none>"))
    Assert.Equal(kinds, arguments |> List.map (fun argument -> string argument.Kind) |> String.concat ",")
    Assert.Equal<bool list>(flags named, arguments |> List.map _.IsNamed)
    Assert.Equal<bool list>(flags receivers, arguments |> List.map _.IsExtensionReceiver)
    Assert.Equal<IFSharpExpr list>(call.Args, arguments |> List.map _.Expression)
    Assert.Same(arguments, call.Arguments)

[<Fact>]
let ``Constructor arguments retain named parameter mapping`` () =
    let tree = AnalyzerTypedTests.root "module M\nlet value = new System.Uri(uriString = \"https://example.test\")"
    let creation = Typed.descendantsOfType<IFSharpExprNewObject> tree |> Seq.exactlyOne
    let argument = creation.Arguments |> List.exactlyOne
    Assert.Equal(Some "uriString", argument.Parameter |> Option.bind _.Name)
    Assert.True argument.IsNamed
    Assert.Equal(ArgumentKind.Explicit, argument.Kind)
