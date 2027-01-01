# FSharp.Analyzers.Testing

Test F# analyzers with the same compiler and fix planner that run in `fsharp-analyze`.
Add the package and a project reference to your analyzer to your test project.

```xml
<PackageReference Include="FSharp.Analyzers.Testing" Version="0.9.0" />
<ProjectReference Include="..\MyAnalyzer\MyAnalyzer.fsproj" />
```

```fsharp
open FSharp.Analyzers.Testing
open Xunit

[<Fact>]
let ``Reports the banned call`` () =
    Analyzer.Verify "module Example\nlet value = {|APP0001:System.DateTime.Now|}"

[<Fact>]
let ``Replaces the banned call`` () =
    Analyzer.VerifyFix(
        "module Example\nlet value = System.DateTime.Now",
        "module Example\nlet value = System.DateTime.UtcNow",
        title = "Use UtcNow"
    )
```

Use `{|ID:text|}` to mark the span of an expected finding. Use an ID declared by
the selected analyzer or an F# compiler ID such as `FS0039`. `Check` returns the
findings without comparing them to the markup. `Verify` compares analyzer findings,
compiler errors, and compiler warnings whose IDs appear in the markup. Hidden
findings count; suppressed findings do not.

Use `TestProject.ofFiles` to supply multiple source files in compile order.
The `TestProject` functions also accept additional files, an editorconfig, and
compiler options. Supply the expected texts of all source and additional files
to `VerifyFix`, without markup. It checks the project before applying fixes,
between diagnostic IDs, and after the last fix. Compiler errors, analyzer load
failures (`FS3932`), and analyzer callback failures (`AD0001`) fail the test
even when the fixed text matches.

Tests discover analyzers in the application base directory. If you reference more
than one, use `TestProject.withAnalyzer "MyAnalyzer"`. You can also pass a DLL path.
To debug a rule, build the analyzer with debug symbols, set a breakpoint in the
rule, and debug the test. The test loads the analyzer in place.
