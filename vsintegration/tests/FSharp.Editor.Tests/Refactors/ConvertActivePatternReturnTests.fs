module FSharp.Editor.Tests.Refactors.ConvertActivePatternReturnTests

open System
open System.Threading

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CodeActions
open Microsoft.CodeAnalysis.CodeRefactorings
open Microsoft.CodeAnalysis.Text

open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks

open Xunit

open FSharp.Compiler.Diagnostics

open FSharp.Test.ProjectGeneration
open FSharp.Editor.Tests.Helpers
open FSharp.Editor.Tests.Refactors.RefactorTestFramework

let private caretAt (code: string) (marker: string) =
    code.IndexOf(marker, StringComparison.Ordinal)

let private refactored (code: string) (marker: string) =
    use context = TestContext.CreateWithCode code

    let document =
        tryRefactor code (caretAt code marker) context (new FSharpConvertActivePatternReturnRefactoring())

    let _, checkResults =
        document.GetFSharpParseAndCheckResultsAsync "test"
        |> CancellableTask.runSynchronouslyWithoutCancellation

    Assert.Empty(
        checkResults.Diagnostics
        |> Array.filter (fun diagnostic -> diagnostic.Severity = FSharpDiagnosticSeverity.Error)
    )

    (document.GetTextAsync() |> GetTaskResult).ToString()

let private actionsAt (code: string) (marker: string) =
    use context = TestContext.CreateWithCode code
    tryGetRefactoringActions code (caretAt code marker) context (new FSharpConvertActivePatternReturnRefactoring())

let private evenOption =
    """
module M

let (|Even|_|) x = if x % 2 = 0 then Some () else None
"""

let private evenStruct =
    """
module M

[<return: Struct>]
let (|Even|_|) x = if x % 2 = 0 then ValueSome () else ValueNone
"""

let private localEven =
    """
module M

let f v =
    let (|Even|_|) x = if x % 2 = 0 then Some () else None
    match v with
    | Even -> 1
    | _ -> 0
"""

[<Theory>]
[<InlineData("""
module M

let (|Positive|_|) x =
    match x with
    | v when v > 0 -> Some v
    | _ -> None
""",
             "(|Positive",
             """
module M

[<return: Struct>]
let (|Positive|_|) x =
    match x with
    | v when v > 0 -> ValueSome v
    | _ -> ValueNone
""")>]
[<InlineData("""
module M

let (|Int|_|) (s: string) =
    if s.Length = 0 then failwith "empty"
    else
        try Some(int s) with _ -> None
""",
             "(|Int",
             """
module M

[<return: Struct>]
let (|Int|_|) (s: string) =
    if s.Length = 0 then failwith "empty"
    else
        try ValueSome(int s) with _ -> ValueNone
""")>]
[<InlineData("""
module M

[<return: Struct>]
let (|P|_|) (x: int) : ValueOption<int> = ValueSome x
""",
             "(|P",
             """
module M

let (|P|_|) (x: int) : Option<int> = Some x
""")>]
[<InlineData("""
module M

let (|P|_|) (x: int) : Option<int> = Some x
""",
             "(|P",
             """
module M

[<return: Struct>]
let (|P|_|) (x: int) : ValueOption<int> = ValueSome x
""")>]
[<InlineData("""
module M

let (|Even|_|) (x: int) : unit option = if x % 2 = 0 then Some () else None
""",
             "(|Even",
             """
module M

[<return: Struct>]
let (|Even|_|) (x: int) : unit voption = if x % 2 = 0 then ValueSome () else ValueNone
""")>]
[<InlineData("""
module M

let f v =
    let (|Even|_|) x = if x % 2 = 0 then Some () else None
    match v with
    | Even -> 1
    | _ -> 0
""",
             "(|Even",
             """
module M

let f v =
    let (|Even|_|) x = if x % 2 = 0 then ValueSome () else ValueNone
    match v with
    | Even -> 1
    | _ -> 0
""")>]
[<InlineData("""
module M

[<CompiledName("EvenPattern")>]
let (|Even|_|) x = if x % 2 = 0 then Some () else None
""",
             "(|Even",
             """
module M

[<CompiledName("EvenPattern")>]
[<return: Struct>]
let (|Even|_|) x = if x % 2 = 0 then ValueSome () else ValueNone
""")>]
[<InlineData("""
module M

let rec (|A|_|) x = if x > 0 then Some () else None
and (|B|_|) x = if x < 0 then Some () else None
""",
             "(|B",
             """
module M

let rec (|A|_|) x = if x > 0 then Some () else None
and [<return: Struct>] (|B|_|) x = if x < 0 then ValueSome () else ValueNone
""")>]
[<InlineData("""
module M

let (|Even|_|) x = if x % 2 = 0 then ``Some`` () else ``None``
""",
             "(|Even",
             """
module M

[<return: Struct>]
let (|Even|_|) x = if x % 2 = 0 then ValueSome () else ValueNone
""")>]
let ``Option-returning active pattern converts to a struct one`` (before: string, marker: string, after: string) =
    Assert.Equal(after, refactored before marker)

[<Fact>]
let ``No action when the annotation would name another Option`` () =
    let code =
        """
module M

type Option<'T> = 'T list Microsoft.FSharp.Core.option

[<return: Struct>]
let (|P|_|) (x: int) : ValueOption<int> = ValueSome x
"""

    Assert.Empty(actionsAt code "(|P")

[<Fact>]
let ``Option-returning active pattern gets the attribute on its own line`` () =
    Assert.Equal(evenStruct, refactored evenOption "(|Even")

[<Theory>]
[<InlineData("""
module M

let (|Even|_|) (x: int) : unit voption = if x % 2 = 0 then ValueSome () else ValueNone
""",
             """
module M

let (|Even|_|) (x: int) : unit option = if x % 2 = 0 then Some () else None
""")>]
[<InlineData("""
module M

[<return: Struct>] let (|Even|_|) x = if x % 2 = 0 then ValueSome () else ValueNone
""",
             """
module M

let (|Even|_|) x = if x % 2 = 0 then Some () else None
""")>]
[<InlineData("""
module M

[<CompiledName("EvenPattern"); return: Struct>]
let (|Even|_|) x = if x % 2 = 0 then ValueSome () else ValueNone
""",
             """
module M

[<CompiledName("EvenPattern")>]
let (|Even|_|) x = if x % 2 = 0 then Some () else None
""")>]
[<InlineData("""
module M

let (|Even|_|) x = if x % 2 = 0 then ``ValueSome`` () else ``ValueNone``
""",
             """
module M

let (|Even|_|) x = if x % 2 = 0 then Some () else None
""")>]
[<InlineData("""
module M

[<
    return: Struct
>]
let (|Even|_|) x = if x % 2 = 0 then ValueSome () else ValueNone
""",
             """
module M

let (|Even|_|) x = if x % 2 = 0 then Some () else None
""")>]
[<InlineData("""
module M

type StructAttribute() =
    inherit System.Attribute()

[<return: Struct>]
let (|Even|_|) x = if x % 2 = 0 then ValueSome () else ValueNone
""",
             """
module M

type StructAttribute() =
    inherit System.Attribute()

[<return: Struct>]
let (|Even|_|) x = if x % 2 = 0 then Some () else None
""")>]
let ``Struct active pattern converts to an option-returning one`` (before: string, after: string) =
    Assert.Equal(after, refactored before "(|Even")

[<Theory>]
[<InlineData("""
module M

let (|Positive|_|) x =
    match x with
    | v when v > 0 -> Some v
    | _ -> None
""",
             "(|Positive")>]
[<InlineData("""
module M

[<CompiledName("EvenPattern")>]
let (|Even|_|) x = if x % 2 = 0 then Some () else None
""",
             "(|Even")>]
[<InlineData("""
module M

let rec (|A|_|) x = if x > 0 then Some () else None
and (|B|_|) x = if x < 0 then Some () else None
""",
             "(|B")>]
let ``Converting to struct and back restores the active pattern`` (original: string, marker: string) =
    Assert.Equal(original, refactored (refactored original marker) marker)

[<Fact>]
let ``Converting to struct and back restores module-level and local active patterns`` () =
    Assert.Equal(evenOption, refactored (refactored evenOption "(|Even") "(|Even")
    Assert.Equal(localEven, refactored (refactored localEven "(|Even") "(|Even")

[<Fact>]
let ``Title names the target return kind`` () =
    Assert.Equal("Use struct return for active pattern", (actionsAt evenOption "(|Even" |> Seq.exactlyOne).Title)
    Assert.Equal("Use option return for active pattern", (actionsAt evenStruct "(|Even" |> Seq.exactlyOne).Title)

[<Theory>]
[<InlineData("""
module M

let (|Even|Odd|) x = if x % 2 = 0 then Even else Odd
""",
             "(|Even")>]
[<InlineData("""
module M

let (|A|B|_|) x = if x > 0 then Some () else None
""",
             "(|A")>]
[<InlineData("""
module M

let (|Positive|_|) x = Some x |> Option.filter (fun v -> v > 0)
""",
             "(|Positive")>]
[<InlineData("""
module M

let (|Even|_|) x = x % 2 = 0
""",
             "(|Even")>]
[<InlineData("""
module M

let (|Never|_|) (x: int) : unit option = failwith "never"
""",
             "(|Never")>]
[<InlineData("""
module M

let (|Even|_|) x = if x % 2 = 0 then Some () else ValueNone
""",
             "(|Even")>]
[<InlineData("""
module M

let (|Even|_|) x = if x % 2 = 0 then Some () else None
""",
             "Some")>]
[<InlineData("""
module M

let even x = if x % 2 = 0 then Some () else None
""",
             "even")>]
[<InlineData("""
module M

let (|Even|_|) x : int list = if x % 2 = 0 then Some () else None
""",
             "(|Even")>]
[<InlineData("""
module M

let Some x = Some (x + 1)
let (|P|_|) x = Some x
printfn "%d" (match 1 with P x -> x | _ -> -1)
""",
             "(|P")>]
[<InlineData("""
module M

let failwith (_: string) = Some 0
let (|P|_|) x = if x > 0 then Some x else failwith "negative"
""",
             "(|P")>]
[<InlineData("""
module M

let ValueSome x = ValueSome (x + 10)
let (|P|_|) x = Some x
printfn "%d" (match 1 with P x -> x | _ -> -1)
""",
             "(|P")>]
[<InlineData("""
module M

let Some x = ValueSome (x + 10)
let (|P|_|) x = ValueSome x
printfn "%d" (match 1 with P x -> x | _ -> -1)
""",
             "(|P")>]
[<InlineData("""
module M

type option<'T> = 'T list Microsoft.FSharp.Core.option
let (|P|_|) x : int option = Some [x]
printfn "%A" (match 1 with P xs -> xs | _ -> [])
""",
             "(|P")>]
[<InlineData("""
module M

type StructAttribute() =
    inherit System.Attribute()

let (|P|_|) x = if x > 0 then Some x else None
""",
             "(|P")>]
[<InlineData("""
module M

let (|P|_|) x = Some x
let result: int option = (|P|_|) 1
printfn "%A" result
""",
             "(|P")>]
[<InlineData("""
module M

type voption<'T> = 'T list Microsoft.FSharp.Core.voption
let (|P|_|) (x: int) : int option = Some x
""",
             "(|P")>]
[<InlineData("""
module M

type voption<'T> = 'T list Microsoft.FSharp.Core.voption
let (|P|_|) x : int option = Some x
""",
             "(|P")>]
[<InlineData("""
module M

type option<'T> = 'T list Microsoft.FSharp.Core.option
[<return: Struct>]
let (|P|_|) (x: int) : int voption = ValueSome x
""",
             "(|P")>]
let ``No action`` (code: string, marker: string) = Assert.Empty(actionsAt code marker)

[<Fact>]
let ``Local active pattern is not converted to struct before F# 9`` () =
    use context =
        new TestContext(RoslynTestHelpers.CreateSolution(localEven, extraFSharpProjectOtherOptions = [| "--langversion:8.0" |]))

    Assert.Empty(
        tryGetRefactoringActions localEven (caretAt localEven "(|Even") context (new FSharpConvertActivePatternReturnRefactoring())
    )

[<Fact>]
let ``No action when the file has a signature`` () =
    let signature =
        """
module M

val (|Even|_|): int -> unit option
"""

    let document =
        RoslynTestHelpers.GetFsiAndFsDocuments signature evenOption |> Seq.last

    let actions = ResizeArray<CodeAction>()

    let context =
        CodeRefactoringContext(
            document,
            TextSpan(caretAt evenOption "(|Even", 1),
            (fun action -> actions.Add action),
            CancellationToken.None
        )

    (new FSharpConvertActivePatternReturnRefactoring()).ComputeRefactoringsAsync(context).GetAwaiter().GetResult()

    Assert.False(document.IsFSharpSignatureFile)
    Assert.Empty(actions)

[<Theory>]
[<InlineData("module Aliases\n\nmodule Value =\n    type voption<'T> = 'T list Microsoft.FSharp.Core.voption\n",
             "module B\n\nopen Aliases.Value\n\nlet (|P|_|) (x: int) : int option = Some x\n",
             false,
             "|P",
             false,
             TestDisplayName = "Imported alias with the name of the written type")>]
[<InlineData("module Aliases\n\nmodule Value =\n    type voption<'T> = 'T list Microsoft.FSharp.Core.voption\n",
             "module B\n\nlet (|P|_|) (x: int) : int option = Some x\n",
             false,
             "|P",
             true,
             TestDisplayName = "Alias that is not imported")>]
[<InlineData("module A\n\nlet (|Even|_|) x = if x % 2 = 0 then Some () else None\n",
             "module B\n\nlet result: unit option = A.(|Even|_|) 2\n",
             true,
             "|Even",
             false,
             TestDisplayName = "Pattern used as a function in another file")>]
[<InlineData("module A\n\nlet (|Even|_|) x = if x % 2 = 0 then Some () else None\n",
             "module B\n\nlet result: unit option = A.(| Even |_|) 2\n",
             true,
             "|Even",
             false,
             TestDisplayName = "Pattern used as a function with spaces in its name")>]
[<InlineData("module A\n\nlet (|Even|_|) x = if x % 2 = 0 then Some () else None\n",
             "module B\n\nlet f v =\n    match v with\n    | A.Even -> 1\n    | _ -> 0\n",
             true,
             "|Even",
             true,
             TestDisplayName = "Pattern only matched in another file")>]
let ``Conversion follows the other files of the project``
    (first: string, second: string, actOnFirst: bool, marker: string, isOffered: bool)
    =
    let project =
        { SyntheticProject.Create(
              { sourceFile "First" [] with
                  Source = first
              },
              { sourceFile "Second" [ "First" ] with
                  Source = second
              }
          ) with
            AutoAddModules = false
        }

    let solution, _ = RoslynTestHelpers.CreateSolution project
    use context = new TestContext(solution)
    let documents = (Seq.exactlyOne context.Solution.Projects).Documents |> Seq.toList
    let document = if actOnFirst then documents[0] else documents[1]
    let source = if actOnFirst then first else second
    let actions = ResizeArray<CodeAction>()

    let refactoringContext =
        CodeRefactoringContext(document, TextSpan(source.IndexOf(marker, StringComparison.Ordinal), 1), actions.Add, CancellationToken.None)

    (new FSharpConvertActivePatternReturnRefactoring()).ComputeRefactoringsAsync(refactoringContext).GetAwaiter().GetResult()

    Assert.Equal((if isOffered then 1 else 0), actions.Count)

// Its comment would reach the F# checker, and cancel the refactoring, if documents of every language were checked.
[<Theory>]
[<InlineData("", true)>]
[<InlineData("[<CompiledName(\"EvenPattern\")>]\n", false)>]
let ``A C# dependent stops only the conversion of a pattern it can call`` (attribute: string, isOffered: bool) =
    let code =
        "module M\n\n"
        + attribute
        + "let (|Even|_|) x = if x % 2 = 0 then Some () else None\n"

    use context = TestContext.CreateWithCode code
    let fsharp = context.Solution.Projects |> Seq.exactlyOne
    let csharpId = ProjectId.CreateNewId()

    let solution =
        context.Solution
            .AddProject(ProjectInfo.Create(csharpId, VersionStamp.Create(), "CSharp", "CSharp", LanguageNames.CSharp))
            .AddProjectReference(csharpId, ProjectReference fsharp.Id)
            .AddDocument(DocumentId.CreateNewId csharpId, "Use.cs", SourceText.From "// (|Even|_|) is M.EvenPattern here")

    let document = solution.GetProject(fsharp.Id).Documents |> Seq.exactlyOne
    let actions = ResizeArray<CodeAction>()

    let refactoringContext =
        CodeRefactoringContext(document, TextSpan(caretAt code "(|Even", 1), actions.Add, CancellationToken.None)

    (new FSharpConvertActivePatternReturnRefactoring()).ComputeRefactoringsAsync(refactoringContext).GetAwaiter().GetResult()

    Assert.Equal((if isOffered then 1 else 0), actions.Count)
