module FSharp.Editor.Tests.Refactors.ConvertOptionalParameterDefaultValueTests

open System
open System.IO
open System.Threading

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CodeActions
open Microsoft.CodeAnalysis.CodeRefactorings
open Microsoft.CodeAnalysis.Text

open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks

open Xunit

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Diagnostics

open FSharp.Editor.Tests.Helpers
open FSharp.Editor.Tests.Refactors.RefactorTestFramework
open FSharp.Test.ProjectGeneration

let private newLineOf (code: string) =
    if code.IndexOf('\r') >= 0 then "\r\n" else "\n"

let private moduleM (code: string) =
    let newLine = newLineOf code
    $"{newLine}module M{newLine}{newLine}{code}{newLine}"

let private moduleMWithInterop (code: string) =
    let newLine = newLineOf code
    moduleM $"open System.Runtime.InteropServices{newLine}{newLine}{code}"

let private caretAt (code: string) (marker: string) =
    code.IndexOf(marker, StringComparison.Ordinal)

let private fsharpTitle = "Use F# '?' optional parameter"
let private structTitle = "Use F# '[<Struct>] ?' optional parameter"

let private hasTitle (title: string) (action: CodeAction) =
    String.Equals(action.Title, title, StringComparison.Ordinal)

let private textOf (document: Document) =
    (document.GetTextAsync() |> GetTaskResult).ToString()

let private assertNoErrors (document: Document) =
    let _, checkResults =
        document.GetFSharpParseAndCheckResultsAsync "test"
        |> CancellableTask.runSynchronouslyWithoutCancellation

    Assert.Empty(
        checkResults.Diagnostics
        |> Array.filter (fun diagnostic -> diagnostic.Severity = FSharpDiagnosticSeverity.Error)
    )

let private refactoredBy (pick: CodeAction seq -> CodeAction) (code: string) (marker: string) =
    use context = TestContext.CreateWithCode code

    let action =
        tryGetRefactoringActions code (caretAt code marker) context (new FSharpConvertOptionalParameterDefaultValueRefactoring())
        |> pick

    for operation in action.GetOperationsAsync CancellationToken.None |> GetTaskResult do
        let applyChanges = operation :?> ApplyChangesOperation
        applyChanges.Apply(context.Solution.Workspace, CancellationToken.None)
        context.Solution <- applyChanges.ChangedSolution

    let document = RoslynTestHelpers.GetLastDocument context.Solution
    assertNoErrors document
    textOf document

let private refactored (code: string) (marker: string) = refactoredBy Seq.head code marker

let private refactoredWith (title: string) (code: string) (marker: string) =
    refactoredBy (Seq.find (hasTitle title)) code marker

let private assertRefactored (wrap: string -> string) (marker: string) (before: string) (after: string) =
    Assert.Equal(wrap after, refactored (wrap before) marker)

let private assertRefactoredWith (title: string) (wrap: string -> string) (marker: string) (before: string) (after: string) =
    Assert.Equal(wrap after, refactoredWith title (wrap before) marker)

let private actionsAt (code: string) (marker: string) =
    use context = TestContext.CreateWithCode code
    tryGetRefactoringActions code (caretAt code marker) context (new FSharpConvertOptionalParameterDefaultValueRefactoring())

let private actionsIn (document: Document) (marker: string) =
    let actions = ResizeArray<CodeAction>()

    let context =
        CodeRefactoringContext(
            document,
            TextSpan(caretAt (textOf document) marker, 1),
            (fun action -> actions.Add action),
            CancellationToken.None
        )

    (new FSharpConvertOptionalParameterDefaultValueRefactoring()).ComputeRefactoringsAsync(context).GetAwaiter().GetResult()

    actions

let private titlesOf (actions: CodeAction seq) =
    actions |> Seq.map _.Title |> List.ofSeq

let private documentOf (solution: Solution) (project: SyntheticProject) (fileId: string) =
    solution.GetDocumentIdsWithFilePath(project.GetFilePath fileId)
    |> Seq.exactlyOne
    |> solution.GetDocument

let private fileOf (fileId: string) (source: string) =
    { sourceFile fileId [] with
        Source = source
    }

let private fsharpForm =
    moduleM
        """type C() =
    static member M(?x: int) = defaultArg x 0"""

let private dotNetForm =
    moduleMWithInterop
        """type C() =
    static member M([<Optional; DefaultParameterValue(0)>] x: int) = x"""

[<Theory>]
[<InlineData("shadowing default",
             """type Greeter() =
    member _.Greet(name: string, ?greeting: string) =
        let greeting = defaultArg greeting "Hello"
        $"{greeting}, {name}"

let a = Greeter().Greet("Ada")
let b = Greeter().Greet("Ada", greeting = "Hi")""",
             """type Greeter() =
    member _.Greet(name: string, [<System.Runtime.InteropServices.Optional; System.Runtime.InteropServices.DefaultParameterValue("Hello")>] greeting: string) =
        $"{greeting}, {name}"

let a = Greeter().Greet("Ada")
let b = Greeter().Greet("Ada", greeting = "Hi")""")>]
[<InlineData("inline default next to an own OptionalAttribute",
             """type OptionalAttribute() =
    inherit System.Attribute()

type Greeter() =
    member _.Greet(?greeting: string) = defaultArg greeting "Hello"

let a = Greeter().Greet()""",
             """type OptionalAttribute() =
    inherit System.Attribute()

type Greeter() =
    member _.Greet([<System.Runtime.InteropServices.Optional; System.Runtime.InteropServices.DefaultParameterValue("Hello")>] greeting: string) = greeting

let a = Greeter().Greet()""")>]
let ``Attributes are fully qualified where System.Runtime.InteropServices is not open`` (_scenario: string, before: string, after: string) =
    assertRefactored moduleM "?greeting" before after

[<Theory>]
[<InlineData("int default",
             """type Counter() =
    static member Next(?step: int) =
        let step = defaultArg step 1
        step + 1

let n = Counter.Next()""",
             """type Counter() =
    static member Next([<Optional; DefaultParameterValue(1)>] step: int) =
        step + 1

let n = Counter.Next()""")>]
[<InlineData("float default",
             """type Counter() =
    static member Next(value: int, ?step: float) =
        let step = defaultArg step 0.5
        float value + step""",
             """type Counter() =
    static member Next(value: int, [<Optional; DefaultParameterValue(0.5)>] step: float) =
        float value + step""")>]
[<InlineData("abbreviated parameter type",
             """type Step = System.Int32

type Counter() =
    static member Next(?step: Step) =
        let step = defaultArg step 1
        step + 1""",
             """type Step = System.Int32

type Counter() =
    static member Next([<Optional; DefaultParameterValue(1)>] step: Step) =
        step + 1""")>]
[<InlineData("qualified defaultArg next to a shadowing one",
             """let defaultArg (_: int option) (fallback: int) = fallback + 1

type Counter() =
    static member Next(?step: int) =
        let step = Microsoft.FSharp.Core.Operators.defaultArg step 1
        step + 1""",
             """let defaultArg (_: int option) (fallback: int) = fallback + 1

type Counter() =
    static member Next([<Optional; DefaultParameterValue(1)>] step: int) =
        step + 1""")>]
let ``Shadowing default converts both ways`` (_scenario: string, fsharpForm: string, dotNetForm: string) =
    assertRefactored moduleMWithInterop "?step" fsharpForm dotNetForm
    assertRefactored moduleMWithInterop "step:" dotNetForm fsharpForm

[<Theory>]
[<InlineData("inline default is replaced by the parameter",
             """type Counter() =
    static member Next(value: int, ?step: int) = value + defaultArg step 1""",
             """type Counter() =
    static member Next(value: int, [<Optional; DefaultParameterValue(1)>] step: int) = value + step""",
             "?step")>]
[<InlineData("body on the member line moves below it",
             """type Counter() =
    static member Next(value: int, [<Optional; DefaultParameterValue(1)>] step: int) = value + step""",
             """type Counter() =
    static member Next(value: int, ?step: int) =
        let step = defaultArg step 1
        value + step""",
             "step:")>]
[<InlineData("optional without a default value",
             """type C() =
    static member M(?flag: bool) = 1""",
             """type C() =
    static member M([<Optional>] flag: bool) = 1""",
             "?flag")>]
[<InlineData("optional without a default value, back",
             """type C() =
    static member M([<Optional>] step: int) =
        step + 1""",
             """type C() =
    static member M(?step: int) =
        let step = defaultArg step Microsoft.FSharp.Core.Operators.Unchecked.defaultof<_>
        step + 1""",
             "step:")>]
[<InlineData("optional without a default value, comment before the body",
             """type C() =
    static member M([<Optional>] step: int) = (* keep this *) step + 1""",
             """type C() =
    static member M(?step: int) = (* keep this *)
        let step = defaultArg step Microsoft.FSharp.Core.Operators.Unchecked.defaultof<_>
        step + 1""",
             "step:")>]
[<InlineData("mutable shadowing keeps its binding",
             """type C() =
    static member M(?x: int) =
        let mutable x = defaultArg x 0
        x <- x + 1
        x""",
             """type C() =
    static member M([<Optional; DefaultParameterValue(0)>] x: int) =
        let mutable x = x
        x <- x + 1
        x""",
             "?x")>]
[<InlineData("member after an attribute on its own line start",
             """type C() =
    [<CompiledName("X")>] member _.M([<Optional; DefaultParameterValue(5)>] x: int) = x + 1""",
             """type C() =
    [<CompiledName("X")>] member _.M(?x: int) =
                              let x = defaultArg x 5
                              x + 1""",
             "x:")>]
[<InlineData("body after a multi-line comment",
             """type C() =
    static member M([<Optional; DefaultParameterValue(7)>] x: int) =
        (* first
           second *) x + 1""",
             """type C() =
    static member M(?x: int) =
        (* first
           second *) let x = defaultArg x 7
                     x + 1""",
             "x:")>]
[<InlineData("conditional code after the member",
             """type C() =
    static member M(?x: int) = defaultArg x 0
#if FOO
    static member N() = 1
#endif""",
             """type C() =
    static member M([<Optional; DefaultParameterValue(0)>] x: int) = x
#if FOO
    static member N() = 1
#endif""",
             "?x")>]
let ``Optional parameter converts between the F# and the .NET form`` (_scenario: string, before: string, after: string, marker: string) =
    assertRefactored moduleMWithInterop marker before after

[<Theory>]
[<InlineData("open in another module does not count as in scope",
             """module Other =
    open System.Runtime.InteropServices

    let o = 1

type C() =
    static member M(?x: int) = defaultArg x 0""",
             """module Other =
    open System.Runtime.InteropServices

    let o = 1

type C() =
    static member M([<System.Runtime.InteropServices.Optional; System.Runtime.InteropServices.DefaultParameterValue(0)>] x: int) = x""")>]
[<InlineData("open in an enclosing module counts as in scope",
             """module Inner =
    open System.Runtime.InteropServices

    type C() =
        static member M(?x: int) = defaultArg x 0""",
             """module Inner =
    open System.Runtime.InteropServices

    type C() =
        static member M([<Optional; DefaultParameterValue(0)>] x: int) = x""")>]
[<InlineData("own DefaultParameterValueAttribute hides the opened one",
             """open System.Runtime.InteropServices

type DefaultParameterValueAttribute(value: int) =
    inherit System.Attribute()

type C() =
    static member M(?x: int) = defaultArg x 7""",
             """open System.Runtime.InteropServices

type DefaultParameterValueAttribute(value: int) =
    inherit System.Attribute()

type C() =
    static member M([<System.Runtime.InteropServices.Optional; System.Runtime.InteropServices.DefaultParameterValue(7)>] x: int) = x""")>]
let ``Attributes are qualified unless an enclosing module opens System.Runtime.InteropServices``
    (_scenario: string, before: string, after: string)
    =
    assertRefactored moduleM "?x" before after

[<Fact>]
let ``Title names the target form`` () =
    Assert.Equal("Use [<Optional; DefaultParameterValue>] for optional parameter", (actionsAt fsharpForm "?x" |> Seq.exactlyOne).Title)
    Assert.Equal<string list>([ fsharpTitle; structTitle ], titlesOf (actionsAt dotNetForm "x:"))

[<Theory>]
[<InlineData("default value",
             """type Counter() =
    static member Next(value: int, [<Optional; DefaultParameterValue(1)>] step: int) =
        value + step""",
             """type Counter() =
    static member Next(value: int, [<Struct>] ?step: int) =
        let step = defaultValueArg step 1
        value + step""")>]
[<InlineData("no default value",
             """type C() =
    static member M([<Optional>] step: int) =
        step + 1""",
             """type C() =
    static member M([<Struct>] ?step: int) =
        let step = defaultValueArg step Microsoft.FSharp.Core.Operators.Unchecked.defaultof<_>
        step + 1""")>]
[<InlineData("shadowed defaultValueArg",
             """let defaultValueArg (_: int voption) (fallback: int) = fallback + 1

type C() =
    static member M([<Optional; DefaultParameterValue(1)>] step: int) =
        step + 1""",
             """let defaultValueArg (_: int voption) (fallback: int) = fallback + 1

type C() =
    static member M([<Struct>] ?step: int) =
        let step = Microsoft.FSharp.Core.Operators.defaultValueArg step 1
        step + 1""")>]
[<InlineData("optional arguments to value options",
             """type Counter() =
    static member Next([<Optional; DefaultParameterValue(1)>] step: int) =
        step + 1

let a = Counter.Next()
let b = Counter.Next(?step = Some 2)
let c = Counter.Next(?step = None)
let d (s: int option) = Counter.Next(?step = s)
let e (s: int list) = Counter.Next(?step = List.tryHead s)""",
             """type Counter() =
    static member Next([<Struct>] ?step: int) =
        let step = defaultValueArg step 1
        step + 1

let a = Counter.Next()
let b = Counter.Next(?step = ValueSome 2)
let c = Counter.Next(?step = ValueNone)
let d (s: int option) = Counter.Next(?step = ValueOption.ofOption s)
let e (s: int list) = Counter.Next(?step = ValueOption.ofOption (List.tryHead s))""")>]
[<InlineData("generic member",
             """type Counter() =
    static member Next<'T>([<Optional; DefaultParameterValue(1)>] step: int) =
        step + sizeof<'T>

let a = Counter.Next<string>(?step = Some 2)""",
             """type Counter() =
    static member Next<'T>([<Struct>] ?step: int) =
        let step = defaultValueArg step 1
        step + sizeof<'T>

let a = Counter.Next<string>(?step = ValueSome 2)""")>]
[<InlineData("escaped Some and None",
             """type Counter() =
    static member Next([<Optional; DefaultParameterValue(1)>] step: int) =
        step + 1

let a = Counter.Next(?step = ``Some`` 2)
let b = Counter.Next(?step = ``None``)""",
             """type Counter() =
    static member Next([<Struct>] ?step: int) =
        let step = defaultValueArg step 1
        step + 1

let a = Counter.Next(?step = ValueSome 2)
let b = Counter.Next(?step = ValueNone)""")>]
[<InlineData("shadowed ValueSome and ValueNone",
             """type Counter() =
    static member Next([<Optional; DefaultParameterValue(1)>] step: int) =
        step + 1

type Shadow =
    | ValueSome of int
    | ValueNone

let a = Counter.Next(?step = Some 2)
let b = Counter.Next(?step = None)""",
             """type Counter() =
    static member Next([<Struct>] ?step: int) =
        let step = defaultValueArg step 1
        step + 1

type Shadow =
    | ValueSome of int
    | ValueNone

let a = Counter.Next(?step = Microsoft.FSharp.Core.ValueOption.ValueSome 2)
let b = Counter.Next(?step = Microsoft.FSharp.Core.ValueOption.ValueNone)""")>]
[<InlineData("generic instance member",
             """type Counter() =
    member _.Next<'T>([<Optional; DefaultParameterValue(1)>] step: int) =
        step + sizeof<'T>

let a = Counter().Next<string>(?step = Some 2)""",
             """type Counter() =
    member _.Next<'T>([<Struct>] ?step: int) =
        let step = defaultValueArg step 1
        step + sizeof<'T>

let a = Counter().Next<string>(?step = ValueSome 2)""")>]
let ``Converting to a struct optional parameter`` (_scenario: string, before: string, after: string) =
    assertRefactoredWith structTitle moduleMWithInterop "step:" before after

[<Fact>]
let ``Struct optional parameter is not offered before F# 10`` () =
    use context =
        new TestContext(RoslynTestHelpers.CreateSolution(dotNetForm, extraFSharpProjectOtherOptions = [| "--langversion:9.0" |]))

    let actions =
        tryGetRefactoringActions dotNetForm (caretAt dotNetForm "x:") context (new FSharpConvertOptionalParameterDefaultValueRefactoring())

    Assert.Equal<string list>([ fsharpTitle ], titlesOf actions)

[<Theory>]
[<InlineData("different defaults",
             """type C() =
    static member M(?x: int) = defaultArg x 0 + defaultArg x 1""",
             "?x")>]
[<InlineData("use other than defaultArg",
             """type C() =
    static member M(?x: int) = x.IsSome""",
             "?x")>]
[<InlineData("default that is not a constant",
             """type C() =
    static member M(?x: obj) = defaultArg x (box 1)""",
             "?x")>]
[<InlineData("constant of another type",
             """type C() =
    static member M(?x: int) = defaultArg x 1.0""",
             "?x")>]
[<InlineData("parameter without a type annotation",
             """type C() =
    static member M(?x) = defaultArg x 0""",
             "?x")>]
[<InlineData("struct optional parameter",
             """type C() =
    static member M([<Struct>] ?x: int) = defaultValueArg x 0""",
             "?x")>]
[<InlineData("extra attribute in the list",
             """open System.Runtime.InteropServices

type C() =
    static member M([<Optional; In>] x: int) = x""",
             "x:")>]
[<InlineData("override of an abstract slot",
             """type B() =
    abstract M: ?x: int -> int
    default _.M(?x: int) = defaultArg x 0""",
             "?x: int)")>]
[<InlineData("ordinary parameter",
             """type C() =
    static member M(x: int) = x""",
             "x:")>]
[<InlineData("shadowed defaultArg",
             """let defaultArg (x: int option) (fallback: int) = fallback

type C() =
    static member M(?x: int) = defaultArg x 0""",
             "?x")>]
[<InlineData("Optional on obj",
             """open System.Runtime.InteropServices

type C() =
    static member M([<Optional>] x: obj) = x""",
             "x:")>]
[<InlineData("optional parameter before the parameter",
             """type C() =
    static member M(?x: int, ?y: int) = defaultArg x 0 + defaultArg y 1""",
             "?y")>]
[<InlineData("own OptionalAttribute",
             """type OptionalAttribute() =
    inherit System.Attribute()

type C() =
    static member M([<Optional>] x: int) = x""",
             "x:")>]
[<InlineData("own DefaultParameterValueAttribute",
             """open System.Runtime.InteropServices

type DefaultParameterValueAttribute(value: int) =
    inherit System.Attribute()

type C() =
    static member M([<Optional; DefaultParameterValue(1)>] x: int) = x""",
             "x:")>]
[<InlineData("default value of another type",
             """open System.Runtime.InteropServices

type C() =
    static member M([<Optional; DefaultParameterValue(1)>] x: string) = x""",
             "x:")>]
[<InlineData("required parameter after the parameter",
             """open System.Runtime.InteropServices

type C() =
    static member M([<Optional>] x: int, y: int) = x + y""",
             "x:")>]
[<InlineData("byref parameter",
             """open System.Runtime.InteropServices

type C() =
    static member M([<Optional>] x: outref<bool>) = x <- true""",
             "x:")>]
[<InlineData("byref-like parameter",
             """open System.Runtime.CompilerServices
open System.Runtime.InteropServices

[<Struct; IsByRefLike>]
type S =
    val Value: int

type C() =
    static member M([<Optional>] x: S) = x.Value""",
             "x:")>]
[<InlineData("ParamArray parameter",
             """open System
open System.IO
open System.Runtime.InteropServices

type C() =
    static member M([<ParamArray>] [<Optional>] x: int[]) = x.Length""",
             "x:")>]
[<InlineData("member constraint naming the member",
             """open System.Runtime.InteropServices

type C =
    static member M([<Optional; DefaultParameterValue(7)>] x: int) = x

let inline call (t: ^T) =
    ((^T) : (static member M : int -> int) 2)""",
             "x:")>]
[<InlineData("member constraint of a referenced assembly",
             """open System.Runtime.InteropServices

type V(a: float) =
    member _.A = a
    static member DivideByInt(v: V, [<Optional; DefaultParameterValue(1)>] n: int) = V(v.A / float n)""",
             "n:")>]
[<InlineData("member constraint naming a member with '?'",
             """type C =
    static member M(?x: int) = defaultArg x 7

let inline call (t: ^T) =
    ((^T) : (static member M : int -> int) 2)""",
             "?x")>]
[<InlineData("nullable '?' parameter",
             """type C() =
    static member M(?x: System.Nullable<int>) = 1""",
             "?x")>]
[<InlineData("nullable optional parameter",
             """open System.Runtime.InteropServices

type C() =
    static member M([<Optional>] x: System.Nullable<int>) = x""",
             "x:")>]
[<InlineData("overload with the unwrapped type",
             """type C() =
    static member M(x: int) = x
    static member M(?x: int) = defaultArg x 0""",
             "?x")>]
[<InlineData("conditional code after the body",
             """type C() =
    static member M(?x: int) =
        defaultArg x 0
#if FOO
        + defaultArg x 0
#endif""",
             "?x")>]
[<InlineData("conditional body",
             """open System.Runtime.InteropServices

type C() =
    static member M([<Optional; DefaultParameterValue(7)>] x: int) =
#if FOO
        x + 1
#else
        x
#endif""",
             "x:")>]
let ``No action`` (_scenario: string, code: string, marker: string) =
    Assert.Empty(actionsAt (moduleM code) marker)

[<Fact>]
let ``Escaped parameter name keeps its backticks`` () =
    let fsharpForm =
        """type C() =
    static member M(?``type``: int) = defaultArg ``type`` 7"""

    let dotNetForm =
        """type C() =
    static member M([<Optional; DefaultParameterValue(7)>] ``type``: int) = ``type``"""

    let shadowingForm =
        """type C() =
    static member M(?``type``: int) =
        let ``type`` = defaultArg ``type`` 7
        ``type``"""

    assertRefactored moduleMWithInterop "?``type``" fsharpForm dotNetForm
    assertRefactored moduleMWithInterop "``type``:" dotNetForm shadowingForm

[<Theory>]
[<InlineData("static member M(y: int option) = 1", false, true)>]
[<InlineData("static member M(y: int voption) = 1", true, false)>]
[<InlineData("static member M(?y: int) = 1", false, true)>]
[<InlineData("static member M<'T>(y: int option) = 1", true, true)>]
[<InlineData("static member M(y: string) = 1", true, true)>]
let ``A conversion that duplicates an overload is not offered`` (overload: string, isFSharpOffered: bool, isStructOffered: bool) =
    let code =
        moduleMWithInterop
            $"""type C() =
    static member M([<Optional; DefaultParameterValue(0)>] x: int) = x
    {overload}"""

    Assert.Equal<string list>(
        [
            if isFSharpOffered then
                fsharpTitle
            if isStructOffered then
                structTitle
        ],
        titlesOf (actionsAt code "x: int")
    )

[<Theory>]
[<InlineData false>]
[<InlineData true>]
let ``No action when code in another language can call the member`` (throughFSharpProject: bool) =
    let declaringId = ProjectId.CreateNewId()
    let middleId = ProjectId.CreateNewId()
    let csharpId = ProjectId.CreateNewId()

    let declaring =
        RoslynTestHelpers.CreateProjectInfo
            declaringId
            "C:\\declaring.fsproj"
            [
                RoslynTestHelpers.CreateDocumentInfo declaringId "C:\\declaring.fs" dotNetForm
            ]

    let middle =
        (RoslynTestHelpers.CreateProjectInfo
            middleId
            "C:\\middle.fsproj"
            [
                RoslynTestHelpers.CreateDocumentInfo middleId "C:\\middle.fs" "module Middle"
            ])
            .WithProjectReferences([ ProjectReference declaringId ])

    let csharp =
        ProjectInfo
            .Create(csharpId, VersionStamp.Create(), "CSharp", "CSharp", LanguageNames.CSharp)
            .WithProjectReferences([ ProjectReference(if throughFSharpProject then middleId else declaringId) ])

    let solution = RoslynTestHelpers.CreateSolution [ declaring; middle; csharp ]
    use _ = solution.Workspace

    for projectId, path in [ declaringId, "C:\\declaring.fs"; middleId, "C:\\middle.fs" ] do
        RoslynTestHelpers.SetProjectOptions
            projectId
            solution
            { RoslynTestHelpers.DefaultProjectOptions with
                SourceFiles = [| path |]
            }

    let document = solution.GetProject(declaringId).Documents |> Seq.exactlyOne

    Assert.Empty(actionsIn document "x:")

[<Fact>]
let ``No action when a library that only a dependent project references constrains the member name`` () =
    let folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()))
    let librarySource = Path.Combine(folder.FullName, "Third.fs")
    let library = Path.Combine(folder.FullName, "Third.dll")

    File.WriteAllText(
        librarySource,
        """module Third

let inline half (x: ^T) : ^T = (^T : (static member DivideByTwo: ^T * int -> ^T) (x, 2))
"""
    )

    let diagnostics, _ =
        FSharpChecker.Create().Compile [| "fsc.exe"; "--target:library"; "--out:" + library; librarySource |]
        |> Async.RunSynchronously

    Assert.Empty(diagnostics |> Array.filter (fun diagnostic -> diagnostic.Severity = FSharpDiagnosticSeverity.Error))

    let code =
        """module Declaring

open System.Runtime.InteropServices

type V() =
    static member DivideByTwo(v: V, [<Optional; DefaultParameterValue(2)>] n: int) = v
"""

    let declaringId = ProjectId.CreateNewId()
    let dependentId = ProjectId.CreateNewId()

    let declaring =
        RoslynTestHelpers.CreateProjectInfo
            declaringId
            "C:\\declaring.fsproj"
            [ RoslynTestHelpers.CreateDocumentInfo declaringId "C:\\declaring.fs" code ]

    let dependent =
        (RoslynTestHelpers.CreateProjectInfo
            dependentId
            "C:\\dependent.fsproj"
            [
                RoslynTestHelpers.CreateDocumentInfo dependentId "C:\\dependent.fs" "module Dependent"
            ])
            .WithProjectReferences([ ProjectReference declaringId ])
            .WithMetadataReferences([ MetadataReference.CreateFromFile library ])

    let solution = RoslynTestHelpers.CreateSolution [ declaring; dependent ]
    use _ = solution.Workspace

    for projectId, path in
        [
            declaringId, "C:\\declaring.fs"
            dependentId, "C:\\dependent.fs"
        ] do
        RoslynTestHelpers.SetProjectOptions
            projectId
            solution
            { RoslynTestHelpers.DefaultProjectOptions with
                SourceFiles = [| path |]
            }

    let document = solution.GetProject(declaringId).Documents |> Seq.exactlyOne

    Assert.Empty(actionsIn document "n:")

[<Fact>]
let ``No action when the file has a signature`` () =
    let signature =
        moduleM
            """type C =
    new: unit -> C
    static member M: ?x: int -> int"""

    let document =
        RoslynTestHelpers.GetFsiAndFsDocuments signature fsharpForm |> Seq.last

    Assert.False(document.IsFSharpSignatureFile)
    Assert.Empty(actionsIn document "?x")

let private counterDefinition =
    """
module Definition

open System.Runtime.InteropServices

type Counter() =
    static member Next([<Optional; DefaultParameterValue(1)>] step: int) =
        step + 1
"""

let private counterCallers =
    """
module Callers

let a = Definition.Counter.Next()
let b = Definition.Counter.Next(?step = Some 2)
"""

let private inOneProject (definition: string) (callers: string) =
    { SyntheticProject.Create(fileOf "Definition" definition, fileOf "Callers" callers) with
        AutoAddModules = false
    }

let private assertCompilesAsProject (definition: string) (callers: string) =
    let solution, _ = RoslynTestHelpers.CreateSolution(inOneProject definition callers)
    use _ = new TestContext(solution)

    for document in (Seq.exactlyOne solution.Projects).Documents do
        assertNoErrors document

[<Fact>]
let ``Converting to a struct optional parameter converts optional arguments in another file`` () =
    let project = inOneProject counterDefinition counterCallers
    let solution, _ = RoslynTestHelpers.CreateSolution project
    use _ = new TestContext(solution)

    let action =
        actionsIn (documentOf solution project "Definition") "step:"
        |> Seq.find (hasTitle structTitle)

    let operation =
        action.GetOperationsAsync CancellationToken.None
        |> GetTaskResult
        |> Seq.exactlyOne

    let changed = (operation :?> ApplyChangesOperation).ChangedSolution

    let definition = textOf (documentOf changed project "Definition")
    let callers = textOf (documentOf changed project "Callers")

    Assert.Equal(
        """
module Definition

open System.Runtime.InteropServices

type Counter() =
    static member Next([<Struct>] ?step: int) =
        let step = defaultValueArg step 1
        step + 1
""",
        definition
    )

    Assert.Equal(
        """
module Callers

let a = Definition.Counter.Next()
let b = Definition.Counter.Next(?step = ValueSome 2)
""",
        callers
    )

    assertCompilesAsProject definition callers

[<Fact>]
let ``Converting to a struct optional parameter converts optional arguments at the end of a chain of projects`` () =
    let create (name: string) (file: SyntheticSourceFile) (dependencies: SyntheticProject list) =
        { SyntheticProject.Create(name, file) with
            AutoAddModules = false
            DependsOn = dependencies
        }

    // The design-time build passes a transitive reference to the compiler too, so VS wires it as a project reference.
    let chain (definition: string) (callers: string) =
        let library = create "Library" (fileOf "Definition" definition) []
        let bridge = create "Bridge" (fileOf "Bridge" "module Bridge\n") [ library ]
        let app = create "App" (fileOf "Callers" callers) [ bridge; library ]
        struct (library, app)

    let struct (library, app) = chain counterDefinition counterCallers
    let struct (solution, _) = RoslynTestHelpers.CreateMultiProjectSolution app
    use _ = new TestContext(solution)

    let operation =
        (actionsIn (documentOf solution library "Definition") "step:"
         |> Seq.find (hasTitle structTitle))
            .GetOperationsAsync(CancellationToken.None)
        |> GetTaskResult
        |> Seq.exactlyOne

    let changed = (operation :?> ApplyChangesOperation).ChangedSolution
    let definition = textOf (documentOf changed library "Definition")
    let callers = textOf (documentOf changed app "Callers")

    Assert.Contains("Definition.Counter.Next(?step = ValueSome 2)", callers)

    let struct (converted, convertedApp) = chain definition callers
    let struct (compiled, _) = RoslynTestHelpers.CreateMultiProjectSolution convertedApp
    use _ = new TestContext(compiled)

    assertNoErrors (documentOf compiled converted "Definition")
    assertNoErrors (documentOf compiled convertedApp "Callers")

[<Theory>]
[<InlineData("--langversion:9.0", false)>]
[<InlineData("--langversion:10.0", true)>]
let ``Struct optional parameter is offered only when every dependent F# project supports it``
    (dependentLangVersion: string, isOffered: bool)
    =
    let library =
        { SyntheticProject.Create("Library", fileOf "Definition" counterDefinition) with
            AutoAddModules = false
        }

    let app =
        { SyntheticProject.Create("App", fileOf "Callers" counterCallers) with
            AutoAddModules = false
            DependsOn = [ library ]
            OtherOptions = [ dependentLangVersion ]
        }

    let struct (solution, _) = RoslynTestHelpers.CreateMultiProjectSolution app
    use _ = new TestContext(solution)

    let titles =
        actionsIn (documentOf solution library "Definition") "step:" |> titlesOf

    Assert.Equal<string list>(
        [
            fsharpTitle
            if isOffered then
                structTitle
        ],
        titles
    )
