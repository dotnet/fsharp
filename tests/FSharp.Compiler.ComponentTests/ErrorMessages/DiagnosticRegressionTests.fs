module ErrorMessages.DiagnosticRegressionTests

open Xunit
open FSharp.Test
open FSharp.Test.Compiler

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

let private declarationDiagnosticCases =
    dict
        [ "1361-measure",
          (asLibrary,
           """
module M
[<Measure>] type kg
let a (x: kg float) = x
           """,
           [ (Error 706, Line 4, Col 11, Line 4, Col 19, "Units-of-measure cannot be used as prefix arguments to a type. Rewrite as postfix arguments in angle brackets.") ])

          "1361-measure-generic",
          (asLibrary,
           """
module M
let c (x: float int) = x
           """,
           [ (Error 706, Line 3, Col 11, Line 3, Col 20, "Units-of-measure cannot be used as prefix arguments to a type. Rewrite as postfix arguments in angle brackets.") ])

          "1361",
          (asLibrary,
           """
module M
let b (x: option int) = x
           """,
           [ (Error 706, Line 3, Col 11, Line 3, Col 21, "'option' is a type, not a unit of measure, so it cannot be used as a prefix argument to 'int'. Did you mean 'int option' or 'option<int>'?") ])

          "5351",
          (asLibrary,
           """
module M
open System
type R =
    { X: ReadOnlySpan<int>
      Y: ReadOnlySpan<double> }
let g (s: Span<'T>) = ()
let f() =
    let s = Span<int>.Empty
    s |> g
           """,
           [ (Warning 1178, Line 4, Col 6, Line 4, Col 7, "The struct, record or union type 'R' is not structurally comparable because the type 'ReadOnlySpan<int>' does not satisfy the 'comparison' constraint. Consider adding the 'NoComparison' attribute to the type 'R' to clarify that the type is not comparable")
             (Error 412, Line 5, Col 7, Line 5, Col 8, "The byref-like type 'ReadOnlySpan<int>' cannot be used as a type argument or field type here. Only byref-like structs and .NET type parameters declared with 'allows ref struct' accept byref-like types.")
             (Error 437, Line 4, Col 6, Line 4, Col 7, "The type 'R' cannot store the byref-like value of field 'X' of type 'ReadOnlySpan<int>'. Only byref-like structs ([<IsByRefLike; Struct>]) can contain byref-like fields.")
             (Error 412, Line 6, Col 7, Line 6, Col 8, "The byref-like type 'ReadOnlySpan<double>' cannot be used as a type argument or field type here. Only byref-like structs and .NET type parameters declared with 'allows ref struct' accept byref-like types.")
             (Error 437, Line 4, Col 6, Line 4, Col 7, "The type 'R' cannot store the byref-like value of field 'Y' of type 'ReadOnlySpan<double>'. Only byref-like structs ([<IsByRefLike; Struct>]) can contain byref-like fields.")
             (Error 412, Line 10, Col 5, Line 10, Col 11, "The byref-like type 'Span<int>' cannot be used as a type argument or field type here. Only byref-like structs and .NET type parameters declared with 'allows ref struct' accept byref-like types.") ])

          "8349",
          (asLibrary,
           """
module InlineTest
let private pi() = 3.
let inline radius r = 2. * (pi()) * r
           """,
           [ (Error 1113, Line 4, Col 12, Line 4, Col 18, "The value 'radius' was marked inline but its implementation makes use of 'pi', which is internal or private and not sufficiently accessible") ])

          "8349-chain",
          (asLibrary,
           """
module M
let private helper () = 1
let inline private g () = helper ()
let inline f () = g ()
           """,
           [ (Error 1113, Line 5, Col 12, Line 5, Col 13, "The value 'f' was marked inline but its implementation makes use of 'helper', which is internal or private and not sufficiently accessible") ])

          "12548",
          (asLibrary,
           """
module M
let arr2 = [|1; 2; 3|]
use arrFixed2 = fixed arr2
           """,
           [ (Warning 524, Line 4, Col 1, Line 4, Col 27, "'use' bindings are not permitted in modules and are treated as 'let' bindings")
             (Error 3207, Line 4, Col 5, Line 4, Col 14, "'fixed' cannot be used in a module-level or class 'let' binding. Move the 'use x = fixed expr' declaration into a function or method.") ])

          "12548-exe",
          (asExe,
           """
let arr2 = [|1; 2; 3|]
use arrFixed2 = fixed arr2
           """,
           [ (Warning 524, Line 3, Col 1, Line 3, Col 27, "'use' bindings are not permitted in modules and are treated as 'let' bindings")
             (Error 3207, Line 3, Col 5, Line 3, Col 14, "'fixed' cannot be used in a module-level or class 'let' binding. Move the 'use x = fixed expr' declaration into a function or method.") ]) ]

// https://github.com/dotnet/fsharp/issues/1361, 5351, 8349, 12548
[<TheoryForNETCOREAPP>]
[<InlineData("1361-measure")>]
[<InlineData("1361-measure-generic")>]
[<InlineData("1361")>]
[<InlineData("5351")>]
[<InlineData("8349")>]
[<InlineData("8349-chain")>]
[<InlineData("12548")>]
[<InlineData("12548-exe")>]
let ``Declaration and type-check errors name the offending construct`` (case: string) =
    let target, source, expected = declarationDiagnosticCases[case]

    FSharp source
    |> target
    |> withNoWarn 9
    |> compile
    |> shouldFail
    |> withDiagnostics expected

// https://github.com/dotnet/fsharp/issues/8349
[<Fact>]
let ``Issue 8349 - optimizer FS1113 names the inaccessible value`` () =
    Fsi
        """
module Test
val internal secret: int -> int
        """
    |> withAdditionalSourceFile (
        FsSource
            """
module Test
open System.Runtime.CompilerServices
[<MethodImpl(MethodImplOptions.NoInlining)>]
let internal secret x = x + 1
type Bag() =
    member inline _.Wrap(x) = secret x
            """
    )
    |> asLibrary
    |> withOptimize
    |> compile
    |> shouldFail
    |> withDiagnostics
        [ (Error 1113, Line 7, Col 21, Line 7, Col 25, "The value 'Wrap' was marked inline but its implementation makes use of 'secret', which is internal or private and not sufficiently accessible") ]
