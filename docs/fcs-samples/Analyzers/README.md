# Write, test and ship an F# analyzer

## Write a rule

Target `netstandard2.0`. Add one package to the [analyzer project](Author/FSharp.Sample.Analyzers.fsproj):

```xml
<PackageReference Include="FSharp.Analyzers.Authoring" Version="0.9.0" />
```

In [Analyzer.fs](Author/Analyzer.fs), a public `[<AnalyzerExport>]` function returns the rules.
`SMPL0001` simplifies `if c then true else false` to `(c)`.
Parentheses preserve grouping when the edit sits inside a larger expression.
The rule skips `elif` branches, quotations and spans with `#if` or `#nowarn` lines.
There the edit would break the outer `if`, change the quoted tree or drop a directive.
It does not offer `not (c)` for the reversed form, because code can redefine `not`.

```fsharp
open FSharp.Analyzers

let private simplifyBooleanIf =
    rule "SMPL0001" {
        title "Simplify a Boolean if"

        onSyntax (fun (c: Context<ISynExprIfThenElse>) ->
            let node = c.Node

            match node.ThenExpr, node.ElseExpr with
            | SynExpr.Const thenExpr, Some(SynExpr.Const elseExpr) ->
                match thenExpr.Constant, elseExpr.Constant with
                | SynConst.Bool thenValue, SynConst.Bool elseValue when
                    thenValue.Item
                    && not elseValue.Item
                    && not (node.IsElif || node.IsFromErrorRecovery || Syntax.containsDirectives node)
                    && not (Syntax.ancestors node |> Seq.exists (fun parent -> parent :? ISynExprQuote))
                    ->
                    // The annotation keeps the condition Boolean when only the if constrained its type.
                    // Generated code names the type by a path that code cannot redefine.
                    let edit = { Span = c.Span; NewText = $"({node.IfExpr.SourceText} : global.System.Boolean)" }

                    let diagnostic =
                        Diagnostic.create c.Span "Return the condition instead of a Boolean if expression."
                        |> Diagnostic.withFix "Use the condition" [ edit ]

                    c.Emit diagnostic
                | _ -> ()
            | _ -> ())
    }
```

`SMPL0002` uses `onTyped` to report calls to `List.head` at info severity.

## Test it

In the [xUnit v3 project](Tests/Tests.fsproj), reference the analyzer and the test helper:

```xml
<ProjectReference Include="..\Author\FSharp.Sample.Analyzers.fsproj" />
<PackageReference Include="FSharp.Analyzers.Testing" Version="0.9.0" />
<PackageReference Include="xunit.v3" Version="3.2.2" />
```

Set `test.runner` to `Microsoft.Testing.Platform` in `global.json`.
Mark an expected span with `{|ID:text|}`:

```fsharp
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
```

```powershell
dotnet test --project Tests\Tests.fsproj
```

The test runner finds the analyzer in its output folder. For more than one analyzer,
select one with `TestProject.withAnalyzer`. `VerifyFix` rejects compiler errors in the
fixed code even if the texts match. See the [tests](Tests/AnalyzerTests.fs)
for cases that must produce no findings and an `.editorconfig` test.

## Debug it

Set a breakpoint on `c.Emit` in [Analyzer.fs](Author/Analyzer.fs). In Visual Studio,
choose **Debug Test** in Test Explorer. Or launch this command under a .NET
debugger after a Debug build:

```powershell
dotnet Tests\bin\Debug\net11.0\Tests.dll -method "*Reports a Boolean if expression*"
```

The test loads the analyzer next to the test assembly and its debug symbols.

## Try it in a project

Use the project as an analyzer in [Consumer.fsproj](Consumer/Consumer.fsproj):

```xml
<ProjectReference Include="..\Author\FSharp.Sample.Analyzers.fsproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
```

With the F# analyzer targets, `dotnet build Consumer -v:n` shows warning `SMPL0001` and info `SMPL0002`.

## Ship it

```powershell
dotnet pack Author -c Release
```

[Authoring targets](../../../src/FSharp.Analyzers.Authoring/README.md) pack the analyzer
and its private DLL dependencies under `analyzers/dotnet/fs`. They omit the host's
Contracts and FSharp.Core, add no `lib` assets, and mark the package `DevelopmentDependency`.

Contracts `0.9.x` can break between releases. From `1.0`, `1.x` only adds API and keeps
assembly version `1.0.0.0`. Keep Contracts and FSharp.Core compatible with your oldest host.

.NET SDK 12 or later loads the published package's F# analyzer assets:

```xml
<PackageReference Include="FSharp.Sample.Analyzers" Version="1.0.0" />
```

Set `ExcludeAssets="analyzers"` on the reference to skip those assets.

## Configure

```editorconfig
[*.fs]
dotnet_diagnostic.SMPL0001.severity = error
dotnet_diagnostic.SMPL0002.severity = none
```

Use `NoWarn`, `WarnOn`, or `WarningsAsErrors` for project warning controls.
Set `RunAnalyzers=false` to turn off all analyzers.
See [BannedApi](../../../src/FSharp.Analyzers.BannedApi) for options, additional files
and configured rules. See [PublicApi](../../../src/FSharp.Analyzers.PublicApi) for
signature checks and fixes that edit additional files.

## Run with this repository's compiler

Only this checkout needs `Directory.Build.props`. From the repository root in PowerShell:

```powershell
$sample = 'docs\fcs-samples\Analyzers'
$env:BUILDING_USING_DOTNET = 'true'
.\eng\common\dotnet.ps1 --info
$pack = @('-c', 'Debug', '-p:DISABLE_ARCADE=false', '-p:FSHARPCORE_USE_PACKAGE=false', '-p:RollForward=')
.\.dotnet\dotnet.exe restore src\FSharp.Build\FSharp.Build.fsproj -p:DISABLE_ARCADE=false -p:FSHARPCORE_USE_PACKAGE=false
.\.dotnet\dotnet.exe build src\fsc\fscProject\fsc.fsproj @pack
foreach ($project in 'FSharp.Core', 'Compiler', 'FSharp.Analyzers.Contracts', 'FSharp.Analyzers.Authoring', 'FSharp.Analyzers.Testing') {
    .\.dotnet\dotnet.exe pack "src\$project" @pack -o "$sample\feed"
}
Remove-Item Env:BUILDING_USING_DOTNET
$env:FSharpCoreImplicitPackageVersion = '11.0.200-dev'
.\.dotnet\dotnet.exe test --project "$sample\Tests\Tests.fsproj" -c Debug
.\.dotnet\dotnet.exe build "$sample\Consumer" -c Debug "-p:RepositoryRoot=$PWD" -v:n
.\.dotnet\dotnet.exe pack "$sample\Author" -c Debug -o "$sample\feed"
```
