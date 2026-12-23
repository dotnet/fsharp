module ErrorMessages.DiagnosticRegressionTests

open Xunit
open FSharp.Test.Compiler

let private indeterminateTypeMessage =
    "The type of this expression could not be inferred before accessing its members. Add a type annotation, e.g. (expr: SomeType), to constrain the type before this point."

// https://github.com/dotnet/fsharp/issues/6715
[<Fact>]
let ``Issue 6715 - land is a valid identifier after ML compat removal`` () =
    FSharp
        """
let land = 3
let lor = 4
let lxor = 5
let lsl = 6
let lsr = 7
let asr = 8
let sum = land + lor + lxor + lsl + lsr + asr
        """
    |> asLibrary
    |> typecheck
    |> shouldSucceed

// https://github.com/dotnet/fsharp/issues/15655
[<Fact>]
let ``Issue 15655 - error codes 999 and 3217 are distinct`` () =
    // Verify that notAFunctionButMaybeIndexerErrorCode (3217) is distinct from packageManagerError (999)
    // by triggering a "not a function but maybe indexer" error
    FSharp
        """
let d = System.Collections.Generic.Dictionary<string,int>()
let v = d ["key"]
        """
    |> typecheck
    |> shouldFail
    |> withErrorCode 3217


// https://github.com/dotnet/fsharp/issues/13697
[<Fact>]
let ``Issue 13697 - typeof with out of scope type in attribute should report FS0039`` () =
    FSharp
        """
type FooAttribute(t:System.Type) = inherit System.Attribute()
[<Foo(typeof<OutOfScopeType>)>]
type Vehicle() = class end
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 39, Line 3, Col 14, Line 3, Col 28, "The type 'OutOfScopeType' is not defined.")
          (Error 267, Line 3, Col 7, Line 3, Col 29, "This is not a valid constant expression or custom attribute value") ]

// https://github.com/dotnet/fsharp/issues/10043
[<Fact>]
let ``Issue 10043 - backtick in type annotation should not report unexpected keyword`` () =
    FSharp
        """
let i:float`1 = 3.0
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 3563, Line 2, Col 12, Line 2, Col 13, "This is not a valid identifier")
          (Error 10, Line 2, Col 13, Line 2, Col 14, "Unexpected integer literal in binding. Expected '=' or other token.") ]

// https://github.com/dotnet/fsharp/issues/10043
[<Fact>]
let ``Issue 10043 - at sign in type annotation should report infix operator`` () =
    FSharp
        """
let i:float@1 = 3.0
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 615, Line 2, Col 12, Line 2, Col 13, "Unexpected infix operator in type expression") ]

// https://github.com/dotnet/fsharp/issues/10043
[<Fact>]
let ``Issue 10043 - bang in type annotation should report reserved identifier`` () =
    FSharp
        """
let i:float!1 = 3.0
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 1141, Line 2, Col 7, Line 2, Col 13, "Identifiers followed by '!' are reserved for future use")
          (Error 10, Line 2, Col 13, Line 2, Col 14, "Unexpected integer literal in binding. Expected '=' or other token.") ]

// https://github.com/dotnet/fsharp/issues/7177
[<Fact>]
let ``Issue 7177 - never matched warning FS0026 is emitted when active pattern precedes wildcard rules`` () =
    FSharp """
let (|AP|_|) (x: obj) = Some()

let _ =
    match obj() with
    | AP _ -> ()
    | _ -> ()
    | _ -> ()
    """
    |> asLibrary
    |> typecheck
    |> shouldFail
    |> withWarningCode 26

// https://github.com/dotnet/fsharp/issues/16410
[<Fact>]
let ``Issue 16410 - no spurious FS3570 warning with KeyValue active pattern`` () =
    FSharp
        """
open System.Collections.Generic

module Map =
    let update empty k f m =
        match Map.tryFind k m with
        | Some v -> Map.add k (f v) m
        | None -> Map.add k (f empty) m

let invert (dict: IDictionary<'k,#seq<'k>>): Map<'k,Set<'k>> =
    (Map.empty, dict)
    ||> Seq.fold (fun res (KeyValue (k, ks)) ->
            (res, ks)
            ||> Seq.fold (fun res vk -> res |> Map.update Set.empty vk _.Add(k))
        )
        """
    |> typecheck
    |> shouldSucceed

let private rangeFixSources =
    dict
        [ "11288-default",
          ("""module Foo =
    let inline (==) a b = a + b

let o = obj()
let _ = Foo.(==) o
""",
           [ (Error 71, Line 5, Col 9, Line 5, Col 17,
              "Type constraint mismatch when applying the default type 'obj' for a type inference variable. The type 'obj' does not support the operator '+' Consider adding further type constraints") ])
          "11288-mismatch",
          ("""module Foo =
    let inline (==) a b = a + b

let _ = Foo.(==) 1 "a"
""",
           [ (Error 1, Line 4, Col 20, Line 4, Col 23, "The type 'string' does not match the type 'int'")
             (Error 43, Line 4, Col 9, Line 4, Col 17, "The type 'string' does not match the type 'int'") ])
          "17962-member",
          ("""type MyType =
    { MyField : string }
    member this.Length = this.MyProperty.Length
    member this.MyProperty = this.MyField
""",
           [ (Error 72, Line 3, Col 26, Line 3, Col 41, indeterminateTypeMessage) ])
          "17962-let",
          ("""let f x = x.Length
let g x = (id x).Length
""",
           [ (Error 72, Line 1, Col 11, Line 1, Col 12, indeterminateTypeMessage)
             (Error 72, Line 2, Col 11, Line 2, Col 17, indeterminateTypeMessage) ]) ]

// https://github.com/dotnet/fsharp/issues/11288
// https://github.com/dotnet/fsharp/issues/17962
[<Theory>]
[<InlineData "11288-default">]
[<InlineData "11288-mismatch">]
[<InlineData "17962-member">]
[<InlineData "17962-let">]
let ``Diagnostic ranges point at the offending expression`` (case: string) =
    let source, expected = rangeFixSources[case]
    FSharp source |> typecheck |> shouldFail |> withDiagnostics expected

[<Fact>]
let ``Unqualified parenthesized operator keeps its range`` () =
    FSharp
        """
let inline (==) a b = a + b
let o = obj()
let _ = (==) o
"""
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 71, Line 4, Col 10, Line 4, Col 12,
           "Type constraint mismatch when applying the default type 'obj' for a type inference variable. The type 'obj' does not support the operator '+' Consider adding further type constraints") ]

let private tuplePatternImpl =
    """module Module

let g (a, b) = a + b |> ignore
"""

let private argNameMismatchRanges sigArgs useTransparentCompiler =
    Fsi $"module Module\n\nval g: {sigArgs} -> unit\n"
    |> withAdditionalSourceFile (FsSource tuplePatternImpl)
    |> withOptions [ "--warnon:3218" ]
    |> typecheckProject true useTransparentCompiler
    |> _.Diagnostics
    |> Array.filter (fun d -> d.ErrorNumber = 3218)
    |> Array.map (fun d -> d.StartLine, d.StartColumn, d.EndLine, d.EndColumn)

// https://github.com/dotnet/fsharp/issues/14018
[<Theory>]
[<InlineData true>]
[<InlineData false>]
let ``Issue 14018 - no FS3218 when a tuple pattern implements a named tuple argument`` useTransparentCompiler =
    Assert.Empty(argNameMismatchRanges "c: (int * int)" useTransparentCompiler)

[<Theory>]
[<InlineData true>]
[<InlineData false>]
let ``FS3218 still reported for each named tupled argument`` useTransparentCompiler =
    Assert.Equal<(int * int * int * int)[]>([| (3, 7, 3, 8); (3, 10, 3, 11) |], argNameMismatchRanges "c: int * d: int" useTransparentCompiler)
