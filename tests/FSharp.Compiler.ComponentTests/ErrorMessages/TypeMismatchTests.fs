// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace ErrorMessages

open Xunit
open FSharp.Test.Compiler

module ``Type Mismatch`` =

    module ``Different tuple lengths`` =

        [<Fact>]
        let ``Known type on the left``() =
            FSharp """
let x a b c : int * int = a, b, c
            """
            |> typecheck
            |> shouldFail
            |> withDiagnostics [
                (Error 1, Line 2, Col 27, Line 2, Col 34,
                 "Type mismatch. Expecting a tuple of length 2 of type\n    int * int    \nbut given a tuple of length 3 of type\n    'a * 'b * 'c    \n")
            ]

        [<Fact>]
        let ``Type annotation propagates to the error message``() =
            FSharp """
let x a b (c: string) : int * int = a, b, c
let y a (b: string) c : int * int = a, b, c
            """
            |> typecheck
            |> shouldFail
            |> withDiagnostics [
                (Error 1, Line 2, Col 37, Line 2, Col 44,
                 "Type mismatch. Expecting a tuple of length 2 of type\n    int * int    \nbut given a tuple of length 3 of type\n    'a * 'b * string    \n")
                (Error 1, Line 3, Col 37, Line 3, Col 44,
                 "Type mismatch. Expecting a tuple of length 2 of type\n    int * int    \nbut given a tuple of length 3 of type\n    'a * string * 'b    \n")
            ]

        [<Fact>]
        let ``Known type on the right``() =
            FSharp """
let x : int * string = 1, ""
let a, b, c = x
            """
            |> typecheck
            |> shouldFail
            |> withDiagnostics [
                (Error 1, Line 3, Col 15, Line 3, Col 16,
                 "Type mismatch. Expecting a tuple of length 3 of type\n    'a * 'b * 'c    \nbut given a tuple of length 2 of type\n    int * string    \n")
            ]

        [<Fact>]
        let ``Known types on both sides``() =
            FSharp """
let x: int * int * int = 1, ""
let x: int * string * int = "", 1
let x: int * int = "", "", 1
            """
            |> typecheck
            |> shouldFail
            |> withDiagnostics [
                (Error 1, Line 2, Col 26, Line 2, Col 31,
                 "Type mismatch. Expecting a tuple of length 3 of type\n    int * int * int    \nbut given a tuple of length 2 of type\n    int * string    \n")
                (Error 1, Line 3, Col 29, Line 3, Col 34,
                 "Type mismatch. Expecting a tuple of length 3 of type\n    int * string * int    \nbut given a tuple of length 2 of type\n    string * int    \n")
                (Error 1, Line 4, Col 20, Line 4, Col 29,
                 "Type mismatch. Expecting a tuple of length 2 of type\n    int * int    \nbut given a tuple of length 3 of type\n    string * string * int    \n")
            ]

        [<Fact>]
        let ``Patterns minimal`` () =
            FSharp """
let test (x : int * string * char) =
    match x with
    | 10, "20"      -> true
    | _ -> false
            """
            |> typecheck
            |> shouldFail
            |> withDiagnostics [
                (Error 1, Line 4, Col 7, Line 4, Col 15,
                 "Type mismatch. Expecting a tuple of length 3 of type\n    int * string * char    \nbut given a tuple of length 2 of type\n    int * string    \n")
            ]

        [<Fact>]
        let ``Patterns with inference`` () =
            FSharp """
let test x =
    match x with
    |  0,  "1", '2' -> true
    | 10, "20"      -> true
    |     "-1", '0' -> true
    | 99,       '9' -> true
    | _ -> false
            """
            |> typecheck
            |> shouldFail
            |> withDiagnostics [
                (Error 1, Line 5, Col 7, Line 5, Col 15,
                 "Type mismatch. Expecting a tuple of length 3 of type\n    int * string * char    \nbut given a tuple of length 2 of type\n    int * string    \n")
                (Error 1, Line 6, Col 11, Line 6, Col 20,
                 "Type mismatch. Expecting a tuple of length 3 of type\n    int * string * char    \nbut given a tuple of length 2 of type\n    string * char    \n")
                (Error 1, Line 7, Col 7, Line 7, Col 20,
                 "Type mismatch. Expecting a tuple of length 3 of type\n    int * string * char    \nbut given a tuple of length 2 of type\n    int * char    \n")
            ]

        [<Fact>]
        let ``Else branch context``() =
            FSharp """
let f1(a, b: string, c) =
    if true then (1, 2) else (a, b, c)
            """
            |> typecheck
            |> shouldFail
            |> withDiagnostics [
                (Error 1, Line 3, Col 31, Line 3, Col 38,
                 "All branches of an 'if' expression must return values implicitly convertible to the type of the first branch, which here is a tuple of length 2 of type\n    int * int    \nThis branch returns a tuple of length 3 of type\n    'a * string * 'b    \n")
            ]

        [<Fact>]
        let ``Match branch context``() =
            FSharp """
let f x =
    match x with
    | 0 -> 0, 0, 0
    | _ -> "a", "a"
                   """
            |> typecheck
            |> shouldFail
            |> withDiagnostics [
                (Error 1, Line 5, Col 12, Line 5, Col 20,
                 "All branches of a pattern match expression must return values implicitly convertible to the type of the first branch, which here is a tuple of length 3 of type\n    int * int * int    \nThis branch returns a tuple of length 2 of type\n    string * string    \n")
            ]

        [<Fact>]
        let ``If context`` () =
            FSharp """
let y : bool * int * int =
    if true then "A", "B"
    else "B", "C"
                   """
            |> typecheck
            |> shouldFail
            |> withDiagnostics [
                (Error 1, Line 3, Col 18, Line 3, Col 26,
                 "The 'if' expression needs to return a tuple of length 3 of type\n    bool * int * int    \nto satisfy context type requirements. It currently returns a tuple of length 2 of type\n    string * string    \n")
                (Error 1, Line 4, Col 10, Line 4, Col 18,
                "All branches of an 'if' expression must return values implicitly convertible to the type of the first branch, which here is a tuple of length 3 of type\n    bool * int * int    \nThis branch returns a tuple of length 2 of type\n    string * string    \n")
            ]

        [<Fact>]
        let ``Array context`` () =
            FSharp """
let f x y = [| 1, 2; x, "a", y |]
                   """
            |> typecheck
            |> shouldFail
            |> withDiagnostics [
                (Error 1, Line 2, Col 22, Line 2, Col 31,
                 "All elements of an array must be implicitly convertible to the type of the first element, which here is a tuple of length 2 of type\n    int * int    \nThis element is a tuple of length 3 of type\n    'a * string * 'b    \n")
            ]

        [<Fact>]
        let ``List context`` () =
            FSharp """
let f x y = [ 1, 2; x, "a", y ]
                   """
            |> typecheck
            |> shouldFail
            |> withDiagnostics [
                (Error 1, Line 2, Col 21, Line 2, Col 30,
                 "All elements of a list must be implicitly convertible to the type of the first element, which here is a tuple of length 2 of type\n    int * int    \nThis element is a tuple of length 3 of type\n    'a * string * 'b    \n")
            ]

    [<Fact>]
    let ``return Instead Of return!``() =
        FSharp """
let rec foo() = async { return foo() }
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 1, Line 2, Col 32, Line 2, Col 37,
                                 "Type mismatch. Expecting a\n    ''a'    \nbut given a\n    'Async<'a>'    \nThe types ''a' and 'Async<'a>' cannot be unified. Consider using 'return!' instead of 'return'.")

    [<Fact>]
    let ``yield Instead Of yield!``() =
        FSharp """
type Foo() =
  member this.Yield(x) = [x]

let rec f () = Foo() { yield f ()}
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 1, Line 5, Col 30, Line 5, Col 34,
                                 "Type mismatch. Expecting a\n    ''a'    \nbut given a\n    ''a list'    \nThe types ''a' and ''a list' cannot be unified. Consider using 'yield!' instead of 'yield'.")

    [<Fact>]
    let ``Ref Cell Instead Of Not``() =
        FSharp """
let x = true
if !x then
    printfn "hello"
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 1, Line 3, Col 5, Line 3, Col 6,
                                 ("This expression was expected to have type\n    'bool ref'    \nbut here has type\n    'bool'    " + System.Environment.NewLine + "The '!' operator is used to dereference a ref cell. Consider using 'not expr' here."))

    [<Fact>]
    let ``Ref Cell Instead Of Not 2``() =
        FSharp """
let x = true
let y = !x
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 1, Line 3, Col 10, Line 3, Col 11,
                                 ("This expression was expected to have type\n    ''a ref'    \nbut here has type\n    'bool'    " + System.Environment.NewLine + "The '!' operator is used to dereference a ref cell. Consider using 'not expr' here."))

    [<Fact>]
    let ``Guard Has Wrong Type``() =
        FSharp """
let x = 1
match x with
| 1 when "s" -> true
| _ -> false
        """
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error   1,  Line 4, Col 10, Line 4, Col 13, "A pattern match guard must be of type 'bool', but this 'when' expression is of type 'string'.")
            (Warning 20, Line 3, Col 1,  Line 5, Col 13, "The result of this expression has type 'bool' and is implicitly ignored. Consider using 'ignore' to discard this value explicitly, e.g. 'expr |> ignore', or 'let' to bind the result to a name, e.g. 'let result = expr'.")]

    [<Fact>]
    let ``Runtime Type Test In Pattern``() =
        FSharp """
open System.Collections.Generic

let orig = Dictionary<obj,obj>()

let c =
  match orig with
  | :? IDictionary<obj,obj> -> "yes"
  | _ -> "no"
        """
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Warning 67,  Line 8, Col 5, Line 8, Col 28, "This type test or downcast will always hold")
            (Error   193, Line 8, Col 5, Line 8, Col 28, "Type constraint mismatch. The type \n    'IDictionary<obj,obj>'    \nis not compatible with type\n    'Dictionary<obj,obj>'    \n")]

    [<Fact>]
    let ``Runtime Type Test In Pattern 2``() =
        FSharp """
open System.Collections.Generic

let orig = Dictionary<obj,obj>()

let c =
  match orig with
  | :? IDictionary<obj,obj> as y -> "yes" + y.ToString()
  | _ -> "no"
        """
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Warning 67,  Line 8, Col 5, Line 8, Col 28, "This type test or downcast will always hold")
            (Error   193, Line 8, Col 5, Line 8, Col 28, "Type constraint mismatch. The type \n    'IDictionary<obj,obj>'    \nis not compatible with type\n    'Dictionary<obj,obj>'    \n")]

    [<Fact>]
    let ``Override Errors``() =
        FSharp """
type Base() =
    abstract member Member: int * string -> string
    default x.Member (i, s) = s

type Derived1() =
    inherit Base()
    override x.Member() = 5

type Derived2() =
    inherit Base()
    override x.Member (i : int) = "Hello"

type Derived3() =
    inherit Base()
    override x.Member (s : string, i : int) = sprintf "Hello %s" s
        """
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
                (Error 856, Line 8,  Col 16, Line 8,  Col 22, "This override takes a different number of arguments to the corresponding abstract member. The following abstract members were found:" + System.Environment.NewLine + "   abstract Base.Member: int * string -> string")
                (Error 856, Line 12, Col 16, Line 12, Col 22, "This override takes a different number of arguments to the corresponding abstract member. The following abstract members were found:" + System.Environment.NewLine + "   abstract Base.Member: int * string -> string")
                (Error 1,   Line 16, Col 24, Line 16, Col 34, "This expression was expected to have type\n    'int'    \nbut here has type\n    'string'    ")]

    [<Fact>]
    let ``Interface member with tuple argument should give error message with better solution``() =
        FSharp """
type IFoo = 
  abstract member Bar: (int * int) -> int
  
type Foo =
  interface IFoo with
    member _.Bar (x, y) = x + y
"""
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 3577, Line 7, Col 14, Line 7, Col 17,
                                 """This override takes a tuple instead of multiple arguments. Try to add an additional layer of parentheses at the method definition (e.g. 'member _.Foo((x, y))'), or remove parentheses at the abstract method declaration (e.g. 'abstract member Foo: 'a * 'b -> 'c').""")

    [<Fact>]
    let ``Elements in computed lists, arrays and sequences``() =
        FSharp """
let f1 =
    [|
        if true then
            1
        "wrong" 
    |]

let f2: int list =
    [
        if true then
            "a"
        yield! [ 3; 4 ] 
    ]

let f3 =
    [
        if true then
            "a"
            "b"
        yield! [ 3; 4 ] 
    ]

let f4 =
    seq {
        1L
        let _ = ()
        2.5
        3L
    }
        """
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 1,   Line 6,  Col 9,  Line 6,  Col 16, "This expression was expected to have type\n    'int'    \nbut here has type\n    'string'    ")
            (Error 1,   Line 12, Col 13, Line 12, Col 16, "This expression was expected to have type\n    'int'    \nbut here has type\n    'string'    ")
            (Error 193, Line 21, Col 16,  Line 21, Col 24, "Type constraint mismatch. The type \n    'int list'    \nis not compatible with type\n    'string seq'    \n")
            (Error 1,   Line 28, Col 9,  Line 28, Col 12, "This expression was expected to have type\n    'int64'    \nbut here has type\n    'float'    ")
        ]

    [<Fact>]
    let ``Error when tuples have differing lengths and we do not know the types.``() =
        Fsx """
let foo items =
    for (a,b,c) in items do
        printfn "%A" (a, c)

[<EntryPoint>]
let main args =
    foo (seq {1..10} |> Seq.pairwise)
    0
        """
        |> asExe
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 8, Col 25, Line 8, Col 37, "The tuples have differing lengths of 3 and 2")
        ]

    module ``Not a function`` =

        [<Theory>]
        [<InlineData("let x = 5", "x", "int")>]
        [<InlineData("let s = \"hello\"", "s", "string")>]
        [<InlineData("let b = true", "b", "bool")>]
        [<InlineData("let t = (1, 2)", "t", "(int * int)")>]
        let ``Value applied as function shows concrete type`` (valueDef: string) (varName: string) (expectedType: string) =
            FSharp
                $"""
{valueDef}
let y = {varName} 10
            """
            |> typecheck
            |> shouldFail
            |> withSingleDiagnostic
                (Error 3,
                 Line 3,
                 Col 9,
                 Line 3,
                 Col 10,
                 $"This value is not a function and cannot be applied. It has type '{expectedType}', which does not accept arguments.")

        [<Fact>]
        let ``Record value applied as function shows type`` () =
            FSharp
                """
type MyRecord = { Name: string }
let r = { Name = "hello" }
let y = r 10
            """
            |> typecheck
            |> shouldFail
            |> withSingleDiagnostic
                (Error 3,
                 Line 4,
                 Col 9,
                 Line 4,
                 Col 10,
                 "This value is not a function and cannot be applied. It has type 'MyRecord', which does not accept arguments.")

        [<Fact>]
        let ``Generic value applied as function shows plain error`` () =
            FSharp
                """
let f<'a when 'a : struct> (x: 'a) = x 10
                """
            |> typecheck
            |> shouldFail
            |> withSingleDiagnostic
                (Error 3,
                 Line 2,
                 Col 38,
                 Line 2,
                 Col 39,
                 "This value is not a function and cannot be applied.")

    [<Fact>]
    let ``Tuple actual type says 'is a tuple of type'``() =
        FSharp """
let f (x: int) (y: int) : string = x, y
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 1, Line 2, Col 36, Line 2, Col 40,
                                 "This expression was expected to have type\n    'string'    \nbut is a tuple of type\n    'int * int'    ")

    [<Fact>]
    let ``Catch-all tuple type says 'but given a tuple of type'``() =
        FSharp """
let rec f () = f (), f ()
        """
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 2, Col 16, Line 2, Col 20,
             "Type mismatch. Expecting a\n    ''a'    \nbut given a tuple of type\n    ''a * 'b'    \nThe types ''a' and ''a * 'b' cannot be unified.")
            (Error 1, Line 2, Col 22, Line 2, Col 26,
             "Type mismatch. Expecting a\n    ''a'    \nbut given a tuple of type\n    ''b * 'a'    \nThe types ''a' and ''b * 'a' cannot be unified.")
        ]

    [<Fact>]
    let ``Non-tuple actual type says 'but here has type'``() =
        FSharp """
let f (x: int) : string = x
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 1, Line 2, Col 27, Line 2, Col 28,
                                 "This expression was expected to have type\n    'string'    \nbut here has type\n    'int'    ")

    [<Fact>]
    let ``Type alias for tuple still says 'is a tuple of type'``() =
        FSharp """
type Pair = int * int
let f (x: Pair) : string = x
        """
        |> typecheck
        |> shouldFail
        |> withSingleDiagnostic (Error 1, Line 3, Col 28, Line 3, Col 29,
                                 "This expression was expected to have type\n    'string'    \nbut is a tuple of type\n    'Pair'    ")

    [<Fact>]
    let ``Struct tuple actual type says 'is a tuple of type'``() =
        FSharp """
let f () : string = struct(1, 2)
        """
        |> typecheck
        |> shouldFail
        |> withDiagnosticMessageMatches "but is a tuple of type"

    // https://github.com/dotnet/fsharp/issues/1107, 5132, 5475, 13014
    [<Theory>]
    [<InlineData("let foo a b = a + b\nlet c = foo 10\nlet d = c + 10", 1, "function type", true)>]
    [<InlineData("let foo a b = a + b\nlet c : int = foo 10", 1, "function type", true)>]
    [<InlineData("let minusOne x = x -1\nlet y = 2 + minusOne 3", 1, "function type", false)>]
    [<InlineData("let x = Seq.init (fun x -> Result.Ok x)", 2, "value of type 'int'", true)>]
    [<InlineData("let add a b = a + b\nlet multiply (a:int) (b:int) = a * b\nmultiply 5 add 5 10", 3, "'add'.*parentheses", true)>]
    [<InlineData("let f (a:int) = a\nf 1 2", 3, "parentheses", false)>]
    [<InlineData("let multiply (a:int) (b:int) = a * b\nlet k = 3\nmultiply 5 k 5 10", 3, "parentheses", false)>]
    [<InlineData("let apply (g: int -> int) = g 0\nlet incr x = x + 1\nlet r = apply incr 5", 3, "parentheses", false)>]
    [<InlineData("type C = static member Apply(g: System.Func<int, int>) = g.Invoke 0\nlet incr x = x + 1\nlet r = C.Apply incr 5", 3, "parentheses", false)>]
    [<InlineData("type C = static member Apply(g: System.Linq.Expressions.Expression<System.Func<int, int>>) = 0\nlet incr x = x + 1\nlet r = C.Apply incr 5", 3, "parentheses", false)>]
    [<InlineData("let apply (g: System.Func<int, int>) = g.Invoke 0\nlet incr x = x + 1\nlet r = apply incr 5", 3, "parentheses", false)>]
    [<InlineData("let f (list: int list) =\n    let l = List.length list\n    list[1 .. l -2]", 3, "argument is a negative number", true)>]
    [<InlineData("let argv = [| \"a\" |]\nlet n = argv.Length -1", 3, "argument is a negative number", true)>]
    [<InlineData("let xs = [1; 2]\nlet n = List.length xs -1", 3, "argument is a negative number", true)>]
    [<InlineData("let x = 3.0\nlet r = x -1.0", 3, "argument is a negative number", true)>]
    [<InlineData("let x = 3\nlet z = x -2e0", 3, "argument is a negative number", true)>]
    [<InlineData("let f (a:int) (b:int) = a + b\nlet r = f 1 abs -2", 3, "'abs'.*parentheses", true)>]
    [<InlineData("let l = 5\nlet x = 2\nlet r = l -x", 3, "'-x' is a unary negation", true)>]
    [<InlineData("let l = 5\nlet r = l (-2)", 3, "negat", false)>]
    [<InlineData("let y = -2\nlet r = 5 -y", 3, "'-y' is a unary negation", true)>]
    [<InlineData("let x = 5\nlet r = x 0xffffffff", 3, "negat", false)>]
    [<InlineData("let x = 5\nlet r = x 0b11111111y", 3, "negat", false)>]
    [<InlineData("let x = 5\nlet r = x 0x80y", 3, "negat", false)>]
    [<InlineData("let x = 5\nlet r = x 0x8000s", 3, "negat", false)>]
    [<InlineData("let x = 5\nlet r = x 0x80000000l", 3, "negat", false)>]
    [<InlineData("let x = 5\nlet r = x 0xD0000000", 3, "negat", false)>]
    [<InlineData("let g (x: int) = x\nlet fs = [ g ]\nlet a: int list = fs", 1, "function type", true)>]
    [<InlineData("let g (x: int) = x\nlet xs = [ 1; g ]", 1, "first element.*\\n.*function type", true)>]
    [<InlineData("let g (x: int) = x\nlet xs = [| 1; g |]", 1, "first element.*\\n.*function type", true)>]
    [<InlineData("let xs: int list = [ (fun x -> x) ]", 2, "value of type 'int'", true)>]
    [<InlineData("let g (x: int) = x\nlet xs: int[] = [| g |]", 1, "function type", true)>]
    [<InlineData("let xs: int list = []\nlet ys: (int -> int) list = xs", 1, "function type", false)>]
    [<InlineData("let g : (int -> int) -> int = List.length", 1, "function type", false)>]
    [<InlineData("let f (x: {| A: int |}) = 0\nlet g : {| A: int -> int |} -> int = f", 1, "function type", false)>]
    let ``Function application hints`` (source: string) (errorNumber: int) (hint: string) (hintExpected: bool) =
        FSharp source
        |> typecheck
        |> shouldFail
        |> withErrorCode errorNumber
        |> if hintExpected then withDiagnosticMessageMatches hint else withDiagnosticMessageDoesntMatch hint

    [<Fact>]
    let ``Function application hints - 5475 rewrite typechecks`` () =
        FSharp """
let add a b = a + b
let multiply (a:int) (b:int) = a * b
let r = multiply 5 (add 5 10)
        """
        |> typecheck
        |> shouldSucceed

