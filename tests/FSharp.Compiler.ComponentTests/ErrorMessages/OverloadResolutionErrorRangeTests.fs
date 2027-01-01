module ErrorMessages.OverloadResolutionErrorRangeTests

open Xunit
open FSharp.Test.Compiler

// https://github.com/dotnet/fsharp/issues/14284
[<Fact>]
let ``Issue 14284 - overload error should cover only method name, not full expression`` () =
    FSharp
        """
type T() =
    static member Instance = T()

    member _.Method(_: double) = ()
    member _.Method(_: int) = ()

T.Instance.Method("")
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 41, Line 8, Col 12, Line 8, Col 18, "No overloads match for method 'Method'.

Known type of argument: string

Available overloads:
 - member T.Method: double -> unit // Argument at index 1 doesn't match
 - member T.Method: int -> unit // Argument at index 1 doesn't match") ]

[<Fact>]
let ``Issue 14284 - overload error for simple static method`` () =
    FSharp
        """
type T() =
    static member Method(_: double) = ()
    static member Method(_: int) = ()

T.Method("")
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 41, Line 6, Col 3, Line 6, Col 9, "No overloads match for method 'Method'.

Known type of argument: string

Available overloads:
 - static member T.Method: double -> unit // Argument at index 1 doesn't match
 - static member T.Method: int -> unit // Argument at index 1 doesn't match") ]

[<Fact>]
let ``Issue 14284 - overload error on chained expression`` () =
    FSharp
        """
type T() =
    static member Instance = T()

    member _.Next = T()
    member _.Method(_: double) = ()
    member _.Method(_: int) = ()

T.Instance.Next.Next.Method("")
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 41, Line 9, Col 22, Line 9, Col 28, "No overloads match for method 'Method'.

Known type of argument: string

Available overloads:
 - member T.Method: double -> unit // Argument at index 1 doesn't match
 - member T.Method: int -> unit // Argument at index 1 doesn't match") ]

[<Fact>]
let ``Issue 14284 - overload error with lambda argument`` () =
    FSharp
        """
type T() =
    static member Instance = T()

    member _.Method(_: double) = ()
    member _.Method(_: int) = ()

T.Instance.Method(fun () -> "")
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 41, Line 8, Col 12, Line 8, Col 18, "No overloads match for method 'Method'.

Known type of argument: (unit -> string)

Available overloads:
 - member T.Method: double -> unit // Argument at index 1 doesn't match
 - member T.Method: int -> unit // Argument at index 1 doesn't match") ]

[<Fact>]
let ``Issue 14284 - backtick-escaped method name`` () =
    FSharp
        """
type T() =
    static member Instance = T()

    member _.``My Method``(_: double) = ()
    member _.``My Method``(_: int) = ()

T.Instance.``My Method``("")
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 41, Line 8, Col 12, Line 8, Col 25, "No overloads match for method 'My Method'.

Known type of argument: string

Available overloads:
 - member T.``My Method`` : double -> unit // Argument at index 1 doesn't match
 - member T.``My Method`` : int -> unit // Argument at index 1 doesn't match") ]

[<Fact>]
let ``Issue 14284 - multiline method access`` () =
    FSharp
        """
type T() =
    static member Instance = T()

    member _.Method(_: double) = ()
    member _.Method(_: int) = ()

T
  .Instance
  .Method("")
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 41, Line 10, Col 4, Line 10, Col 10, "No overloads match for method 'Method'.

Known type of argument: string

Available overloads:
 - member T.Method: double -> unit // Argument at index 1 doesn't match
 - member T.Method: int -> unit // Argument at index 1 doesn't match") ]

[<Fact>]
let ``Issue 14284 - constructor overload error`` () =
    FSharp
        """
module M =
    type T =
        new(_: int) = {}
        new(_: double) = {}

M.T("")
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 41, Line 7, Col 3, Line 7, Col 4, "No overloads match for method 'T'.

Known type of argument: string

Available overloads:
 - new: double -> M.T // Argument at index 1 doesn't match
 - new: int -> M.T // Argument at index 1 doesn't match") ]

[<Fact>]
let ``Regression - ParamArray arg mismatch should not add extra FS0001 duplicates`` () =
    // Pre-existing: main already emits each FS0001 twice (4 total for 2 args).
    // This test ensures the PR does not INCREASE the count.
    let result =
        FSharp
            """
type C() =
    static member M(fmt: string, [<System.ParamArray>] args: int[]) = ()

C.M("{0}", box 1, box 2)
            """
        |> typecheck

    let diags = result.Output.Diagnostics
    let fs0001 = diags |> List.filter (fun d -> d.Error = (Error 1))

    Assert.True(
        fs0001.Length = 4,
        sprintf "Expected 4 FS0001 (pre-existing 2x duplication for 2 args) but got %d. Diagnostics:\n%A" fs0001.Length diags
    )

[<Fact>]
let ``Regression - ByRefKinds library-only types should not add extra FS1204 duplicates`` () =
    // Pre-existing: main already emits each FS1204 twice (4 total for 2 members).
    // This test ensures the PR does not INCREASE the count.
    let result =
        FSharp
            """
type C() =
    static member F(x: ByRefKinds.In) = 1
    static member F(x: ByRefKinds.Out) = 1
            """
        |> typecheck

    let diags = result.Output.Diagnostics
    let fs1204 = diags |> List.filter (fun d -> d.Error = (Error 1204))

    Assert.True(
        fs1204.Length = 4,
        sprintf "Expected 4 FS1204 (pre-existing 2x duplication for 2 members) but got %d. Diagnostics:\n%A" fs1204.Length diags
    )

[<Fact>]
let ``Obsolete diagnostic should point at method name, not full expression`` () =
    FSharp
        """
type T() =
    static member Instance = T()

    [<System.Obsolete("old method")>]
    member _.OldMethod() = ()

T.Instance.OldMethod()
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [
            // Narrowed to terminal ident "OldMethod" via mItemIdent
            (Warning 44, Line 8, Col 12, Line 8, Col 21, "This construct is deprecated. old method")
            // Pre-existing duplicate from name-resolution attribute check (whole application range)
            (Warning 44, Line 8, Col 1, Line 8, Col 23, "This construct is deprecated. old method")
        ]

[<Fact>]
let ``Obsolete diagnostic on static method should point at method name`` () =
    FSharp
        """
module M =
    type Svc() =
        [<System.Obsolete("use NewMethod instead")>]
        static member OldMethod() = ()

M.Svc.OldMethod()
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [
            // Narrowed to terminal ident "OldMethod" via mItemIdent
            (Warning 44, Line 7, Col 7, Line 7, Col 16, "This construct is deprecated. use NewMethod instead")
            // Pre-existing duplicate from name-resolution attribute check (whole application range)
            (Warning 44, Line 7, Col 1, Line 7, Col 18, "This construct is deprecated. use NewMethod instead")
        ]

[<Fact>]
let ``Static indexed property overload error should point at property name`` () =
    FSharp
        """
open System
type Lookup() =
    static member Item with get (key: int) = "int"
    static member Item with get (key: float) = "float"

let _ = Lookup.Item("")
        """
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 41, Line 7, Col 16, Line 7, Col 20, "No overloads match for method 'Item'.

Known type of argument: string

Available overloads:
 - static member Lookup.Item: key: float -> string with get // Argument 'key' doesn't match
 - static member Lookup.Item: key: int -> string with get // Argument 'key' doesn't match") ]

let private equalityHint name =
    $"\nIf '=' is an equality test, put the expression in parentheses: '({name} = ...)'"

let private noCandidatesCases =
    Map
        [ "4969",
          ("""
type Foo() =
  member x.A b = 1 + b
  member x.A b = 1m + b

let foo = Foo()
foo.A<int> 1
""",
           (Error 504, Line 7, Col 1, Line 7, Col 13, "Incorrect generic instantiation. No accessible member named 'A' takes 1 generic arguments.
Candidates:
 - member Foo.A: b: decimal -> decimal
 - member Foo.A: b: int -> int"))

          "4969-extension",
          ("""
open System.Linq
let xs = [ 1 ]
xs.Count<int, string>()
""",
           (Error 504, Line 4, Col 1, Line 4, Col 24, "Incorrect generic instantiation. No accessible member named 'Count' takes 2 generic arguments.
Candidates:
 - (extension) Enumerable.Count<'TSource>() : int
 - (extension) Enumerable.Count<'TSource>(predicate: System.Func<'TSource,bool>) : int"))

          "9517",
          ("""
type Assert =
    static member IsTrue(condition: bool) = ()
    static member IsTrue(condition: bool, message: string) = ()
let x = 0.5
Assert.IsTrue(x = 0.5)
""",
           (Error 508, Line 6, Col 1, Line 6, Col 23, "No accessible member or object constructor named 'IsTrue' takes 0 arguments. The named argument 'x' doesn't correspond to any argument or settable return property for any overload.
Candidates:
 - static member Assert.IsTrue: condition: bool * message: string -> unit
 - static member Assert.IsTrue: condition: bool -> unit"
            + equalityHint "x"))

          "9517-equal-arity",
          ("""
type T =
    static member M(condition: bool) = ()
    static member M(condition: string) = ()
let x = 0.5
T.M(x = 0.5)
""",
           (Error 508, Line 6, Col 1, Line 6, Col 13, "No accessible member or object constructor named 'M' takes 0 arguments. The named argument 'x' doesn't correspond to any argument or settable return property for any overload.
Candidates:
 - static member T.M: condition: bool -> unit
 - static member T.M: condition: string -> unit"
            + equalityHint "x"))

          "9517-single",
          ("""
type TryOut =
    static member Works(condition: bool) = ()
let x = 0.5
TryOut.Works(x = 0.5)
""",
           (Error 495, Line 5, Col 14, Line 5, Col 15, "The member or object constructor 'Works' has no argument or settable return property 'x'. The required signature is static member TryOut.Works: condition: bool -> unit."
            + equalityHint "x"))

          "9517-not-a-value",
          ("""
type TryOut =
    static member Works(condition: bool) = ()
TryOut.Works(y = true)
""",
           (Error 495, Line 4, Col 14, Line 4, Col 15, "The member or object constructor 'Works' has no argument or settable return property 'y'. The required signature is static member TryOut.Works: condition: bool -> unit."))

          "9517-explicit-optional",
          ("""
type T =
    static member M(?condition: bool) = ()
let x = true
T.M(?x = Some true)
""",
           (Error 495, Line 5, Col 6, Line 5, Col 7, "The member or object constructor 'M' has no argument or settable return property 'x'. The required signature is static member T.M: ?condition: bool -> unit."))

          "9517-escaped-name",
          ("""
type TryOut =
    static member Works(condition: bool) = ()
let ``open`` = 0.5
TryOut.Works(``open`` = 0.5)
""",
           (Error 495, Line 5, Col 14, Line 5, Col 22, "The member or object constructor 'Works' has no argument or settable return property 'open'. The required signature is static member TryOut.Works: condition: bool -> unit."
            + equalityHint "``open``"))

          "9517-hint-names-reported-arg",
          ("""
type Assert =
    static member IsTrue(condition: bool) = ()
    static member IsTrue(condition: bool, message: string) = ()
let b = 1
Assert.IsTrue(b = 1, a = 2)
""",
           (Error 508, Line 6, Col 1, Line 6, Col 28, "No accessible member or object constructor named 'IsTrue' takes 0 arguments. The named argument 'a' doesn't correspond to any argument or settable return property for any overload.
Candidates:
 - static member Assert.IsTrue: condition: bool * message: string -> unit
 - static member Assert.IsTrue: condition: bool -> unit"))

          "9517-attribute",
          ("""
type MyAttribute(condition: bool) =
    inherit System.Attribute()
let x = 1
[<My(x = 1)>]
let f () = ()
""",
           (Error 495, Line 5, Col 6, Line 5, Col 7, "The object constructor 'MyAttribute' has no argument or settable return property 'x'. The required signature is new: condition: bool -> MyAttribute."))

          "10564",
          ("""
type D(year: int, month: int, day: int) =
    new() = D(0, 0, 0)
D(year = "2020")
""",
           (Error 507, Line 4, Col 1, Line 4, Col 17, "No accessible member or object constructor named 'D' takes 0 arguments. Note the call to this member also provides 1 named arguments.
Candidates:
 - new: unit -> D
 - new: year: int * month: int * day: int -> D"))

          "10564-506",
          ("""
type T() =
    member _.M(a: int) = ()
    static member M(a: int, b: int) = ()
    member private _.M(a: string, b: int) = ()
let t = T()
t.M(1, 2)
""",
           (Error 506, Line 7, Col 1, Line 7, Col 10, "No accessible member or object constructor named 'M' takes 2 arguments
Candidates:
 - member T.M: a: int -> unit
 - static member T.M: a: int * b: int -> unit"))

          "10564-508",
          ("""
type U() =
    member _.N(a: int) = ()
    member _.N(a: int, b: int) = ()
    member private _.N(a: int, b: string) = ()
U().N(1, q = 2)
""",
           (Error 508, Line 6, Col 1, Line 6, Col 16, "No accessible member or object constructor named 'N' takes 1 arguments. The named argument 'q' doesn't correspond to any argument or settable return property for any overload.
Candidates:
 - member U.N: a: int * b: int -> unit
 - member U.N: a: int -> unit"))

          "10564-param-array",
          ("""
type T =
    static member M(a: int, [<System.ParamArray>] args: obj[]) = ()
T.M(1, x = 2)
""",
           (Error 508, Line 4, Col 1, Line 4, Col 14, "No accessible member or object constructor named 'M' takes 1 arguments. The named argument 'x' doesn't correspond to any argument or settable return property for any overload.
Candidates:
 - static member T.M: a: int * [<System.ParamArray>] args: obj array -> unit")) ]

// https://github.com/dotnet/fsharp/issues/4969, https://github.com/dotnet/fsharp/issues/9517, https://github.com/dotnet/fsharp/issues/10564
[<Theory>]
[<InlineData("4969")>]
[<InlineData("4969-extension")>]
[<InlineData("9517")>]
[<InlineData("9517-equal-arity")>]
[<InlineData("9517-single")>]
[<InlineData("9517-not-a-value")>]
[<InlineData("9517-explicit-optional")>]
[<InlineData("9517-escaped-name")>]
[<InlineData("9517-hint-names-reported-arg")>]
[<InlineData("9517-attribute")>]
[<InlineData("10564")>]
[<InlineData("10564-506")>]
[<InlineData("10564-508")>]
[<InlineData("10564-param-array")>]
let ``Method call errors name the problem and list accessible candidates`` (case: string) =
    let source, diagnostic = noCandidatesCases[case]

    FSharp source
    |> typecheck
    |> shouldFail
    |> withDiagnostics [ diagnostic ]

[<Fact>]
let ``Positional argument after named argument gets no equality test hint`` () =
    FSharp
        """
type T =
    static member M(a: int) = ()
let z = 1
T.M(a = 1, z)
"""
    |> typecheck
    |> shouldFail
    |> withDiagnostics
        [ (Error 691, Line 5, Col 12, Line 5, Col 13, "Named arguments must appear after all other arguments")
          (Error 495, Line 5, Col 12, Line 5, Col 13, "The member or object constructor 'M' has no argument or settable return property 'z'. The required signature is static member T.M: a: int -> unit.") ]
