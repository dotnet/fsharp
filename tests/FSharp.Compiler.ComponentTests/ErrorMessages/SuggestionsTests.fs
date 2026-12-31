// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace ErrorMessages

open System
open Xunit
open FSharp.Test.Compiler

module Suggestions =

    [<Fact>]
    let ``Field Suggestion`` () =
        FSharp """
type Person = { Name : string; }

let x = { Person.Names = "Isaac" }
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 4, Col 18, Line 4, Col 23,
                                 ("The type 'Person' does not define a field, constructor, or member named 'Names'. Maybe you want one of the following:" + Environment.NewLine + "   Name"))

    [<Fact>]
    let ``Suggest Array Module Functions`` () =
        FSharp "let f = Array.blt"
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 1, Col 15, Line 1, Col 18,
                                 ("The value, constructor, namespace or type 'blt' is not defined. Maybe you want one of the following:" + Environment.NewLine + "   blit"))

    [<Fact>]
    let ``Suggest Async Module`` () =
        FSharp "let f = Asnc.Sleep 1000"
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic( Error 39, Line 1, Col 9, Line 1, Col 13,
                                 ("The value, namespace, type or module 'Asnc' is not defined. Maybe you want one of the following:" + Environment.NewLine + "   Async" + Environment.NewLine + "   async" + Environment.NewLine + "   asin" + Environment.NewLine + "   snd"))

    [<Fact>]
    let ``Suggest Attribute`` () =
        FSharp """
[<AbstractClas>]
type MyClass<'Bar>() =
   abstract M<'T> : 'T -> 'T
   abstract M2<'T> : 'T -> 'Bar
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 2, Col 3, Line 2, Col 15,
                                 ("The type 'AbstractClas' is not defined. Maybe you want one of the following:" + Environment.NewLine + "   AbstractClass" + Environment.NewLine + "   AbstractClassAttribute"))

    [<Fact>]
    let ``Suggest Double Backtick Identifiers`` () =
        FSharp """
module N =
    let ``longer name`` = "hallo"

let x = N.``longe name``
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 5, Col 11, Line 5, Col 25,
                                 ("The value, constructor, namespace or type 'longe name' is not defined. Maybe you want one of the following:" + Environment.NewLine + "   ``longer name``"))

    [<Fact>]
    let ``Suggest Double Backtick Unions`` () =
        FSharp """
module N =
    type MyUnion =
    | ``My Case1``
    | Case2

open N

let x = N.MyUnion.``My Case2``
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 9, Col 19, Line 9,Col 31,
                                 ("The type 'MyUnion' does not define a field, constructor, or member named 'My Case2'. Maybe you want one of the following:" + Environment.NewLine + "   Case2" + Environment.NewLine + "   ``My Case1``" + Environment.NewLine + "   IsMy Case1"))


    [<Fact>]
    let ``Suggest Fields In Constructor`` () =
        FSharp """
type MyClass() =
    member val MyProperty = "" with get, set
    member val MyProperty2 = "" with get, set
    member val ABigProperty = "" with get, set

let c = MyClass(Property = "")
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 495, Line 7, Col 17, Line 7, Col 25,
                                 ("The object constructor 'MyClass' has no argument or settable return property 'Property'. The required signature is new: unit -> MyClass. Maybe you want one of the following:" + Environment.NewLine + "   MyProperty" + Environment.NewLine + "   MyProperty2" + Environment.NewLine + "   ABigProperty"))

    [<Fact>]
    let ``Suggest Generic Type`` () =
        FSharp """
type T = System.Collections.Generic.Dictionary<int11,int>
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 2, Col 48, Line 2, Col 53,
                                 ("The type 'int11' is not defined. Maybe you want one of the following:" + Environment.NewLine + "   int16" + Environment.NewLine + "   int8" + Environment.NewLine + "   uint16" + Environment.NewLine + "   int" + Environment.NewLine + "   int32"))

    [<Fact>]
    let ``Suggest Methods`` () =
        FSharp """
module Test2 =
    type D() =

       static let x = 1

       member x.Method1() = 10

    D.Method2()
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 9, Col 7, Line 9, Col 14,
                                 ("The type 'D' does not define a field, constructor, or member named 'Method2'. Maybe you want one of the following:" + Environment.NewLine + "   Method1"))

    [<Fact>]
    let ``Suggest Modules`` () =
        FSharp """
module Collections =

    let f () = printfn "%s" "Hello"

open Collections_
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 6, Col 6, Line 6, Col 18,
                                 ("The namespace or module 'Collections_' is not defined. Maybe you want one of the following:" + Environment.NewLine + "   Collections"))

    [<Fact>]
    let ``Suggest Namespaces`` () =
        FSharp """
open System.Lema
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 2, Col 13, Line 2, Col 17,
                                 "The namespace 'Lema' is not defined.")

    [<Fact>]
    let ``Suggest Record Labels`` () =
        FSharp """
type MyRecord = { Hello: int; World: bool}

let r = { Hello = 2 ; World = true}

let x = r.ello
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 6, Col 11, Line 6, Col 15,
                                 ("The type 'MyRecord' does not define a field, constructor, or member named 'ello'. Maybe you want one of the following:" + Environment.NewLine + "   Hello"))

    [<Fact>]
    let ``Suggest Record Type for RequireQualifiedAccess Records`` () =
        FSharp """
[<RequireQualifiedAccess>]
type MyRecord = {
    Field1: string
    Field2: int
}

let r = { Field1 = "hallo"; Field2 = 1 }
        """
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 39, Line 8, Col 11, Line 8, Col 17, "The record label 'Field1' is not defined. Maybe you want one of the following:" + Environment.NewLine + "   MyRecord.Field1")
            (Error 39, Line 8, Col 29, Line 8, Col 35, "The record label 'Field2' is not defined. Maybe you want one of the following:" + Environment.NewLine + "   MyRecord.Field2")
        ]

    let private qualifiedRecordLabelSource code =
        FSharp ("""
namespace Test1
type MyRecord = { Label1: string; Label2: string }

namespace Test2
module M =
    type R = { Alpha: int; Beta: int }
module N =
    type Other = { Beta: int }
    type R = { Alpha: int; Beta: int }
module Q =
    [<RequireQualifiedAccess>]
    type R = { Alpha: int; Beta: int }
module C =
    type Other = { Beta: int }
    type R = { Alpha: int; R: int; Beta: int }
module K =
    type R = { Alpha: int; ``mod``: int; ``fixed``: int; ``__SOURCE_FILE__``: int }
module ``My Module`` =
    type R = { ``First Label``: int; ``Second Label``: int }
module Program =
    """ + code)

    // https://github.com/dotnet/fsharp/issues/5613
    [<Theory>]
    [<InlineData("let f () = { Test1.Label1 = \"\"; Label2 = \"\" }", 37, 43, "Label2", "Test1.Label2")>]
    [<InlineData("let f () = { Label1 = \"\"; Test1.Label2 = \"\" }", 18, 24, "Label1", "Test1.Label1")>]
    [<InlineData("let f () = { Test1.MyRecord.Label1 = \"\"; Label2 = \"\" }", 46, 52, "Label2", "Test1.MyRecord.Label2")>]
    [<InlineData("let f () = { M.Alpha = 1; Beta = 2 }", 31, 35, "Beta", "M.Beta")>]
    [<InlineData("let f () = { N.Alpha = 1; Beta = 2 }", 31, 35, "Beta", "N.R.Beta")>]
    [<InlineData("let f () = { Q.Alpha = 1; Beta = 2 }", 31, 35, "Beta", "Q.R.Beta")>]
    [<InlineData("let f () = { K.Alpha = 1; ``mod`` = 2 }", 31, 38, "mod", "K.``mod``")>]
    [<InlineData("let f () = { K.Alpha = 1; ``fixed`` = 2 }", 31, 40, "fixed", "K.``fixed``")>]
    [<InlineData("let f () = { K.Alpha = 1; ``__SOURCE_FILE__`` = 2 }", 31, 50, "__SOURCE_FILE__", "K.``__SOURCE_FILE__``")>]
    [<InlineData("let f () = { ``My Module``.``First Label`` = 1; ``Second Label`` = 2 }", 53, 69, "Second Label", "``My Module``.``Second Label``")>]
    [<InlineData("let p r = match r with { Test1.Label1 = a; Label2 = b } -> a + b", 48, 54, "Label2", "Test1.Label2")>]
    [<InlineData("let f () = { Test1.Label1 = \"\"; Label2 = \"\"; Label3 = \"\" }", 37, 43, "Label2", "Test1.Label2")>]
    let ``Suggest qualified record label`` (code: string, startCol: int, endCol: int, label: string, suggestion: string) =
        let result = qualifiedRecordLabelSource code |> typecheck |> shouldFail
        let expected =
            Error 39, 22, startCol, endCol, $"The record label '{label}' is not defined. Maybe you want one of the following:{Environment.NewLine}   {suggestion}"
        let actual =
            [ for d in result.Output.Diagnostics -> d.Error, d.Range.StartLine, d.Range.StartColumn + 1, d.Range.EndColumn + 1, d.Message ]
        Assert.Contains(expected, actual)

    [<Theory>]
    [<InlineData("let f () = ({ Label1 = \"\"; Label2 = \"\" } : Test1.MyRecord)", null)>]
    [<InlineData("let k () : Test1.MyRecord = { Label1 = \"\"; Label2 = \"\" }", null)>]
    [<InlineData("let q (r: Test1.MyRecord) = match r with { Test1.Label1 = a; Label2 = b } -> a + b", null)>]
    [<InlineData("let f () = { Test1.Label1 = \"\"; Labl9 = \"\" }", "The record label 'Labl9' is not defined.")>]
    [<InlineData("let f () = { Test1.Label1 = \"\"; Label2 = \"\"; Label3 = \"\" }", "The record label 'Label3' is not defined.")>]
    [<InlineData("let f () = { C.Alpha = 1; C.R = 0; Beta = 2 }", "The record label 'Beta' is not defined.")>]
    let ``Suggest qualified record label - no change`` (code: string, expectedMessage: string) =
        let result = qualifiedRecordLabelSource code |> typecheck
        match expectedMessage with
        | null -> result |> shouldSucceed |> ignore
        | message -> result |> shouldFail |> withDiagnosticMessage message |> ignore

    [<Fact>]
    let ``Suggest Type Parameters`` () =
        FSharp """
[<AbstractClass>]
type MyClass<'Bar>() =
   abstract M<'T> : 'T -> 'T
   abstract M2<'T> : 'T -> 'Bar
   abstract M3<'T> : 'T -> 'B
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 6, Col 28, Line 6, Col 30,
                                 "The type parameter 'B is not defined.")


    [<Fact>]
    let ``Suggest Types in Module`` () =
        FSharp """
let x : System.Collections.Generic.Lst = ResizeArray()
        """         |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 2, Col 36, Line 2, Col 39,
                                 ("The type 'Lst' is not defined in 'System.Collections.Generic'. Maybe you want one of the following:" + Environment.NewLine + "   List" + Environment.NewLine + "   IList"))

    [<Fact>]
    let ``Suggest Types in Namespace`` () =
        FSharp """
let x = System.DateTie.MaxValue
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 2, Col 16, Line 2, Col 23,
                                 ("The value, constructor, namespace or type 'DateTie' is not defined. Maybe you want one of the following:" + Environment.NewLine + "   DateTime" + Environment.NewLine + "   DateTimeKind" + Environment.NewLine + "   DateTimeOffset" + Environment.NewLine + "   Data"))

    [<Fact>]
    let ``Suggest Union Cases`` () =
        FSharp """
type MyUnion =
| ASimpleCase
| AnotherCase of int

let u = MyUnion.AntherCase
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 6, Col 17, Line 6, Col 27,
                                 ("The type 'MyUnion' does not define a field, constructor, or member named 'AntherCase'. Maybe you want one of the following:" + Environment.NewLine + "   AnotherCase" + Environment.NewLine + "   IsAnotherCase"))

    [<Fact>]
    let ``Suggest Union Type for RequireQualifiedAccess Unions`` () =
        FSharp """
[<RequireQualifiedAccess>]
type MyUnion =
| MyCase1
| MyCase2 of string

let x : MyUnion = MyCase1
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 7, Col 19, Line 7, Col 26,
                                 ("The value or constructor 'MyCase1' is not defined. Maybe you want one of the following:" + Environment.NewLine + "   MyUnion.MyCase1"))


    [<Fact>]
    let ``Suggest Unions in PatternMatch`` () =
        FSharp """
[<RequireQualifiedAccess>]
type MyUnion =
| Case1
| Case2

let y = MyUnion.Case1

let x =
    match y with
    | MyUnion.Cas1 -> 1
    | _ -> 2
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 39, Line 11, Col 15, Line 11, Col 19,
                                 ("The type 'MyUnion' does not define a field, constructor, or member named 'Cas1'. Maybe you want one of the following:" + Environment.NewLine + "   Case1" + Environment.NewLine + "   Case2"))
