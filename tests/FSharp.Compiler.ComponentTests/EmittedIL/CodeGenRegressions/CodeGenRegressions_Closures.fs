// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace EmittedIL

open Xunit
open FSharp.Test
open FSharp.Test.Compiler
open FSharp.Test.Utilities

module CodeGenRegressions_Closures =

    let private getActualIL (result: CompilationResult) =
        match result with
        | CompilationResult.Success s ->
            match s.OutputPath with
            | Some p ->
                let (_, _, actualIL) = ILChecker.verifyILAndReturnActual [] p [ "// dummy" ]
                actualIL
            | None -> failwith "No output path"
        | _ -> failwith "Compilation failed"

    // https://github.com/dotnet/fsharp/issues/19068
    [<Fact>]
    let ``Issue_19068_StructObjectExprByrefField`` () =
        let source = """
module Test

type Class(test : obj) = class end

[<Struct>]
type Struct(test : obj) =
    member _.Test() = {
        new Class(test) with
        member _.ToString() = ""
    }

let run() =
    let s = Struct("hello")
    s.Test() |> ignore
    printfn "Success"

run()
"""
        FSharp source
        |> asExe
        |> ignoreWarnings
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    let private issue21081Prelude =
        """
module Test

type KeepInt(n: int) =
    abstract M: unit -> int
    default _.M() = n

type KeepInt2(a: int, b: int) =
    inherit KeepInt(a * 10 + b)

type Keep<'T>(v: 'T) =
    member _.V = v

let arr = [| 9103 |]
let mutable trace = ""
let log s = trace <- trace + s
"""

    let issue21081RuntimeCases: obj[] seq =
        [
            """let f (x: byref<int>) = ({ new KeepInt(x) with member _.ToString() = "" }).M()
printfn "r=%d" (f &arr.[0])""",
            "r=9103"

            """let f (x: inref<int>) = ({ new KeepInt(x) with member _.ToString() = "" }).M()
printfn "r=%d" (f &arr.[0])""",
            "r=9103"

            """let f () =
    let r = &arr.[0]
    ({ new KeepInt(r + 0) with member _.ToString() = "" }).M()
printfn "r=%d" (f ())""",
            "r=9103"

            """let f (x: byref<int>) = ({ new KeepInt((x <- 5; 1)) with member _.ToString() = "" }).M()
let mutable p = 0
let m = f &p
printfn "r=%d p=%d" m p""",
            "r=1 p=5"

            """let f (x: byref<int>) = ({ new KeepInt2((log "a"; x), (log "b"; x + 1)) with member _.ToString() = "" }).M()
let m = f &arr.[0]
printfn "r=%d trace=%s" m trace""",
            "r=100134 trace=ab"

            """let f (x: byref<int>) = ({ new KeepInt2(b = (log "b"; x), a = (log "a"; x + 1)) with member _.ToString() = "" }).M()
let m = f &arr.[0]
printfn "r=%d trace=%s" m trace""",
            "r=100143 trace=ab"

            """type KeepOpt(a: int, ?b: int) =
    inherit KeepInt(a + defaultArg b 0)
let f (x: byref<int>) = ({ new KeepOpt(x) with member _.ToString() = "" }).M()
printfn "r=%d" (f &arr.[0])""",
            "r=9103"

            """let f (x: byref<int>) = ({ new System.Collections.Generic.List<int>(x) with member _.ToString() = "" }).Capacity
printfn "r=%d" (f &arr.[0])""",
            "r=9103"
#if NETCOREAPP
            """type KeepS =
    val N: int
    new(a: int, s: System.Span<int>, b: int) = { N = a + s.Length + b }
let f (x: byref<int>) = ({ new KeepS((log "a"; x), System.Span<int>((log "s"; arr)), (log "b"; x)) with member _.ToString() = "" }).N
let m = f &arr.[0]
printfn "r=%d trace=%s" m trace""",
            "r=18207 trace=asb"
            """let f (s: System.Span<int>) = ({ new KeepInt(s.Length + s.[0]) with member _.ToString() = "" }).M()
printfn "r=%d" (f (System.Span<int>(arr)))""",
            "r=9104"

            """type KeepS =
    val N: int
    new(a: int, s: System.Span<int>, b: int) = { N = a + s.Length + b }
let f (x: byref<int>) = ({ new KeepS(x, (let mutable s = System.Span<int>(arr) in s <- s.Slice(0); s), x) with member _.ToString() = "" }).N
printfn "r=%d" (f &arr.[0])""",
            "r=18207"

            """type KeepS =
    val N: int
    new(a: int, s: System.Span<int>, b: int) = { N = a + s.Length + b }
let f (x: byref<int>) = ({ new KeepS(0, System.Span<int>(arr, 0, -1), (x <- 5; 0)) with member _.ToString() = "" }).N
let mutable p = 0
try f &p |> ignore with :? System.ArgumentOutOfRangeException -> printfn "threw p=%d" p""",
            "threw p=0"

            """type KeepS =
    val L: int
    new(s: System.Span<int>) = { L = s.Length }
let f (s: System.Span<int>) = ({ new KeepS(s) with member _.ToString() = "" }).L
printfn "r=%d" (f (System.Span<int>(arr)))""",
            "r=1"
#endif

            """type Incr =
    val V: int
    new(r: byref<int>) = { V = (r <- r + 1; r) }
let f (x: byref<int>) = ({ new Incr(&x) with member _.ToString() = "" }).V
let mutable p = 41
let v = f &p
printfn "r=%d p=%d" v p""",
            "r=42 p=42"

            """let getRef (a: int[]) : byref<int> = &a.[0]
let writeByref (p: byref<int>) (v: int) = (let old = p in p <- v; old)
let pipe (a: int[]) = 1 |> writeByref &(getRef a)
let g (a: int[]) : byref<int> =
    let rec helper x = x
    &(getRef a)
let a = [| 3 |]
let old = pipe a
printfn "old=%d a=%d g=%d" old a.[0] (g arr)""",
            "old=3 a=1 g=9103"

            """let f (x: byref<int>) =
    let o =
        { new Keep<int>(x) with
            member _.ToString() = ""
          interface System.IDisposable with
            member _.Dispose() = () }
    o.V
printfn "r=%d" (f &arr.[0])""",
            "r=9103"

            """type Class(test: obj) =
    member _.T = test
[<Struct>]
type S(test: obj) =
    member _.Test() = { new Class(test) with member _.ToString() = "" }
printfn "r=%O" (S("hello").Test().T)""",
            "r=hello"

            """let f () =
    let mutable n = 1
    let r = &n
    ({ new KeepInt((r <- 2; n)) with member _.ToString() = "" }).M() * 10 + n
printfn "r=%d" (f ())""",
            "r=22"

            """type KeepQ(q: FSharp.Quotations.Expr<int>, n: int) =
    member _.V =
        match q with
        | FSharp.Quotations.Patterns.ValueWithName(v, _, _)
        | FSharp.Quotations.Patterns.Value(v, _) -> unbox<int> v * 100 + n
        | _ -> -1
type KeepQ2(n: int, q: FSharp.Quotations.Expr<int>) =
    inherit KeepQ(q, n)
let f () =
    let mutable n = 3
    let r = &n
    let a = ({ new KeepQ(<@ n @>, (r <- 20; n)) with member _.ToString() = "" }).V
    let b = ({ new KeepQ2((n <- 7; n), <@ n @>) with member _.ToString() = "" }).V
    a, b, n
printfn "r=%A" (f ())""",
            "r=(320, 707, 7)"

            """let f (c: bool) =
    let a, b = if c then 1, 2 else 3, 4
    let o = { new KeepInt([ 1 ] |> List.map (fun i -> i + a + b) |> List.head) with member _.ToString() = "" }
    let o2 = { new KeepInt({ new KeepInt(a * 10 + b) with member _.ToString() = "" }.M()) with member _.ToString() = "" }
    o.M(), o2.M()
printfn "r=%A %A" (f true) (f false)""",
            "r=(4, 12) (8, 34)"
#if NETCOREAPP
            """let f () =
    let mutable s = System.Span<int>([| 1; 2; 3 |])
    let n = ({ new KeepInt((s <- s.Slice(1); s.Length)) with member _.ToString() = "" }).M()
    n * 10 + s.Length
printfn "r=%d" (f ())""",
            "r=22"

            """let slice (p: byref<System.Span<int>>) = p <- p.Slice(1); p.Length
let f () =
    let mutable s = System.Span<int>([| 1; 2; 3 |])
    let n = ({ new KeepInt(slice &s) with member _.ToString() = "" }).M()
    n * 10 + s.Length
printfn "r=%d" (f ())""",
            "r=22"

            """[<Struct; System.Runtime.CompilerServices.IsByRefLike>]
type RS(v: int) =
    member _.Value = v
    member this.Make() = let t = this in { new KeepInt(t.Value) with member _.ToString() = "" }
printfn "r=%d" (RS(7).Make().M())""",
            "r=7"
#endif

            """type C() =
    let mutable n = 1
    member _.Make() = { new KeepInt((n <- 2; n)) with member _.M() = n * 10 }
printfn "r=%d" (C().Make().M())""",
            "r=20"

            """let f () =
    let mutable n = 1
    let o = { new KeepInt((n <- 2; n)) with member _.M() = n * 10 }
    o.M()
printfn "r=%d" (f ())""",
            "r=20"
        ]
        |> Seq.collect (fun (body, expected) ->
            [
                for optimize in [ false; true ] do
                    for realsig in [ false; true ] do
                        [| box body; box expected; box optimize; box realsig |]
            ])

    // https://github.com/dotnet/fsharp/issues/21081
    [<Theory; MemberData(nameof issue21081RuntimeCases)>]
    let ``Issue_21081_ObjectExprBaseCallUsesByref`` (body: string) (expected: string) (optimize: bool) (realsig: bool) =
        FSharp(issue21081Prelude + body)
        |> withOptimization optimize
        |> withRealInternalSignature realsig
        |> ignoreWarnings
        |> compileExeAndRun
        |> shouldSucceed
        |> withStdOutContains expected
        |> ignore

    [<Theory; InlineData(false); InlineData(true)>]
    let ``Issue_21081_ObjectExprBaseCallKeepsProtectedAccess`` (optimize: bool) =
        let csLib =
            CSharp """public class B { protected static int P = 7; public int N; public B(int a, int b) { N = a + b; } }"""
            |> withName "CsLib"

        FSharp """
module Test
let f (x: byref<int>) = ({ new B(B.P, x) with member _.ToString() = "" }).N
let arr = [| 30 |]
printfn "r=%d" (f &arr.[0])
"""
        |> withReferences [ csLib ]
        |> withOptimization optimize
        |> compileExeAndRun
        |> shouldSucceed
        |> withStdOutContains "r=37"
        |> ignore

    [<Theory>]
    [<InlineData(false, "(n <- 7; n), <@ n @>", "r=(707, 7)")>]
    [<InlineData(true, "(n <- 7; n), <@ n @>", "r=(707, 7)")>]
    [<InlineData(false, "(r <- 7; 0), <@ %(id <@ n @>) @>", "r=(700, 7)")>]
    [<InlineData(true, "(r <- 7; 0), <@ %(id <@ n @>) @>", "r=(700, 7)")>]
    let ``Issue_21081_ImportedInlineObjectExprQuotesMutable`` (optimize: bool) (args: string) (expected: string) =
        let fsLib =
            FSharp $"""
module Lib
type KeepQ(n: int, q: FSharp.Quotations.Expr<int>) =
    member _.V =
        match q with
        | FSharp.Quotations.Patterns.ValueWithName(v, _, _)
        | FSharp.Quotations.Patterns.Value(v, _) -> unbox<int> v * 100 + n
        | _ -> -1
let inline f () =
    let mutable n = 3
    let r = &n
    let v = ({{ new KeepQ({args}) with member _.ToString() = "" }}).V
    v, n
"""
            |> withName "FsLib"

        FSharp """
module Test
let g () = Lib.f ()
printfn "r=%A" (g ())
"""
        |> withReferences [ fsLib ]
        |> withOptimization optimize
        |> compileExeAndRun
        |> shouldSucceed
        |> withStdOutContains expected
        |> ignore

    [<Fact>]
    let ``Issue_21081_ObjectExprWithoutByrefKeepsBaseCallInClosureCtor`` () =
        FSharp(issue21081Prelude + """let f (n: int) = { new KeepInt(n + 1) with member _.ToString() = "" }""")
        |> asLibrary
        |> compile
        |> shouldSucceed
        |> verifyIL
            [
                """
    .field public int32 n
    .method public specialname rtspecialname instance void  .ctor(int32 n) cil managed
    {
      
      .maxstack  8
      IL_0000:  ldarg.0
      IL_0001:  ldarg.1
      IL_0002:  stfld      int32 Test/f@17::n
      IL_0007:  ldarg.0
      IL_0008:  ldarg.0
      IL_0009:  ldfld      int32 Test/f@17::n
      IL_000e:  ldc.i4.1
      IL_000f:  add
      IL_0010:  callvirt   instance void Test/KeepInt::.ctor(int32)
      IL_0015:  ldarg.0
      IL_0016:  pop
      IL_0017:  ret
    }"""
            ]

    // https://github.com/dotnet/fsharp/issues/19068 — sequence expression path
    [<Fact>]
    let ``Issue_19068_StructSeqExprByrefCapture`` () =
        let source = """
module Test

[<Struct>]
type StructSeq(items: obj[]) =
    member _.GetItems() =
        let arr = items
        seq {
            for item in arr do
                yield item
        }

let s = StructSeq([| box 1; box "hello"; box 3.14 |])
let result = s.GetItems() |> Seq.toArray
if result.Length <> 3 then failwithf "Expected 3 items, got %d" result.Length
if result.[0] :?> int <> 1 then failwith "First item wrong"
if result.[1] :?> string <> "hello" then failwith "Second item wrong"
printfn "Sequence expression test passed"
"""
        FSharp source
        |> asExe
        |> ignoreWarnings
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/19068 — delegate expression path
    [<FSharp.Test.FactForNETCOREAPP>]
    let ``Issue_19068_StructDelegateByrefCapture`` () =
        let source = """
module Test

[<Struct>]
type StructDelegate(value: obj) =
    member _.CreateAction() =
        let v = value
        System.Action(fun () -> printfn "Value: %A" v)

let s = StructDelegate(box 42)
let action = s.CreateAction()
action.Invoke()
printfn "Delegate expression test passed"
"""
        FSharp source
        |> asExe
        |> ignoreWarnings
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/19068 — closure/lambda path
    [<Fact>]
    let ``Issue_19068_StructClosureByrefCapture`` () =
        let source = """
module Test

[<Struct>]
type StructClosure(value: obj) =
    member _.GetValue() =
        let v = value
        let f = fun () -> v
        f()

let s = StructClosure(box "test")
let result = s.GetValue()
if result :?> string <> "test" then failwithf "Expected 'test', got '%A'" result
printfn "Closure capture test passed"
"""
        FSharp source
        |> asExe
        |> ignoreWarnings
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/17692
    [<Fact>]
    let ``Issue_17692_MutualRecursionDuplicateParamName`` () =
        let source = """
module Test

let rec caller x = callee (x - 1)
and callee y = if y > 0 then caller y else 0

let rec f1 a = f2 (a - 1) + f3 (a - 2)
and f2 b = if b > 0 then f1 b else 1
and f3 c = if c > 0 then f2 c else 2

let result1 = caller 5
let result2 = f1 5
printfn "Results: %d %d" result1 result2
"""
        // Verify compilation and runtime
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/17692
    // Verify IL closure constructors have unique parameter names
    [<Fact>]
    let ``Issue_17692_MutualRecursionNoDuplicateCtorParams`` () =
        let source = """
module Test

let rec caller x = callee (x - 1)
and callee y = if y > 0 then caller y else 0
"""
        let result =
            FSharp source
            |> asLibrary
            |> withOptimize
            |> compile
            |> shouldSucceed

        let actualIL = getActualIL result

        // Find all .ctor methods and check for duplicate param names
        let ctorPattern = System.Text.RegularExpressions.Regex(@"\.method.*\.ctor\(([^)]*)\)")
        let paramPattern = System.Text.RegularExpressions.Regex(@"(\w+[\w@]*)\s+\w+")
        for m in ctorPattern.Matches(actualIL) do
            let paramStr = m.Groups.[1].Value
            let paramNames =
                [ for p in paramPattern.Matches(paramStr) -> p.Groups.[1].Value ]
                |> List.filter (fun n -> n <> "class" && n <> "int32" && n <> "object" && n <> "string" && n <> "valuetype" && n <> "void" && n <> "bool")
            let distinct = paramNames |> List.distinct
            if paramNames.Length <> distinct.Length then
                failwithf "Duplicate param names in .ctor: %A (from: %s)" paramNames paramStr

    // let-rec lambda reordering: ensures closures are allocated before non-lambda bindings
    [<Fact>]
    let ``LetRec_MutRecInitOrder`` () =
        let source = """
module MutRecInitTest

type Node = { Next: Node; Prev: Node; Value: int }

let rec zero = { Next = zero; Prev = zero; Value = 0 }

let rec one = { Next = two; Prev = two; Value = 1 }
and two = { Next = one; Prev = one; Value = 2 }

[<EntryPoint>]
let main _ =
    let zeroOk = obj.ReferenceEquals(zero.Next, zero) && obj.ReferenceEquals(zero.Prev, zero)
    let oneNextOk = obj.ReferenceEquals(one.Next, two)
    let onePrevOk = obj.ReferenceEquals(one.Prev, two)
    let twoNextOk = obj.ReferenceEquals(two.Next, one)
    let twoPrevOk = obj.ReferenceEquals(two.Prev, one)
    
    if zeroOk && oneNextOk && onePrevOk && twoNextOk && twoPrevOk then
        0
    else
        failwith (sprintf "Mutual recursion initialization failed: zero=%b one.Next=%b one.Prev=%b two.Next=%b two.Prev=%b" 
                         zeroOk oneNextOk onePrevOk twoNextOk twoPrevOk)
"""
        FSharp source
        |> asExe
        |> compileAndRun
        |> shouldSucceed
        |> ignore

    // let-rec lambda reordering: ensures closures are allocated before non-lambda bindings
    [<Fact>]
    let ``LetRec_LetRecNonLambdaOrderPreserved`` () =
        let source = """
module Test

#nowarn "40"
#nowarn "22"

[<NoComparison; NoEquality>]
type Node = { Value: int; GetLabel: unit -> string }

let mutable log = []

let test () =
    let rec a = (log <- "a" :: log; { Value = 1; GetLabel = labelA })
    and b = (log <- "b" :: log; { Value = 2; GetLabel = labelB })
    and labelA () = sprintf "A(%d)" a.Value
    and labelB () = sprintf "B(%d)" b.Value
    
    // Non-lambda bindings 'a' and 'b' should keep their relative order
    // (both come after lambdas labelA, labelB in the reordered list)
    let reversedLog = log |> List.rev
    if reversedLog <> ["a"; "b"] then 
        failwithf "Expected non-lambda order [a; b], got %A" reversedLog
    if a.GetLabel() <> "A(1)" then failwithf "a.GetLabel() = %s" (a.GetLabel())
    if b.GetLabel() <> "B(2)" then failwithf "b.GetLabel() = %s" (b.GetLabel())
    printfn "Order preserved correctly"

[<EntryPoint>]
let main _ = test(); 0
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // let-rec lambda reordering: ensures closures are allocated before non-lambda bindings
    [<Fact>]
    let ``LetRec_LetRecLambdaDependsOnLambda`` () =
        let source = """
module Test

let test () =
    let rec f x = g (x - 1)
    and g x = if x <= 0 then 0 else f x
    
    let result = f 5
    if result <> 0 then failwithf "Expected 0, got %d" result
    printfn "Lambda-to-lambda: %d" result

[<EntryPoint>]
let main _ = test(); 0
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // let-rec lambda reordering: ensures closures are allocated before non-lambda bindings
    [<Fact>]
    let ``LetRec_DeepMixedMutualRecursion`` () =
        let source = """
module Test

[<NoComparison; NoEquality>]
type Tree = { Label: string; Children: unit -> Tree list }

let test () =
    let rec root = { Label = "root"; Children = rootChildren }
    and child1 = { Label = "child1"; Children = child1Children }
    and child2 = { Label = "child2"; Children = fun () -> [root] }
    and rootChildren () = [child1; child2]
    and child1Children () = [child2]
    
    if root.Label <> "root" then failwith "root label"
    let kids = root.Children()
    if kids.Length <> 2 then failwithf "Expected 2 children, got %d" kids.Length
    if kids.[0].Label <> "child1" then failwith "child1 label"
    if kids.[1].Label <> "child2" then failwith "child2 label"
    
    let grandkids = kids.[0].Children()
    if grandkids.Length <> 1 then failwithf "Expected 1 grandchild, got %d" grandkids.Length
    if grandkids.[0].Label <> "child2" then failwith "grandchild label"
    
    let backRef = kids.[1].Children()
    if not (obj.ReferenceEquals(backRef.[0], root)) then failwith "back reference to root"
    
    printfn "Deep mixed mutual recursion passed"

[<EntryPoint>]
let main _ = test(); 0
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // let-rec lambda reordering: ensures closures are allocated before non-lambda bindings
    // Tests letrec lambda reordering: lambdas must be allocated before non-lambda bindings
    // that reference them, to avoid null closure references in mutual recursion.
    [<Fact>]
    let ``LetRec_LetRecLambdaReordering`` () =
        let source = """
module Test

[<NoComparison; NoEquality>]
type Node = { Value: int; GetLabel: unit -> string }

let test () =
    let rec a = { Value = 1; GetLabel = labelA }
    and b = { Value = 2; GetLabel = labelB }
    and labelA () = sprintf "A(%d)->B(%d)" a.Value b.Value
    and labelB () = sprintf "B(%d)->A(%d)" b.Value a.Value
    
    if a.GetLabel() <> "A(1)->B(2)" then failwithf "Expected A(1)->B(2), got %s" (a.GetLabel())
    if b.GetLabel() <> "B(2)->A(1)" then failwithf "Expected B(2)->A(1), got %s" (b.GetLabel())
    printfn "SUCCESS"

[<EntryPoint>]
let main _ =
    test()
    0
"""
        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/3660
    [<Fact>]
    let ``Issue_3660_ArrayOfFunctionsInvocationCorrectness`` () =
        let source =
            """
module Test

let runAll (fArr: (int -> int) array) x =
    let mutable n = 0

    for i = 0 to fArr.Length - 1 do
        n <- n + fArr[i] x

    n

[<EntryPoint>]
let main _ =
    let fns = [| (fun x -> x + 1); (fun x -> x * 2); (fun x -> x - 3) |]
    let result = runAll fns 10
    if result <> (11 + 20 + 7) then failwithf "Expected 38, got %d" result
    printfn "SUCCESS"
    0
"""

        FSharp source
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> shouldSucceed
        |> ignore

    // https://github.com/dotnet/fsharp/issues/3660
    // Verify that indexed array function invocation does not emit closure classes
    [<Fact>]
    let ``Issue_3660_NoClosureClassForIndexedArrayInvocation`` () =
        let source =
            """
module Test

let runAll (fArr: (int -> int) array) x =
    let mutable n = 0

    for i = 0 to fArr.Length - 1 do
        n <- n + fArr[i] x

    n
"""

        FSharp source
        |> asLibrary
        |> withOptimize
        |> compile
        |> shouldSucceed
        |> verifyILNotPresent [
            "extends class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc"
        ]
        |> ignore

