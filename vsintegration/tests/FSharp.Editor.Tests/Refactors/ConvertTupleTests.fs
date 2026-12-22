module FSharp.Editor.Tests.Refactors.ConvertTupleTests

open System.Collections.Generic
open System.Threading

open Microsoft.CodeAnalysis.CodeActions
open Microsoft.CodeAnalysis.CodeRefactorings
open Microsoft.CodeAnalysis.Text
open Microsoft.VisualStudio.FSharp.Editor

open Xunit

open FSharp.Editor.Tests.Refactors.RefactorTestFramework

let private refactored (body: string) (marker: string) =
    refactoredBy (new FSharpConvertTupleRefactoring()) body marker

let private actionsAt (body: string) (marker: string) =
    actionsBy (new FSharpConvertTupleRefactoring()) body marker

let private convertsBothWays (markers: string seq) (reference: string) (structs: string) =
    convertsBothWaysBy (new FSharpConvertTupleRefactoring()) markers reference structs

[<Theory>]
[<InlineData("""
let show () = printfn "%A" (1, 2)
""",
             "1, 2",
             """
let show () = printfn "%A" struct (1, 2)
""")>]
[<InlineData("""
let pairs: list<int * int> = []
""",
             "int * int",
             """
let pairs: list<struct (int * int)> = []
""")>]
[<InlineData("""
let pair = Some (1, 2)
""",
             "1, 2",
             """
let pair = Some struct (1, 2)
""")>]
let ``Tuple that flows nowhere else converts on its own`` (before: string, marker: string, after: string) =
    convertsBothWays [ marker ] before after

[<Fact>]
let ``Value, its tuple patterns and the annotations it flows into convert together`` () =
    let reference =
        """
let pair = (1, 2)
let (a, b) = pair
let copy: int * int = pair
"""

    let structs =
        """
let pair = struct (1, 2)
let struct (a, b) = pair
let copy: struct (int * int) = pair
"""

    convertsBothWays [ "1, 2" ] reference structs

[<Fact>]
let ``Parameter annotation converts its arguments and the patterns on it`` () =
    let reference =
        """
let sum (p: int * int) =
    let (a, b) = p
    a + b

let pair = (3, 4)
let total = sum pair + sum (1, 2)
"""

    let structs =
        """
let sum (p: struct (int * int)) =
    let struct (a, b) = p
    a + b

let pair = struct (3, 4)
let total = sum pair + sum struct (1, 2)
"""

    convertsBothWays [ "int * int"; "a, b" ] reference structs

[<Theory>]
[<InlineData("""
let scale (factor: int) (p: int * int) =
    let (x, y) = p
    x * factor + y

let scaled = scale 2 (1, 2)
""",
             """
let scale (factor: int) (p: struct (int * int)) =
    let struct (x, y) = p
    x * factor + y

let scaled = scale 2 struct (1, 2)
""")>]
[<InlineData("""
let area (p: int * int, factor: int) =
    let (w, h) = p
    w * h * factor

let total = area ((2, 3), 4)
""",
             """
let area (p: struct (int * int), factor: int) =
    let struct (w, h) = p
    w * h * factor

let total = area (struct (2, 3), 4)
""")>]
let ``Parameter converts the matching argument of every call`` (reference: string, structs: string) =
    convertsBothWays [ "int * int" ] reference structs

[<Theory>]
[<InlineData("""
let add (a, b) c = a + b + c

let total = add (1, 2) 3
""",
             "a, b",
             """
let add struct (a, b) c = a + b + c

let total = add struct (1, 2) 3
""")>]
[<InlineData("""
type Calc() =
    member _.Add (a: int, b: int) (c: int) = a + b + c

let total = Calc().Add (1, 2) 3
""",
             "a: int",
             """
type Calc() =
    member _.Add struct (a: int, b: int) (c: int) = a + b + c

let total = Calc().Add struct (1, 2) 3
""")>]
let ``Tuple argument of a curried function or member converts with its calls`` (reference: string, marker: string, structs: string) =
    convertsBothWays [ marker ] reference structs

[<Theory>]
[<InlineData("""
let add(a, b) c = a + b + c

let total = add (1, 2) 3
""",
             "a, b",
             """
let add struct (a, b) c = a + b + c

let total = add struct (1, 2) 3
""")>]
[<InlineData("""
let nothing = ignore<_>(1, 2)
""",
             "1, 2",
             """
let nothing = ignore<_> struct (1, 2)
""")>]
let ``Struct keyword is separated from a name or type arguments the parenthesis follows`` (code: string, marker: string, after: string) =
    Assert.Equal(after, refactored code marker)

[<Fact>]
let ``Value declared in another file converts there`` () =
    let definition =
        """
module A

let pair = (1, 2)
"""

    let code =
        """
module B

let (a, b) = A.pair
"""

    let struct (codeAfter, definitionAfter) =
        refactoredAcrossFiles (new FSharpConvertTupleRefactoring()) definition code "a, b"

    Assert.Equal(
        """
module B

let struct (a, b) = A.pair
""",
        codeAfter
    )

    Assert.Equal(
        """
module A

let pair = struct (1, 2)
""",
        definitionAfter
    )

[<Theory>]
[<InlineData("c, d")>]
[<InlineData("a, b")>]
let ``As parameter takes the arguments of its calls along`` (marker: string) =
    let reference =
        """
let sum ((a, b) as p) =
    let (c, d) = p
    a + c

let total = sum (1, 2)
"""

    let structs =
        """
let sum (struct (a, b) as p) =
    let struct (c, d) = p
    a + c

let total = sum (struct (1, 2))
"""

    Assert.Equal(structs, refactored reference marker)

let private assertNotApplied (action: CodeAction) =
    let operations = action.GetOperationsAsync CancellationToken.None |> GetTaskResult
    Assert.DoesNotContain(operations, fun operation -> operation :? ApplyChangesOperation)

[<Theory>]
[<InlineData("""
let pair = (1, 2)
let first = fst pair
""",
             "1, 2")>]
[<InlineData("""
let pair: int * int = struct (1, 2)
let first = fst pair
""",
             "int * int")>]
let ``Conversion is not applied when a use cannot be followed`` (body: string, marker: string) =
    let code = inModuleM body
    use context = TestContext.CreateWithCode code

    tryGetRefactoringActions code (positionOf code marker) context (new FSharpConvertTupleRefactoring())
    |> Seq.exactlyOne
    |> assertNotApplied

[<Theory>]
[<InlineData("failwith \"no\"")>]
[<InlineData("failwithf \"no %d\" 1")>]
let ``Function with a failing branch converts across files`` (failure: string) =
    let definition =
        $"""
module A

let parse flag = if flag then (1, 2) else {failure}
"""

    let code =
        """
module B

let (a, b) = A.parse true
"""

    let struct (codeAfter, definitionAfter) =
        refactoredAcrossFiles (new FSharpConvertTupleRefactoring()) definition code "a, b"

    Assert.Contains("let struct (a, b) = A.parse true", codeAfter)
    Assert.Contains($"then struct (1, 2) else {failure}", definitionAfter)

// Another file that uses the value keeps its own reference tuple uses, which the check of one file does not see.
[<Theory>]
[<InlineData("""
module B

let first = fst A.pair
""")>]
[<InlineData("""
module B

let others = [ (3, 4) ]
let chosen flag = if flag then A.pair else List.head others
""")>]
[<InlineData("""
module B

let o = box (3, 4)
let chosen flag = if flag then A.pair else unbox<int * int> o
""")>]
[<InlineData("""
module B

let chosen flag = if flag then A.pair else failwith<int * int> "no"
""")>]
[<InlineData("""
module B

let fail msg : 'T = failwith msg
let chosen flag = if flag then A.pair else fail<int * int> "no"
""")>]
let ``Conversion is not applied when a use in another file cannot be followed`` (using: string) =
    let declaring =
        """
module A

let pair = (1, 2)
"""

    use context = TestContext.CreateWithCodeAndDependency using declaring
    let document = (context.Solution.Projects |> Seq.head).Documents |> Seq.head
    let actions = List<CodeAction>()

    let refactoringContext =
        CodeRefactoringContext(
            document,
            TextSpan(positionOf declaring "1, 2", 1),
            (fun action -> actions.Add action),
            context.CancellationToken
        )

    (new FSharpConvertTupleRefactoring()).ComputeRefactoringsAsync(refactoringContext)
    |> fun task -> task.GetAwaiter().GetResult()

    assertNotApplied (Seq.exactlyOne actions)

[<Fact>]
let ``Conversion is not applied when a use in the declaring file cannot be followed`` () =
    let declaring =
        """
module A

let pair = (1, 2)
let first = fst pair
"""

    let code =
        """
module B

let (a, b) = A.pair
"""

    use context = TestContext.CreateWithCodeAndDependency code declaring

    tryGetRefactoringActions code (positionOf code "a, b") context (new FSharpConvertTupleRefactoring())
    |> Seq.exactlyOne
    |> assertNotApplied

[<Fact>]
let ``Tuple beside one from a generic function of FSharp.Core converts`` () =
    let reference =
        """
let chosen flag = if flag then (1, 2) else snd (0, (3, 4))
"""

    // The branch type makes the argument of `snd` a struct tuple too.
    let structs =
        """
let chosen flag = if flag then struct (1, 2) else snd (0, (3, 4))
"""

    Assert.Equal(structs, refactored reference "1, 2")

[<Fact>]
let ``Tuple beside a call of a generic function that only throws converts alone`` () =
    let reference =
        """
let fail msg : 'T = failwith msg

let failTwice msg : 'T =
    let doubled = msg + msg
    fail doubled

let chosen flag = if flag then (1, 2) else failTwice "no"

let other () : string * string = failTwice "x"
"""

    let structs =
        """
let fail msg : 'T = failwith msg

let failTwice msg : 'T =
    let doubled = msg + msg
    fail doubled

let chosen flag = if flag then struct (1, 2) else failTwice "no"

let other () : string * string = failTwice "x"
"""

    Assert.Equal(structs, refactored reference "1, 2")

[<Theory>]
[<InlineData("int * int")>]
[<InlineData("0, 0")>]
[<InlineData("x, y")>]
let ``Return type converts the result and the patterns taking it apart`` (marker: string) =
    let reference =
        """
let origin () : int * int = (0, 0)
let (x, y) = origin ()
"""

    let structs =
        """
let origin () : struct (int * int) = struct (0, 0)
let struct (x, y) = origin ()
"""

    convertsBothWays [ marker ] reference structs

[<Fact>]
let ``Record field converts its values and the patterns on it`` () =
    let reference =
        """
type Line = { Start: int * int; Finish: int * int }

let line = { Start = (0, 0); Finish = (1, 1) }
let (sx, sy) = line.Start
"""

    let structs =
        """
type Line = { Start: struct (int * int); Finish: int * int }

let line = { Start = struct (0, 0); Finish = (1, 1) }
let struct (sx, sy) = line.Start
"""

    Assert.Equal(structs, refactored reference "int * int; Finish")
    Assert.Equal(reference, refactored structs "int * int); Finish")

[<Fact>]
let ``Title names the target kind`` () =
    let reference =
        """
let pair = (1, 2)
"""

    let structs =
        """
let pair = struct (1, 2)
"""

    Assert.Equal("Convert to struct tuple", (actionsAt reference "1, 2" |> Seq.exactlyOne).Title)
    Assert.Equal("Convert to reference tuple", (actionsAt structs "1, 2" |> Seq.exactlyOne).Title)

[<Theory>]
[<InlineData("""
let make () =
    try (1, 2)
    finally ()

let (x, y) = make ()
""",
             """
let make () =
    try struct (1, 2)
    finally ()

let struct (x, y) = make ()
""")>]
[<InlineData("""
let make () =
    try (1, 2)
    with _ -> (0, 0)

let (x, y) = make ()
""",
             """
let make () =
    try struct (1, 2)
    with _ -> struct (0, 0)

let struct (x, y) = make ()
""")>]
let ``Result flowing out of try converts every branch of it`` (reference: string, structs: string) =
    convertsBothWays [ "x, y" ] reference structs

[<Theory>]
[<InlineData("""
let pair = (1, 2)
let copy = match pair with | p -> p
let (a, b) = copy
""",
             """
let pair = struct (1, 2)
let copy = match pair with | p -> p
let struct (a, b) = copy
""")>]
[<InlineData("""
let pair = (1, 2)
let alias = pair
let (a, b) = alias
""",
             """
let pair = struct (1, 2)
let alias = pair
let struct (a, b) = alias
""")>]
[<InlineData("""
let pair = (1, 2)
let ((a, b) as alias) = pair
let (c, d) = alias
""",
             """
let pair = struct (1, 2)
let (struct (a, b) as alias) = pair
let struct (c, d) = alias
""")>]
[<InlineData("""
let ((c, d) as alias) = (1, 2)
let (a, b) = alias
""",
             """
let (struct (c, d) as alias) = struct (1, 2)
let struct (a, b) = alias
""")>]
[<InlineData("""
let mutable pair = (1, 2)
let other: int * int = (3, 4)
pair <- other
let (a, b) = pair
""",
             """
let mutable pair = struct (1, 2)
let other: struct (int * int) = struct (3, 4)
pair <- other
let struct (a, b) = pair
""")>]
[<InlineData("""
let sum ((a, b) as p) = let (c, d) = p in a + c
let total = sum (1, 2)
""",
             """
let sum (struct (a, b) as p) = let struct (c, d) = p in a + c
let total = sum struct (1, 2)
""")>]
let ``Value converts through the names it is bound to again`` (reference: string, structs: string) =
    convertsBothWays [ "1, 2"; "a, b" ] reference structs

[<Theory>]
[<InlineData("int * int")>]
[<InlineData("a, b")>]
let ``Annotated value in parentheses converts with its initializer`` (marker: string) =
    let reference =
        """
let (pair: int * int) = (1, 2)
let (a, b) = pair
"""

    let structs =
        """
let (pair: struct (int * int)) = struct (1, 2)
let struct (a, b) = pair
"""

    convertsBothWays [ marker ] reference structs

[<Theory>]
[<InlineData("""
let ((a, b): int * int) = (1, 2)
""",
             """
let (struct (a, b): struct (int * int)) = struct (1, 2)
""")>]
[<InlineData("""
let pair = (1, 2)
let total = match pair with | ((a, b): int * int) -> a + b
""",
             """
let pair = struct (1, 2)
let total = match pair with | (struct (a, b): struct (int * int)) -> a + b
""")>]
[<InlineData("""
let sum ((a, b): int * int) = a + b

let total = sum (1, 2)
""",
             """
let sum (struct (a, b): struct (int * int)) = a + b

let total = sum struct (1, 2)
""")>]
[<InlineData("""
let sum = fun ((a, b): int * int) -> a + b

let total = sum (1, 2)
""",
             """
let sum = fun (struct (a, b): struct (int * int)) -> a + b

let total = sum struct (1, 2)
""")>]
let ``Annotated tuple pattern converts with its annotation and the value it takes apart`` (reference: string, structs: string) =
    convertsBothWays [ "a, b"; "int * int"; "1, 2" ] reference structs

[<Theory>]
[<InlineData("""
let sum (p: int * int) =
    let (a, b) = p in a + b

let pair = (3, 4)
let total = sum pair + sum (1, 2)
""",
             """
let sum (p: struct (int * int)) =
    let struct (a, b) = p in a + b

let pair = struct (3, 4)
let total = sum pair + sum struct (1, 2)
""")>]
[<InlineData("""
type Calc() =
    member _.Sum(p) =
        let (a, b) = p in a + b

let total = Calc().Sum(p = (1, 2))
""",
             """
type Calc() =
    member _.Sum(p) =
        let struct (a, b) = p in a + b

let total = Calc().Sum(p = struct (1, 2))
""")>]
let ``Pattern taking a parameter apart converts the arguments of every call`` (reference: string, structs: string) =
    convertsBothWays [ "a, b" ] reference structs

[<Theory>]
[<InlineData("""
let relay x = x
let first = relay (1, 2)
let second = relay ("x", "y")
""",
             "1, 2",
             """
let relay x = x
let first = relay struct (1, 2)
let second = relay ("x", "y")
""")>]
let ``Generic parameter keeps the arguments of the other calls`` (reference: string, marker: string, structs: string) =
    convertsBothWays [ marker ] reference structs

[<Theory>]
[<InlineData("""
let sum ((a, b), c) = a + b + c
let total = sum ((1, 2), 3)
""",
             """
let sum (struct (a, b), c) = a + b + c
let total = sum (struct (1, 2), 3)
""")>]
[<InlineData("""
let sum ((a, b) as p, c) = a + b + c
let pair = (1, 2)
let total = sum (pair, 3)
""",
             """
let sum (struct (a, b) as p, c) = a + b + c
let pair = struct (1, 2)
let total = sum (pair, 3)
""")>]
let ``Tuple pattern nested in a parameter converts the matching argument of every call`` (reference: string, structs: string) =
    convertsBothWays [ "a, b" ] reference structs

[<Theory>]
[<InlineData("""
let sum (a, b) = a + b
let value = (sum) (1, 2)
""",
             """
let sum struct (a, b) = a + b
let value = (sum) struct (1, 2)
""")>]
[<InlineData("""
let make () = (1, 2)
let (a, b) = (make) ()
""",
             """
let make () = struct (1, 2)
let struct (a, b) = (make) ()
""")>]
[<InlineData("""
let sum = fun (a, b) -> a + b
let value = sum (1, 2)
""",
             """
let sum = fun struct (a, b) -> a + b
let value = sum struct (1, 2)
""")>]
[<InlineData("""
let make = fun () -> (1, 2)
let (a, b) = make ()
""",
             """
let make = fun () -> struct (1, 2)
let struct (a, b) = make ()
""")>]
[<InlineData("""
let make () = (1, 2)
let alias = make
let (a, b) = alias ()
""",
             """
let make () = struct (1, 2)
let alias = make
let struct (a, b) = alias ()
""")>]
[<InlineData("""
let scale (factor: int) (a, b) = a * factor + b
let double = scale 2
let scaled = double (1, 2)
""",
             """
let scale (factor: int) struct (a, b) = a * factor + b
let double = scale 2
let scaled = double struct (1, 2)
""")>]
let ``Function in parentheses, bound as a lambda, aliased or partly applied converts with its calls`` (reference: string, structs: string) =
    convertsBothWays [ "1, 2"; "a, b" ] reference structs

[<Theory>]
[<InlineData("""
type C() =
    member _.Sum(p: int * int, n: int) =
        let (a, b) = p
        a + b + n

let pair = (1, 2)
let value = C().Sum(p = pair, n = 0)
""",
             """
type C() =
    member _.Sum(p: struct (int * int), n: int) =
        let struct (a, b) = p
        a + b + n

let pair = struct (1, 2)
let value = C().Sum(p = pair, n = 0)
""",
             "1, 2|int * int")>]
[<InlineData("""
type C() =
    member _.Sum(n: int, p: int * int) =
        let (a, b) = p
        a + b + n

let value = C().Sum(p = (1, 2), n = 0)
""",
             """
type C() =
    member _.Sum(n: int, p: struct (int * int)) =
        let struct (a, b) = p
        a + b + n

let value = C().Sum(p = struct (1, 2), n = 0)
""",
             "1, 2|int * int")>]
[<InlineData("""
type C() =
    member _.Twice(p: int * int) =
        let (a, b) = p
        (a + b) * 2

let pair = (1, 2)
let value = C().Twice(p = pair)
""",
             """
type C() =
    member _.Twice(p: struct (int * int)) =
        let struct (a, b) = p
        (a + b) * 2

let pair = struct (1, 2)
let value = C().Twice(p = pair)
""",
             "1, 2")>]
let ``Named argument converts with the parameter it names`` (reference: string, structs: string, markers: string) =
    convertsBothWays (markers.Split '|') reference structs

[<Theory>]
[<InlineData("""
let pair a b = (a, b)
let (x, y) = pair 1 2
""",
             "x, y",
             """
let pair a b = struct (a, b)
let struct (x, y) = pair 1 2
""")>]
[<InlineData("""
let first (a, b) = a
let one = first (1, 2)
""",
             "1, 2",
             """
let first struct (a, b) = a
let one = first struct (1, 2)
""")>]
let ``Tuple of generic elements converts with the function it goes through`` (reference: string, useMarker: string, structs: string) =
    convertsBothWays [ "a, b"; useMarker ] reference structs

[<Fact>]
let ``Comment between struct and its parenthesis is kept`` () =
    let code =
        """
type R = { Pair: struct (* note *) (int * int) }
"""

    Assert.Equal(
        """
type R = { Pair: (* note *) int * int }
""",
        refactored code "int * int"
    )

[<Fact>]
let ``Struct keyword is separated from a name ending in a combining mark`` () =
    let code = "\nlet f\u0301(a,b) = a+b\nlet x = f\u0301 (1,2)\n"

    Assert.Equal("\nlet f\u0301 struct (a,b) = a+b\nlet x = f\u0301 struct (1,2)\n", refactored code "a,b")

[<Theory>]
[<InlineData("""
let x = 1
""",
             "1")>]
[<InlineData("""
let biggest = System.Math.Max(1, 2)
""",
             "1, 2")>]
[<InlineData("""
let biggest = System.Math.Max (1, 2)
""",
             "1, 2")>]
[<InlineData("""
type Calc() =
    member _.Add(a: int, b: int) = a + b

let total = Calc().Add (1, 2)
""",
             "1, 2")>]
[<InlineData("""
let quoted = <@ (1, 2) @>
""",
             "1, 2")>]
[<InlineData("""
type Greeter() =
    member _.Greet(name: string, ?greeting: string) = name
""",
             "?greeting")>]
[<InlineData("""
type Calc() =
    member _.Add struct (a: int, b: int) = a + b
""",
             "a: int")>]
[<InlineData("""
type Point(x: int, y: int) =
    new(x: int, y: int, z: int) = Point(x + z, y)
""",
             "z: int")>]
[<InlineData("""
type Point(x: int, y: int) =
    member _.X = x
""",
             "x: int")>]
[<InlineData("""
type Calc() =
    member _.Sum(p: int * int) = fst p
""",
             "int * int")>]
[<InlineData("""
type Calc() =
    member _.Add(a: int, b: int) = a + b

let total = (Calc().Add) (1, 2)
""",
             "1, 2")>]
[<InlineData("""
type U = U of (int * int)

let value = U(1, 2)
""",
             "1, 2")>]
[<InlineData("""
let pair =
    1,
    2
""",
             "1,")>]
[<InlineData("""
let pair =
    1,
    2
let sum (p: int * int) = p
let total = sum pair
""",
             "int * int")>]
[<InlineData("""
type Pair = int * int
let pair: Pair = (1, 2)
let (a, b) = pair
""",
             "1, 2")>]
[<InlineData("""
type Pair = int * int
let pair: Pair = (1, 2)
let (a, b) = pair
""",
             "a, b")>]
let ``No action`` (code: string, marker: string) = Assert.Empty(actionsAt code marker)
