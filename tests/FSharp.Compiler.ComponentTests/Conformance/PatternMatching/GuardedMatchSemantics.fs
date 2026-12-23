namespace Conformance.PatternMatching

open System.IO
open System.Reflection.Metadata
open Xunit
open FSharp.Test
open FSharp.Test.Compiler

module GuardedMatchSemantics =
    let private fixture name = Path.Combine(__SOURCE_DIRECTORY__, "GuardedMatchSemantics", name)
    let private template name replacements =
        (File.ReadAllText(fixture name), replacements)
        ||> List.fold (fun source (hole: string, value: string) -> source.Replace(hole, value))
        |> FSharp
    let private modes cases =
        [ for case in cases do
              for optimize in [false; true] -> [|box case; box optimize|] ]
    let private ilBodies result = result |> withPeReader (fun pe ->
        let md = pe.GetMetadataReader()
        [ for h in md.MethodDefinitions do
              let m = md.GetMethodDefinition h
              if m.RelativeVirtualAddress <> 0 then pe.GetMethodBody(m.RelativeVirtualAddress).GetILContent() ])
    let private ilSize result = ilBodies result |> List.sumBy (fun body -> body.Length)
    let private run optimize =
        withOptimization optimize >> withRealInternalSignature true >> compileExeAndRun >> shouldSucceed
    let private decision yes no = $"""
            match token, x, y with
            | 0, _, 1 -> {no}
            | (0 | 1), _, 0 when guard x -> {yes}
            | _ -> {no}"""
    let private header = """module Test
open System.Threading.Tasks
type Anchor = class end
let mutable calls = 0
let guard x = calls <- calls + 1; x >= 0
let check condition = if not condition then failwith "result"
"""
    let private program prefix yes no suffix = header + prefix + decision yes no + "\n" + suffix
    let private entry checks = "\n[<EntryPoint>]\nlet main _ =\n    " + checks + "\n    0"
    let executableCases =
        modes ["byref"; "rethrow"; "protected"; "tail"; "finally"; "task"; "int"; "argument"; "function"; "delegate"; "interface"; "tuple"; "applied"; "operand"
               "observations"; "total payload"; "partial payload"; "recursive self"; "recursive later"; "incomplete"; "struct this"]
    let tailCases = modes ["int"; "unit"; "non-tail action"]
    let sequenceCases = modes ["sequence"; "array"; "list"; "toArray"; "toList"; "yieldFrom"]
    let runtimeCases = modes ["body"; "await"; "callback"; "sequence"]
    let ctorCases = modes ["plain"; "paren"]

    let private scopeSource scope =
        let prefix, yes, no, suffix, checks =
            match scope with
            | "byref" ->
                "let run (data: int[]) token x y : byref<int> =", "&data[1]", "&data[0]", "",
                "let data = [|0; 0|]\n    (run data 1 0 0) <- 7\n    (run data 0 -1 0) <- 9\n    check (data = [|9; 7|])"
            | "rethrow" ->
                "let expected = System.Exception()\nlet run token x y : int =\n    try raise expected with _ ->",
                "reraise()", "reraise()", "",
                """for x in [0; -1] do
        try run 1 x 0 |> ignore; failwith "missing rethrow"
        with e when obj.ReferenceEquals(e, expected) -> ()"""
            | "protected" ->
                "type Holder() =\n    member this.Run(token, x, y) =", "this.MemberwiseClone() |> ignore; 1", "-1", "",
                "let h = Holder()\n    check (h.Run(1, 0, 0) = 1 && h.Run(0, -1, 0) = -1)"
            | "tail" ->
                "let run token x y =\n    let rec loop n result =\n        if n = 0 then result else",
                "loop (n - 1) 1", "loop (n - 1) -1", "    loop 100000 0",
                "check (run 1 0 0 = 1 && run 0 -1 0 = -1)"
            | "finally" ->
                "#nowarn \"9\"\nopen FSharp.NativeInterop\nlet mutable result = 0\nlet run token x y =\n    try result <- 0\n    finally\n        let helper () =",
                "(let p = NativePtr.stackalloc<int> 1 in NativePtr.set p 0 1; result <- NativePtr.get p 0)",
                "result <- -1", "        helper ()",
                "run 1 0 0\n    check (result = 1)\n    run 0 -1 0\n    check (result = -1)"
            | _ ->
                "let run token x y = task {\n    do! Task.Yield()\n    return (", "1", "-1", "    ) }",
                "check ((run 1 0 0).Result = 1 && (run 0 -1 0).Result = -1)"
        FSharp (program prefix yes no (suffix + entry checks))
        |> (if scope = "tail" then withOptions ["--tailcalls-"] else id)

    [<Theory; MemberData(nameof tailCases)>]
    let ``Issue 20632 - joins retain TailCall diagnostics`` kind optimize =
        let finish = if kind = "unit" then "()" else "0"
        let action = (if kind = "non-tail action" then "1 + " else "") + "run (n - 1) token x y"
        FSharp (program $"[<TailCall>]\nlet rec run n token x y =\n    if n = 0 then {finish} else (" action finish ")")
        |> asLibrary |> withLangVersion80 |> withOptimization optimize |> compile
        |> (if kind = "non-tail action" then shouldFail >> withWarningCode 3569 else shouldSucceed)
        |> ignore

    let private resultSource kind =
        let declarations, yes, no, wrap, observe, expected =
            match kind with
            | "function" -> "", "(fun n -> acc <- acc + calls; n + acc)", "(fun n -> n - 1)", "",
                            "calls <- calls + 100\n    result 10 |> ignore\n    result 10", "if accepted then 212 else 9"
            | "delegate" -> "type D = delegate of unit -> int\n", "D(fun () -> calls)", "D(fun () -> -1)", "",
                            "result", "if accepted then 1 else -1"
            | "applied" -> "", "(fun n -> n + calls)", "(fun n -> n - 1)", "", "result", "if accepted then 43 else 41"
            | "interface" -> "type I = abstract Value: int\n", "{ new I with member _.Value = calls }",
                             "{ new I with member _.Value = -1 }", "", "result.Value", "if accepted then 1 else -1"
            | "tuple" -> "", "(calls, true)", "(-1, false)", "", "result", "if accepted then (1, true) else (-1, false)"
            | _ -> "", "calls", "-1", (if kind = "argument" then "id " elif kind = "operand" then "token * 0 + " else ""), "result", "if accepted then 1 else -1"
        let locals = if kind = "function" then "    let mutable acc = 0\n" else ""
        let apply = if kind = "delegate" then ".Invoke()" elif kind = "applied" then " 42" else ""
        let checks = $"""for token in [0; 1; 2] do
        for x, y in [0, 0; -1, 0; 0, 1] do
            calls <- 0
            let accepted = token < 2 && x >= 0 && y = 0
            check (run token x y = ({expected}))
            check (calls = (if token < 2 && y = 0 then 1 else 0) + {if kind = "function" then "100" else "0"})"""
        FSharp (program (declarations + $"let run token x y =\n{locals}    let result =\n        {wrap}(") yes no
                    ($"        ){apply}\n    {observe}" + entry checks))

    [<Theory; MemberData(nameof executableCases)>]
    let ``Issue 20632 - shared decisions preserve semantics`` kind optimize =
        let source =
            match kind with
            | "observations" -> template "Observations.fs" []
            | "total payload" | "partial payload" ->
                template "PayloadOrder.fs" [
                    "{{PATTERN}}", (if kind = "partial payload" then "Read 0 (Observe values)" else "Observe values")
                    "{{PARTIAL}}", (if kind = "partial payload" then "true" else "false") ]
                |> withOptions ["--nowarn:75"; "--extraoptimizationloops:1"; "--parallelcompilation+"]
            | "recursive self" | "recursive later" ->
                template "RecursiveBindings.fs" [
                    "{{USE}}", (if kind = "recursive self" then "(id (fun () -> first)) ()" else "later")
                    "{{EXPECTED}}", (if kind = "recursive self" then "-1" else "(if token = 0 then 1 else 2)") ]
                |> withLangVersionPreview
            | "incomplete" ->
                FSharp ("""module Test
let run input =
    match input with
    | None, (0 | 1) when false -> -1
    | Some v, 0 when v < 0 -> 0
    | Some v, _ when v = 0 -> v
    | Some _, _ -> 99"""
                    + entry """if run (Some 0, 2) <> 0 || run (Some 42, 0) <> 99 then failwith "join result"
    try run (None, 2) |> ignore; failwith "missing match failure"
    with :? MatchFailureException -> ()""")
                |> withNoWarn 25
            | "struct this" ->
                FSharp ("""module Test
let fail () = false
[<Struct>]
type S =
    | S of tag: int * a: int * b: int
    member s.Run flag =
        match s with
        | S(0, 0, _) when fail () -> 1
        | S(0, 1, _) when fail () -> 2
        | S(0, _, _) when flag -> 10
        | S(0, _, _) -> 20
        | S(_, _, 99) -> 30
        | S _ -> 40"""
                    + entry """if (S(0, 0, 99).Run true, S(1, 0, 99).Run false, S(0, 0, 99).Run false) <> (10, 30, 20) then failwith "result" """)
                |> withNoWarn 52
            | "byref" | "rethrow" | "protected" | "tail" | "task" | "finally" -> scopeSource kind
            | _ -> resultSource kind
        let result = source |> run optimize
        if kind = "operand" then result |> verifyPEFileWithSystemDlls |> shouldSucceed |> ignore
        if kind = "int" && optimize then
            let size = ilSize result
            Assert.True(size < 1500, $"tuple3 IL: {size}")
            Assert.False(ilBodies result |> List.exists (Seq.pairwise >> Seq.contains (0x14uy, 0x26uy)), "ldnull; pop")

    [<TheoryForNETCOREAPP; MemberData(nameof runtimeCases)>]
    let ``Issue 20632 - runtime async construction and rejection`` kind optimize =
        let declaration, wrap, yes, no =
            match kind with
            | "body" -> "", "__runtimeAsyncReturn", "AsyncHelpers.Await ready; calls", "-1"
            | "await" ->
                "let inline wrap (f: int -> Task<int>) = __runtimeAsyncReturn (AsyncHelpers.Await (f 10))\n",
                "wrap", "(fun _ -> Task.FromResult calls)", "(fun _ -> AsyncHelpers.Await ready; Task.FromResult -1)"
            | "callback" ->
                "let inline wrap ([<InlineIfLambda>] f: int -> int) = __runtimeAsyncReturn (f 10)\n",
                "wrap", "(fun _ -> calls)", "(fun _ -> AsyncHelpers.Await ready; -1)"
            | _ -> "", "__runtimeAsyncSequence", "(fun () -> seq { yield calls })", "(fun () -> Seq.empty)"
        let checks = """let ready = TaskCompletionSource<unit>()
    let work = run ready.Task 1 0 0
    {{SUSPENSION}}
    ready.SetResult(())
    check (work.GetAwaiter().GetResult() = 1)
    check ((run Task.CompletedTask 0 -1 0).GetAwaiter().GetResult() = -1)"""
        let suspension = if kind = "body" then "check (not work.IsCompleted)" else "()"
        let suffix = ")" + (if kind = "sequence" then "" else entry (checks.Replace("{{SUSPENSION}}", suspension)))
        let source =
            program ("open System.Runtime.CompilerServices\nopen Microsoft.FSharp.Core.CompilerServices.StateMachineHelpers\n"
                     + declaration + $"let run (ready: Task) token x y = {wrap}(") yes no
                suffix
            |> FSharp |> withLangVersionPreview |> withFSharpCoreShippedNet
        if kind = "sequence" then source |> withOptimization optimize |> asLibrary |> compile |> shouldFail |> withErrorCode 3922 |> ignore
        else source |> run optimize |> ignore

    [<TheoryForNETCOREAPP; MemberData(nameof sequenceCases)>]
    let ``Issue 20632 - collections retain continuations`` kind optimize =
        let opening, closing =
            match kind with
            | "array" -> "[|", "|]"
            | "list" -> "[", "]"
            | "toArray" -> "seq {", "} |> Seq.toArray"
            | "toList" -> "seq {", "} |> Seq.toList"
            | _ -> "seq {", "}"
        template "SequenceResults.fs" [
            "{{OPEN}}", opening; "{{CLOSE}}", closing
            "{{PREFIX}}", (if kind = "yieldFrom" then "yield!" else "")
            "{{EMPTY}}", (if kind = "yieldFrom" then "Seq.empty" else "()")
            "{{SUCCESS}}", (if kind = "yieldFrom" then "Seq.singleton value" else "yield value")
            "{{ALLOCATION}}", (if kind = "sequence" || kind = "yieldFrom" then "true" else "false") ]
        |> run optimize |> ignore

    [<Theory; InlineData("guard"); InlineData("action")>]
    let ``Issue 20632 - recursive initialization remains strict`` site =
        FSharp (program "let run token x y =\n    let rec value ="
                    (if site = "action" then "value + 1" else "0") "0" "    value"
                |> fun s -> if site = "guard" then s.Replace("guard x", "value = 42") else s)
        |> withLangVersionPreview |> typecheck |> shouldFail |> withErrorCode 31 |> ignore

    [<Theory; MemberData(nameof ctorCases)>]
    let ``Issue 20632 - explicit constructors remain valid`` kind optimize =
        let opening, closing = if kind = "paren" then " ((", "            ))" else "", ""
        program ("type C(v: int) =\n    member _.V = v\n    new(token: int, x: int, y: int) =" + opening) "C(1)" "C(-1)"
            (closing + entry "check (C(1, 0, 0).V = 1 && C(0, 0, 1).V = -1 && C(1, -1, 0).V = -1)")
        |> FSharp |> run optimize |> ignore

    [<TheoryForNETCOREAPP; InlineData(false); InlineData(true)>]
    let ``Issue 20632 - destructuring bindings remain linear`` optimize =
        FSharp ("""module Test
open Microsoft.FSharp.Core.CompilerServices.StateMachineHelpers
let (|P|_|) x = if x >= 0 then Some (x + 10) else None
let ((0 | 1), P a, P b) = (0, 2, 3)
type C(i: int) =
    let ((0 | 1), P c, P d) = (i, 2, 3)
    member _.R = c + d
let s input =
    __runtimeAsyncSequence (fun () -> seq {
        let (((0 | 1), P e, P f) | (_, e, f)) = input
        yield e + f })"""
            + entry "if a + b <> 25 || C(1).R <> 25 then failwith \"result\"")
        |> withLangVersionPreview |> withFSharpCoreShippedNet |> withNoWarn 25 |> run optimize |> ignore

    [<Fact>]
    let ``Issue 20632 - sequence results keep linear size`` () =
        let rows = [for i in 0..15 -> $"        | ({i} | {i + 16}) when p -> Seq.singleton {i}"] |> String.concat "\n"
        FSharp $"module Test\nlet f tag p =\n    Seq.delay (fun () ->\n        match tag with\n{rows}\n        | _ -> Seq.empty) |> Seq.toArray"
        |> asLibrary |> withOptimize |> compile |> shouldSucceed
        |> fun result -> Assert.True(ilSize result < 4000, $"IL: {ilSize result}")

    [<FactForNETCOREAPP>]
    let ``Issue 20632 - delayed sequences lower shared states`` () =
        FSharp (header + """let s input p =
    Seq.delay (fun () ->
        match input with
        | 0, _, 1 -> Seq.empty
        | (0 | 1), e, f when p -> Seq.singleton (e + f)
        | _, e, f -> Seq.singleton (e - f))
    |> Seq.toArray"""
            + entry """check (s (0, 5, 7) true = [|12|] && s (2, 5, 7) true = [|-2|])
    let consume () = for i in 0 .. 9999 do s (i % 3, 5, 7) true |> ignore
    consume ()
    let before = System.GC.GetAllocatedBytesForCurrentThread()
    consume ()
    check (System.GC.GetAllocatedBytesForCurrentThread() - before < 1_000_000L)""")
        |> run true |> ignore

    [<TheoryForNETCOREAPP; InlineData("direct"); InlineData("delay"); InlineData("builder"); InlineData("unsolved")>]
    let ``Issue 20632 - runtime async sequence recipes lower shared states`` form =
        let opening, empty, one, closing =
            match form with
            | "delay" -> "Seq.delay (fun () ->", "Seq.empty", "Seq.singleton", ")"
            | "builder" -> "recipe {", "()", "yield", "}"
            | "unsolved" -> "", "one 0", "one", ""
            | _ -> "", "Seq.empty", "Seq.singleton", ""
        let head, tail = if form = "unsolved" then "(fun one ->\n        ", "\n        |> start) Seq.singleton" else "__runtimeAsyncSequence ", ""
        FSharp $"""module Test
open Microsoft.FSharp.Core.CompilerServices.StateMachineHelpers
type Recipe() =
    member inline _.Yield(v: 'T) : seq<'T> = Seq.singleton v
    member inline _.Zero() : seq<'T> = Seq.empty
let recipe = Recipe()
let inline start ([<InlineIfLambda>] recipe) = __runtimeAsyncSequence recipe
let s (input: int * int * int) (p: bool) =
    {head}(fun () ->
        {opening}
            match input with
            | 0, _, 1 -> {empty}
            | (0 | 1), e, f when p -> {one} (e + f)
            | _, e, f -> {one} (e - f)
        {closing}){tail}"""
        |> asLibrary |> withLangVersionPreview |> withFSharpCoreShippedNet |> compile |> shouldSucceed |> ignore

    [<TheoryForNETCOREAPP; InlineData(false); InlineData(true)>]
    let ``Issue 20632 - runtime async callbacks lower shared states once`` optimize =
        let rows = [for i in 0..7 -> $"        | (({i} | {i + 8}), _) when p {i} -> (fun z -> AsyncHelpers.Await ready; z + {i})"] |> String.concat "\n"
        FSharp ($"""module Test
open System.Threading.Tasks
open System.Runtime.CompilerServices
open Microsoft.FSharp.Core.CompilerServices.StateMachineHelpers
let inline wrap ([<InlineIfLambda>] f: int -> int) = __runtimeAsyncReturn (f 10)
let run (ready: Task) p x y =
    wrap (
        match x, y with
{rows}
        | _ -> (fun z -> z))"""
                + entry """let ready = TaskCompletionSource()
    let work = run ready.Task (fun i -> i = 3) 11 0
    if work.IsCompleted then failwith "suspension"
    ready.SetResult()
    if work.Result <> 13 || (run Task.CompletedTask (fun _ -> false) 3 0).Result <> 10 then failwith "result" """)
        |> withLangVersionPreview |> withFSharpCoreShippedNet |> run optimize |> ignore

    [<TheoryForNETCOREAPP; InlineData("after"); InlineData("other"); InlineData("lambda")>]
    let ``Issue 20632 - runtime async flow sees suspensions in joins`` spanUse =
        let await = "System.Runtime.CompilerServices.AsyncHelpers.Await ready"
        let firstArm, awaitArm, lastArm, result =
            match spanUse with
            | "other" -> "span[0]", await, "3", "n"
            | "lambda" -> "fun () -> Task.FromResult 1", $"fun () -> __runtimeAsyncReturn ({await})",
                          "fun () -> Task.FromResult 3", "span[0] + (if isNull (box n) then 0 else 1)"
            | _ -> "1", await, "3", "n + span[0]"
        FSharp $"""module Test
open System
open System.Threading.Tasks
open Microsoft.FSharp.Core.CompilerServices.StateMachineHelpers
let f tag p q (ready: Task<int>) =
    __runtimeAsyncSequence (fun () -> seq {{
        let span = ReadOnlySpan<int>([|42|])
        let n =
            match tag with
            | 0 when p -> {firstArm}
            | _ when q -> {awaitArm}
            | _ -> {lastArm}
        yield {result} }})"""
        |> asLibrary |> withLangVersionPreview |> withFSharpCoreShippedNet |> compile
        |> fun result -> if spanUse = "after" then result |> shouldFail |> withErrorCode 3919 |> ignore else shouldSucceed result |> ignore

    [<TheoryForNETCOREAPP; InlineData(false, false); InlineData(true, false); InlineData(false, true); InlineData(true, true)>]
    let ``Issue 20632 - shared guards may suspend`` optimize helper =
        let await = if helper then "awaitBool ready" else "AsyncHelpers.Await ready"
        FSharp $"""module Test
open System.Threading.Tasks
open System.Runtime.CompilerServices
open Microsoft.FSharp.Core.CompilerServices.StateMachineHelpers
let inline awaitBool (t: Task<bool>) = AsyncHelpers.Await t
let run (ready: Task<bool>) token a b c =
    __runtimeAsyncSequence (fun () -> seq {{
        let n =
            match token, a, b, c with
            | 0, 0, _, _ -> -1
            | (0, v, 0, _ | 1, _, 0, v) when (let x = v * 2 in {await} && x <> 7) -> v + 1
            | _ -> -2
        yield n }})"""
        |> asLibrary |> withLangVersionPreview |> withFSharpCoreShippedNet |> withOptimization optimize |> compile
        |> shouldSucceed |> ignore

    [<Fact>]
    let ``Issue 20632 - preserved matches keep their shape`` () =
        let rows indent rhs = [for i in 0..33 -> $"{indent}| {i} when p -> {rhs}"] |> String.concat "\n"
        let strictRows, tailRows = rows (String.replicate 13 " ") "0", rows "    " "0"
        FSharp $"""module Test
let f tag p q =
    let rec earlier = 41
    and result =
        1 + (match tag with
{strictRows}
             | _ when q -> earlier
             | _ -> 0)
    result
[<ReflectedDefinition; TailCall>]
let rec loop n tag p q =
    if n = 0 then 0 else
    match tag with
{tailRows}
    | _ when q -> loop (n - 1) tag p q
    | _ -> 0"""
        |> asLibrary |> withOptions ["--warnaserror+"] |> compile |> shouldSucceed |> ignore

    [<Fact>]
    let ``Issue 20632 - inline guards remain portable`` () =
        let library = FSharp (program "let inline run token x y =" "1" "-1" "") |> asLibrary |> withName "GuardedInline"
        FSharp ("module Consumer" + entry "Test.check (Test.run 1 0 0 = 1 && Test.run 0 -1 0 = -1)")
        |> withReferences [library] |> run true |> ignore

    let private quotationSources =
        let fn = "let run token x y ="
        let lam = "fun token x y ->"
        let reflected m = $"let q = Microsoft.FSharp.Quotations.Expr.TryGetReflectedDefinition({m}).Value"
        let runMethod = reflected """typeof<Anchor>.DeclaringType.GetMethod("run")"""
        let linq = "System.Linq.Expressions.Expression<System.Func<int, int, int, int>>"
        let sink extra = $"type Sink =\n    static member Capture(v: {linq}) = v\n{extra}let q = Sink.Capture({lam}"
        [ "quote", ($"let q = <@ {lam}", "@>", false)
          "argument", ("open Microsoft.FSharp.Quotations\ntype Sink =\n"
                       + $"    static member Capture([<ReflectedDefinition>] v: Expr<int -> int -> int -> int>) = v\nlet q = Sink.Capture({lam}", ")", false)
          "function", ("[<ReflectedDefinition>]\n" + fn, runMethod, false)
          "type", ("[<ReflectedDefinition>]\ntype Holder =\n    static member Run(token, x, y) =",
                   reflected """typeof<Holder>.GetMethod("Run")""", false)
          "module", ("[<ReflectedDefinition>]\nmodule Holder =\n    " + fn,
                     reflected """typeof<Anchor>.DeclaringType.GetNestedType("Holder").GetMethod("run")""", false)
          "LINQ", (sink "", ")", false)
          "overload", (sink "    static member Capture(v: string) = v\n", ")", false)
          "builder", ("open Microsoft.FSharp.Quotations\ntype Builder() =\n    member _.Return(v) = v\n    member _.Delay(f) = f()\n"
                      + "    member _.Quote(v: Expr<'T>) = v\n    member _.Run(v: Expr<'T>) = v\n"
                      + $"let q = (Builder() {{ return ({lam}", ") })", false)
          "top module", ("[<ReflectedDefinition>]\n" + fn, runMethod, true)
          "constructor", ("type Holder [<ReflectedDefinition>](token: int, x: int, y: int) =\n    let result =",
                          "    member _.Result = result\n" + reflected "typeof<Holder>.GetConstructors()[0]", false) ]

    let quotationOrigins = [ for origin, _ in quotationSources -> [|box origin|] ]

    [<Theory; MemberData(nameof quotationOrigins)>]
    let ``Issue 20632 - quotation shape remains unchanged`` origin =
        let _, (prefix, suffix, attributedModule) = quotationSources |> List.find (fst >> (=) origin)
        let source = program prefix "1" "-1" suffix
        FSharp (if attributedModule then "[<ReflectedDefinition>]\n" + source else source)
        |> withAdditionalSourceFile (SourceFromPath(fixture "VerifyQuotation.fs"))
        |> run true |> withStdOutContains "calls=2" |> ignore

    [<Fact>]
    let ``Issue 20632 - signature reflected definitions keep their shape`` () =
        Fsi "module Sample\nval guard: int -> bool\n[<ReflectedDefinition>]\nval run: int * int * int -> int"
        |> withFileName "Sample.fsi"
        |> withAdditionalSourceFile (FsSourceWithFileName "Sample.fs" """module Sample
let guard x = x > 0
let run (tag, a, b) =
    match tag, a, b with
    | (0, x, _) | (1, _, x) when guard x -> 1
    | _ -> 0""")
        |> withAdditionalSourceFile (FsSource ("module Main" + entry """let run = System.Reflection.Assembly.GetExecutingAssembly().GetType("Sample").GetMethod("run")
    if (string (Quotations.Expr.TryGetReflectedDefinition run).Value).Contains "Join" then failwith "shape" """))
        |> run true |> ignore

    [<Theory; InlineData(false); InlineData(true)>]
    let ``Issue 20632 - joins report the match line`` optimize =
        FSharp ("""module Test
let (|Boom|) (x: int) = if x = 999 then failwith "boom" else x
let guard (x: int) = x >= 0
let run token a b c =
    match token, a, b, c with
    | 0, 0, _, _ when guard c -> 1
    | 0, 1, _, _ when guard c -> 2
    | 0, _, 0, _ when guard c -> 3
    | 0, _, 1, _ when guard c -> 4
    | 1, 0, _, _ when guard c -> 5
    | 1, 1, _, _ when guard c -> 6
    | _, _, _, Boom 2 -> 7
    | _ -> 8"""
            + entry """try run 99 0 0 999 |> ignore with e ->
        if not (e.StackTrace.Split '\n' |> Array.exists (fun l -> l.Contains "Test.run" && l.TrimEnd().EndsWith ":line 5")) then
            failwith e.StackTrace""")
        |> withEmbeddedPdb |> run optimize |> ignore

    let private sequencePoints name result =
        result |> compile |> shouldSucceed |> withPeReader (fun pe ->
            let entry = pe.ReadDebugDirectory() |> Seq.find (fun e ->
                e.Type = System.Reflection.PortableExecutable.DebugDirectoryEntryType.EmbeddedPortablePdb)
            use provider = pe.ReadEmbeddedPortablePdbDebugDirectoryData entry
            let md = pe.GetMetadataReader()
            let method = md.MethodDefinitions |> Seq.find (fun h -> md.GetString(md.GetMethodDefinition(h).Name) = name)
            provider.GetMetadataReader().GetMethodDebugInformation(method.ToDebugInformationHandle()).GetSequencePoints()
            |> Seq.filter (fun p -> not p.IsHidden) |> List.ofSeq)

    [<Theory; InlineData(false); InlineData(true)>]
    let ``Issue 20632 - guards retain caller sequence points`` optimize =
        FSharp (program "let run token x y =" "1" "-1" "")
        |> asLibrary |> withOptimization optimize |> withEmbeddedPdb |> sequencePoints "run"
        |> fun points -> Assert.Contains(points, fun p -> p.StartLine = 10 && p.EndLine = 10 && p.StartColumn = 34 && p.EndColumn = 41)

    [<Theory; InlineData(false); InlineData(true)>]
    let ``Issue 20632 - shared arms keep one match line stop`` optimize =
        FSharp "module Test\nlet run p x =\n    match x with\n    | (1 | 2) when p -> 10\n    | _ -> 20"
        |> asLibrary |> withOptimization optimize |> withEmbeddedPdb |> sequencePoints "run"
        |> fun points -> Assert.Equal(1, points |> List.filter (fun p -> p.StartLine = 3) |> List.length)

    let mainParityCases = modes ["struct field"; "resumable"; "inline callback"; "last arm line"]

    [<Theory; MemberData(nameof mainParityCases)>]
    let ``Issue 20632 - matches compile as on main where joins cannot go`` kind optimize =
        let source, checks =
            match kind with
            | "struct field" ->
                "[<Struct>]\ntype S(seed: int) =\n    member _.Run(a, b) =\n        match a, b with\n        | Pos x, Pos y -> x + y\n        | Pos x, _ -> x\n        | _ -> seed",
                "check (S(5).Run(1, 2) = 3 && S(5).Run(1, -2) = 1 && S(5).Run(-1, 2) = 5)"
            | "resumable" ->
                "let run a b =\n    (match a, b with\n     | Pos x, Pos y -> task.Return(x + y)\n     | Pos x, _ -> task.Return(x)\n     | _ -> task.Return(-1))\n    |> task.Run",
                "check ((run 1 2).Result = 3 && (run 1 (-2)).Result = 1 && (run (-1) 2).Result = -1)"
            | "inline callback" ->
                "let inline twice ([<InlineIfLambda>] f: unit -> int) = f () + f ()\nlet run tag p q = twice (fun () -> match tag with | (0 | 1) when p -> 1 | 2 when q -> 3 | 3 -> 4 | _ -> 0)",
                "check (run 0 true true = 2 && run 2 true true = 6 && run 5 true true = 0)"
            | _ ->
                "let run a b =\n    match a, b with\n    | Pos x, Pos y -> x + y\n    | _ -> failwith \"bad\"",
                "try run (-1) 0 |> ignore with e -> if not (e.StackTrace.Contains \":line 7\") then failwith e.StackTrace"
        FSharp ("module Test\nlet check c = if not c then failwith \"result\"\nlet (|Pos|_|) x = if x > 0 then Some x else None\n" + source + entry checks)
        |> withOptions ["--warnon:3517"; "--warnaserror:3501,3517"] |> withNoWarn 52 |> withEmbeddedPdb |> run optimize |> ignore

    [<Fact>]
    let ``Issue 20632 - an unshareable rest keeps the size of main`` () =
        let rows = [ for i in 0..7 do for c in 1..3 -> "    | 0," + String.concat "," [ for j in 0..7 -> if j = i then string c else "_" ] + $" when g {i} -> {i}" ]
        FSharp ("module Test\nopen System\nlet g i = i < 0\nlet run (fb: ReadOnlySpan<int>) a x0 x1 x2 x3 x4 x5 x6 x7 =\n    match a,x0,x1,x2,x3,x4,x5,x6,x7 with\n"
                + String.concat "\n" rows + "\n    | 0,_,_,_,_,_,_,_,_ -> 99\n    | (1|2),_,_,_,_,_,_,_,_ when g 8 -> 8\n    | _ -> fb[0]")
        |> asLibrary |> withOptimize |> compile |> shouldSucceed
        |> fun result -> Assert.True(ilSize result < 30000, $"IL: {ilSize result}")

    [<Fact>]
    let ``Issue 20632 - local functions in explicit constructors keep promotion`` () =
        let disjuncts = [ for k in 1..32 -> $"            | (A p, E {k} _)" ] |> String.concat "\n"
        FSharp ("module Test\nlet (|A|_|) (x: int) = if x % 2 = 0 then Some(x / 2) else None\nlet (|E|_|) (n: int) (x: int) = if x = n then Some x else None\n"
                + "type C(v: int) =\n    member _.V = v\n    new(a: int, b: int) =\n        let f (a: int) (b: int) =\n            match a, b with\n"
                + disjuncts + "\n                when p > 1000 -> p\n            | _ -> -1\n        C(f a b)")
        |> asLibrary |> withOptimize |> compile |> shouldSucceed
        |> fun result -> Assert.True(ilSize result < 1_000_000, $"IL: {ilSize result}")

    [<Fact>]
    let ``Issue 20632 - clause groups keep an unshareable rest out of shared states`` () =
        let rows = [for i in 0..399 -> $"    | (:? System.ArgumentException | :? System.InvalidOperationException) when p && tag = {i} -> {i}"]
        FSharp ("module Test\nlet run p (tag: int) =\n    try tag with\n" + String.concat "\n" rows + "\n    | _ -> reraise ()")
        |> asLibrary |> withOptimize |> compile |> shouldSucceed
        |> fun result -> Assert.True(ilSize result < 30000, $"IL: {ilSize result}")

    [<Theory; InlineData(false, false); InlineData(true, false); InlineData(false, true); InlineData(true, true)>]
    let ``Issue 20632 - single clauses share states`` optimize partial =
        let tuple = List.replicate 10 "(1 | 2)" |> String.concat ", "
        let clause = if partial then $"({tuple}, P b, P c) -> a + b + c" else $"({tuple}) when guard a -> a"
        FSharp $"module Test\nlet guard x = x > 0\nlet (|P|_|) x = if x >= 0 then Some x else None\nlet run t a =\n    match t with\n    | {clause}"
        |> asLibrary |> withNoWarn 25 |> withOptimization optimize |> compile |> shouldSucceed
        |> fun result -> Assert.True(ilSize result < (if partial then 14000 else 8000), $"IL: {ilSize result}")

    [<Fact>]
    let ``Issue 20632 - shared targets report unused values once`` () =
        FSharp """module Test
let guard () = false
let run (tag: int) (a: int) (b: int) =
    match tag, a, b with
    | 0, _, 1 -> -1
    | (0 | 1), unusedVar, 0 when guard () -> 1
    | _, (alsoUnused & 2), _ -> 2
    | _ -> -1"""
        |> asLibrary |> withOptions ["--warnon:1182"] |> compile
        |> function
            | CompilationResult.Success r | CompilationResult.Failure r ->
                Assert.Equal(2, r.Diagnostics |> List.filter (fun d -> d.Error = Warning 1182) |> List.length)

    [<Fact>]
    let ``Join flags are not pickled`` () =
        let ofBits = global.FSharp.Compiler.TypedTree.ValFlags.OfPickledBits
        let empty = ofBits 0L
        let join, param = empty.WithIsDecisionTreeJoin, empty.WithIsMatchJoinParameter
        Assert.True(join.IsDecisionTreeJoin && not join.IsPinning && not empty.WithIsPinning.IsDecisionTreeJoin)
        Assert.True(param.IsMatchJoinParameter && not param.IsPinning && not param.IsDecisionTreeJoin)
        Assert.False((ofBits join.PickledBits).IsDecisionTreeJoin || (ofBits param.PickledBits).IsMatchJoinParameter)

#if NETCOREAPP
    let private allocatedCompiling source =
        let compileSource () = source |> compile |> shouldSucceed |> ignore
        compileSource ()
        let before = System.GC.GetTotalAllocatedBytes true
        compileSource ()
        System.GC.GetTotalAllocatedBytes true - before

    [<Collection(nameof NotThreadSafeResourceCollection)>]
    type CompilerAllocation() =
        [<Fact>]
        member _.``Issue 20632 - 32 guarded total active patterns compile within 1GB`` () =
            let cases = [for i in 0..31 -> $"C{i} of int"] |> String.concat " | "
            let guards = [for i in 0..31 -> $"    | _, C{i} (Identity v) :: _ when v >= {i} -> {i}"]
            let tails = [for i in 1..30 -> $"    | {i}, _ :: _ -> {i}"]
            let source =
                FSharp ($"module Test\ntype C = {cases}\nlet (|Identity|) v = v\nlet run token stack =\n"
                        + "    match token, stack with\n    | 0, C0 v :: _ when v < 0 -> -1\n"
                        + String.concat "\n" (guards @ tails) + "\n    | (31 | 32), _ :: _ when token >= 0 -> token\n    | _ -> -1")
                |> asLibrary |> withLangVersionPreview |> withOptimize |> withRealInternalSignature false
                |> withOptions ["--nowarn:75"; "--extraoptimizationloops:0"; "--parallelcompilation-"]
            Assert.True(allocatedCompiling source < 1_000_000_000L)

        [<Theory; InlineData("separate"); InlineData("or")>]
        member _.``Issue 20632 - guarded columns compile in linear space`` form =
            let columns = [0..7] |> List.map (sprintf "x%d") |> String.concat ", "
            let parameters = columns.Replace(",", "")
            let cell i pat = [for j in 0..7 -> if i = j then pat else "_"] |> String.concat ", "
            let alternatives = "(1 | 2 | 3 | 4)"
            let rows =
                [ for i in 0..7 do
                      if form = "or" then yield $"    | {cell i alternatives} when g {i} -> {i}"
                      else for c in 1..4 -> $"    | {cell i (string c)} when g {i} -> {i}" ]
            FSharp ($"module Test\nlet g i = i < 0\nlet f {parameters} =\n    match {columns} with\n"
                    + String.concat "\n" rows + "\n    | _ -> -1")
            |> asLibrary |> withOptimize |> withOptions ["--nowarn:75"; "--parallelcompilation-"]
            |> allocatedCompiling
            |> fun bytes -> Assert.True(bytes < 300_000_000L, $"{bytes}")

        [<Fact>]
        member _.``Issue 20632 - guarded or-pattern chains compile in linear space`` () =
            let allocated n =
                let rows = [for i in 0..n - 1 -> $"    | ({i} | {i + n}) when p -> {i}"] |> String.concat "\n"
                FSharp $"module Test\nlet f p x =\n    match x with\n{rows}\n    | _ -> -1"
                |> asLibrary |> withOptimize |> withOptions ["--nowarn:75"; "--parallelcompilation-"] |> allocatedCompiling
            let small, large = allocated 200, allocated 400
            Assert.True(large * 2L < 5L * small, $"{small} -> {large}")
#endif
