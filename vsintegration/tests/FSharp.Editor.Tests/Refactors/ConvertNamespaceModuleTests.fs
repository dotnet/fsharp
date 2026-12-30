module FSharp.Editor.Tests.Refactors.ConvertNamespaceModuleTests

open System
open System.Threading

open Microsoft.CodeAnalysis.CodeActions
open Microsoft.CodeAnalysis.CodeRefactorings
open Microsoft.CodeAnalysis.Text

open Microsoft.VisualStudio.FSharp.Editor
open Microsoft.VisualStudio.FSharp.Editor.CancellableTasks

open Xunit

open FSharp.Compiler.Diagnostics

open FSharp.Editor.Tests.Helpers
open FSharp.Editor.Tests.Refactors.RefactorTestFramework

let private caretAt (code: string) (marker: string) =
    code.IndexOf(marker, StringComparison.Ordinal)

let private refactored (code: string) (marker: string) =
    use context = TestContext.CreateWithCode code

    let document =
        tryRefactor code (caretAt code marker) context (new FSharpConvertNamespaceModuleRefactoring())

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
    tryGetRefactoringActions code (caretAt code marker) context (new FSharpConvertNamespaceModuleRefactoring())

let private nestedHelpers =
    "namespace My.Company\n\n/// Utilities.\n[<AutoOpen; RequireQualifiedAccess>]\nmodule private Helpers =\n    let inline twice x = x + x\n    let banner = \"\"\"\n  not\n    touched\"\"\"\n"

let private rootHelpers =
    "/// Utilities.\n[<AutoOpen; RequireQualifiedAccess>]\nmodule private My.Company.Helpers\nlet inline twice x = x + x\nlet banner = \"\"\"\n  not\n    touched\"\"\"\n"

[<Theory>]
[<InlineData("namespace")>]
[<InlineData("module")>]
let ``Namespace with a single nested module converts to a root module`` (marker: string) =
    Assert.Equal(rootHelpers, refactored nestedHelpers marker)

[<Fact>]
let ``Root module converts to a namespace with a nested module`` () =
    Assert.Equal(nestedHelpers, refactored rootHelpers "module")

[<Theory>]
[<InlineData("namespace A.B\n\nmodule C =\n#if ALT\n    let text = \"\"\"first\n    preserved\n    last\"\"\"\n#endif\n    let x = 1\n",
             "namespace",
             "module A.B.C\n#if ALT\nlet text = \"\"\"first\n    preserved\n    last\"\"\"\n#endif\nlet x = 1\n")>]
[<InlineData("module A.B.C\n#if ALT\nlet text = \"\"\"first\n    preserved\n    last\"\"\"\n#endif\nlet x = 1\n",
             "module",
             "namespace A.B\n\nmodule C =\n    #if ALT\n    let text = \"\"\"first\n    preserved\n    last\"\"\"\n    #endif\n    let x = 1\n")>]
[<InlineData("namespace A.B\n\nmodule C =\n#if ALT\n    let text = \"\"\"first\n#if INNER\n    preserved\n#endif\n    last\"\"\"\n#endif\n    let x = 1\n",
             "namespace",
             "module A.B.C\n#if ALT\nlet text = \"\"\"first\n#if INNER\n    preserved\n#endif\n    last\"\"\"\n#endif\nlet x = 1\n")>]
[<InlineData("module A.B.C\n#if ALT\nlet text = \"\"\"first\n#if INNER\n    preserved\n#endif\n    last\"\"\"\n#endif\nlet x = 1\n",
             "module",
             "namespace A.B\n\nmodule C =\n    #if ALT\n    let text = \"\"\"first\n#if INNER\n    preserved\n#endif\n    last\"\"\"\n    #endif\n    let x = 1\n")>]
let ``Lines inside a multi-line string in an inactive branch are not re-indented`` (before: string, marker: string, after: string) =
    Assert.Equal(after, refactored before marker)

[<Theory>]
[<InlineData("namespace A.B\n\nmodule C =\n    [<System.Obsolete(\"\"\"a\n    b\"\"\")>]\n    let x = 1\n",
             "namespace",
             "module A.B.C\n[<System.Obsolete(\"\"\"a\n    b\"\"\")>]\nlet x = 1\n")>]
[<InlineData("module A.B.C\n[<System.Obsolete(\"\"\"a\nb\"\"\")>]\nlet x = 1\n",
             "module",
             "namespace A.B\n\nmodule C =\n    [<System.Obsolete(\"\"\"a\nb\"\"\")>]\n    let x = 1\n")>]
let ``Lines inside a multi-line string in an attribute argument are not re-indented`` (before: string, marker: string, after: string) =
    Assert.Equal(after, refactored before marker)

[<Theory>]
[<InlineData("""
namespace rec A.B

module C =
    let a = 1
""",
             """
module rec A.B.C
let a = 1
""")>]
[<InlineData("""
namespace A.B

module rec C =
    let a = 1
""",
             """
module rec A.B.C
let a = 1
""")>]
[<InlineData("""
namespace rec A.B

module rec C =
    let a = 1
""",
             """
module rec A.B.C
let a = 1
""")>]
[<InlineData("""
namespace A.B

// Helpers for B.
module C =
    let x = 1
""",
             """
// Helpers for B.
module A.B.C
let x = 1
""")>]
[<InlineData("""
namespace A.B

module C =
    let x = 1
#if DEBUG
    let y = 2
#endif
""",
             """
module A.B.C
let x = 1
#if DEBUG
let y = 2
#endif
""")>]
[<InlineData("namespace A.B\r\n\r\nmodule C =\r\n    let x = 1\r\n", "module A.B.C\r\nlet x = 1\r\n")>]
[<InlineData("""
namespace A.B

open System

module C =
    let x = 1
""",
             """
module A.B.C

open System

let x = 1
""")>]
[<InlineData("""
namespace A.B

open System
open System.Text

module C =
    let x = 1
""",
             """
module A.B.C

open System
open System.Text

let x = 1
""")>]
[<InlineData("""
namespace A.B

open System

/// Doc.
module C =
    let x = 1
""",
             """
/// Doc.
module A.B.C

open System

let x = 1
""")>]
[<InlineData("""
namespace A.B

// Opens move under the header.
open System
open System.Text

module C =
    let x = 1
""",
             """
// Opens move under the header.
module A.B.C

open System
open System.Text

let x = 1
""")>]
[<InlineData("""
namespace A.B

open System // explanation
open System.Text

module C =
    let x = 1
""",
             """
module A.B.C

open System // explanation
open System.Text

let x = 1
""")>]
[<InlineData("""
namespace A.B

open System

[<AutoOpen; RequireQualifiedAccess>]
module C =
    let x = 1
""",
             """
[<AutoOpen; RequireQualifiedAccess>]
module A.B.C

open System

let x = 1
""")>]
[<InlineData("""
namespace A.B

open System.ComponentModel

[<System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)>]
[<CompilationRepresentation(CompilationRepresentationFlags.ModuleSuffix)>]
module C =
    let x = 1
""",
             """
[<System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)>]
[<CompilationRepresentation(CompilationRepresentationFlags.ModuleSuffix)>]
module A.B.C

open System.ComponentModel

let x = 1
""")>]
[<InlineData("""
namespace A.B

open System

[<CompilerMessage("Not for " + "general use.", 9999, IsHidden = true)>]
module C =
    let x = 1
""",
             """
[<CompilerMessage("Not for " + "general use.", 9999, IsHidden = true)>]
module A.B.C

open System

let x = 1
""")>]
[<InlineData("namespace A.B\n\nopen System\n\nmodule C =\n    module System =\n        let y = 2\n\n    let x = 1\n",
             "module A.B.C\n\nopen System\n\nmodule System =\n    let y = 2\n\nlet x = 1\n")>]
let ``Nested module converts to a root module`` (before: string, after: string) =
    Assert.Equal(after, refactored before "namespace")

[<Theory>]
[<InlineData("""
module A.B.C

let x = 1
""",
             """
namespace A.B

module C =

    let x = 1
""")>]
[<InlineData("""
module rec A.B.C
let a = 1
""",
             """
namespace A.B

module rec C =
    let a = 1
""")>]
[<InlineData("""
module [<AutoOpen>] internal A.B.C
let x = 1
""",
             """
namespace A.B

module [<AutoOpen>] internal C =
    let x = 1
""")>]
[<InlineData("""
module ``A-B``.C // header
let x = 1
""",
             """
namespace ``A-B``

module C = // header
    let x = 1
""")>]
[<InlineData("module A.B.C\r\nlet x = 1\r\n", "namespace A.B\r\n\r\nmodule C =\r\n    let x = 1\r\n")>]
[<InlineData("""
module A.B
let x = 1
""",
             """
namespace A

module B =
    let x = 1
""")>]
let ``Root module converts to a nested module`` (before: string, after: string) =
    Assert.Equal(after, refactored before "module")

[<Fact>]
let ``Converting to a nested module and back restores the root module`` () =
    let original =
        """
module A.B.C

let x = 1
"""

    Assert.Equal(original, refactored (refactored original "module") "namespace")

[<Theory>]
[<InlineData("""
namespace A.B

module C =
    let x = 1

module D =
    let y = 2
""",
             "namespace")>]
[<InlineData("""
namespace A.B

type T = int
""",
             "namespace")>]
[<InlineData("""
namespace global

module C =
    let x = 1
""",
             "namespace")>]
[<InlineData("""
module C

let x = 1
""",
             "module")>]
[<InlineData("""
namespace A.B

module C = begin
    let x = 1
end
""",
             "namespace")>]
[<InlineData("""
namespace A.B // B

module C =
    let x = 1
""",
             "namespace")>]
[<InlineData("""
namespace A.B

module C =
    let x = 1
""",
             "let")>]
[<InlineData("""
module A.B.C

let x = 1
""",
             "let")>]
[<InlineData("""
namespace A.B

module C =
""",
             "namespace")>]
[<InlineData("""
namespace A.B

module C =
    let x = 1

open System
""",
             "namespace")>]
[<InlineData("""
namespace A.B

open System

type T = int

module C =
    let x = 1
""",
             "namespace")>]
[<InlineData("""
namespace A.B

#if ALT
type T = int
#endif

module C =
    let x = 1
""",
             "namespace")>]
[<InlineData("""
namespace A.B

#if ALT
open System
#endif

module C =
    let x = 1
""",
             "namespace")>]
[<InlineData("""
namespace A.B

open System (* explanation *)

module C =
    let x = 1
""",
             "namespace")>]
[<InlineData("""
namespace A.B

open System.ComponentModel

[<EditorBrowsable(EditorBrowsableState.Never)>]
module C =
    let x = 1
""",
             "namespace")>]
[<InlineData("""
namespace
module C =
    let x = 1
""",
             "namespace")>]
[<InlineData("""
namespace A.
    B

module C =
    let x = 1
""",
             "namespace")>]
[<InlineData("namespace A.B\n\nopen System\n(* explanation\n*) open System.Text\n\nmodule C =\n    let x = 1\n", "namespace")>]
[<InlineData("namespace A.B\n\nmodule C =\n    let x = 1\n#if ALT\ntype T = int\n#endif\n", "namespace")>]
[<InlineData("namespace A.B\n\nmodule C =\n    let x = 1\n#if ALT\nmodule D =\n    let y = 2\n#endif\n", "namespace")>]
[<InlineData("#if ALT\n[<AutoOpen>]\n#endif\nmodule A.B.C\n\nlet x = 1\n", "module")>]
[<InlineData("namespace A.B\n\nopen System\n\nmodule rec C =\n    [<RequireQualifiedAccess>]\n    module System =\n        let y = 2\n\n    let x = 1\n",
             "namespace")>]
[<InlineData("namespace rec A.B\n\nopen System\n\nmodule C =\n    type System =\n        { Y: int }\n\n    let x = 1\n", "namespace")>]
[<InlineData("namespace rec A\n\nopen X\n\nmodule M =\n    [<AutoOpen>]\n    module Inner =\n        module X =\n            let y = 2\n\n    let x = 1\n",
             "namespace")>]
let ``No action`` (code: string, marker: string) = Assert.Empty(actionsAt code marker)

[<Fact>]
let ``No action when the file has a signature`` () =
    let code =
        """
namespace A.B

module C =
    let x = 1
"""

    let signature =
        """
namespace A.B

module C =
    val x: int
"""

    let document = RoslynTestHelpers.GetFsiAndFsDocuments signature code |> Seq.last
    let actions = ResizeArray<CodeAction>()

    let context =
        CodeRefactoringContext(document, TextSpan(caretAt code "namespace", 1), (fun action -> actions.Add action), CancellationToken.None)

    (new FSharpConvertNamespaceModuleRefactoring()).ComputeRefactoringsAsync(context).GetAwaiter().GetResult()

    Assert.False(document.IsFSharpSignatureFile)
    Assert.Empty(actions)
