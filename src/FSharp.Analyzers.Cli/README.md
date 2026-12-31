# fsharp-analyze

Reports the diagnostics of an F# project, including the findings of its analyzers, and applies analyzer fixes on request.

```
dotnet tool install --global FSharp.Analyzers.Cli
fsharp-analyze App.fsproj
fsharp-analyze App.fsproj --format json
fsharp-analyze App.fsproj --fix
fsharp-analyze App.fsproj --fix --severity info
fsharp-analyze App.fsproj --fix:IONIDE-014,GRA-STRING-001
```

- The tool runs the project's restore and design-time build with `dotnet msbuild`, so project files run as normal MSBuild code: analyze only trusted projects. Project references are built.
- Analyzers and their additional files come from the compiler arguments of the design-time build: the `Analyzer` and `AdditionalFiles` items. `RunAnalyzers=false` disables them.
- Text output uses the MSBuild format with one-based columns. JSON output has `diagnostics` (one-based lines, zero-based UTF-16 columns, with fixes and their edits), `applied` and `refused`.
- Analysis is read-only. `--fix` works as `dotnet format` does with analyzer fixes: the IDs of the fixable diagnostics found by the first check, or the given IDs, are fixed one at a time in ordinal order. Before each ID the project is checked again, so earlier fixes can remove or move its diagnostics, and the first fix of each of its diagnostics is applied. Each ID is fixed once; IDs that only appear after the first check are not fixed. `--severity` sets the lowest severity to fix, `warning` by default.
- Fixes may edit source and explicitly declared additional inputs. Missing declared inputs can be created. A fix is refused as a unit if any target's content hash is stale or any edit conflicts. Additional-file line-insertion fixes batch, sort and deduplicate coincident insertions, including `RS0016` from `FSharp.Analyzers.PublicApi`. Existing encodings and line endings are preserved. Cancellation is checked before publishing the next batch.
- Fixed files keep their encoding and byte order mark; files that are not valid UTF-8 and have no byte order mark are not changed.
- Analyzer console output goes to standard error.
- Exit codes: `0` no error diagnostics, `1` error diagnostics, `2` invalid arguments or failure, `130` cancelled.
