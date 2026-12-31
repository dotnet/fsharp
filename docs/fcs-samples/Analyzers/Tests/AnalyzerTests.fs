module AnalyzerTests

open FSharp.Analyzers.Testing
open Xunit

let private program expression = "module Example\nlet value x a b = " + expression

[<Fact>]
let ``Reports a Boolean if expression`` () =
    Analyzer.Verify(program "{|SMPL0001:if a then true else false|}")

[<Theory>]
[<InlineData("if a then true else false", "(a : global.System.Boolean)")>]
[<InlineData("x && if a || b then true else false", "x && (a || b : global.System.Boolean)")>]
let ``Fixes a Boolean if expression`` before after =
    Analyzer.VerifyFix(program before, program after, title = "Use the condition")

[<Theory>]
// The value restriction rejects a cell that the fix made generic.
[<InlineData("let cell = ref (fun a -> $)")>]
// Code can redefine bool.
[<InlineData("type bool = int\nlet value a = $\nlet check = value true")>]
let ``The fix keeps the condition Boolean`` (template: string) =
    let source (body: string) = "module Example\n" + template.Replace("$", body)
    Analyzer.VerifyFix(source "if a then true else false", source "(a : global.System.Boolean)", title = "Use the condition")

[<Theory>]
[<InlineData("if a then false else true")>]
[<InlineData("if a then false elif b then true else false")>]
[<InlineData("<@ if a then true else false @>")>]
[<InlineData("\n    if a then\n#if DEBUG\n        true\n#else\n        true\n#endif\n    else\n        false")>]
[<InlineData("if a then 1 else 0")>]
[<InlineData("if a then true else true")>]
let ``Ignores other if expressions`` expression =
    Analyzer.Verify(program expression)

[<Fact>]
let ``Ignores an if recovered by the parser`` () =
    Analyzer.Verify(program "{|FS0589:if|} a")

[<Fact>]
let ``Reports List.head`` () =
    Analyzer.Verify "module Example\nlet first = {|SMPL0002:List.head [ 1 ]|}"

[<Fact>]
let ``Editorconfig can suppress the Boolean if rule`` () =
    TestProject.ofSource (program "if a then true else false")
    |> TestProject.withEditorConfig "[*.fs]\ndotnet_diagnostic.SMPL0001.severity = none"
    |> Analyzer.Verify
