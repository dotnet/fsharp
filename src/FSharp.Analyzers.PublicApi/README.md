# FSharp.Analyzers.PublicApi

Tracks the exported F# signature using public `FSharp.Analyzers.Contracts` views,
without an FCS dependency in the analyzer. The package includes its generated
Roslyn code-fix provider and uses the Authoring analyzer-pack targets.

```xml
<PackageReference Include="FSharp.Analyzers.PublicApi" Version="0.9.0" />
<!-- Optional explicit per-TFM inputs; no baseline folder discovery is performed. -->
<AdditionalFiles Include="PublicAPI/$(TargetFramework)/PublicAPI.Shipped.txt" />
<AdditionalFiles Include="PublicAPI/$(TargetFramework)/PublicAPI.Unshipped.txt" />
```

Without explicit API inputs the package declares `PublicAPI.Shipped.txt` and
`PublicAPI.Unshipped.txt` in the project directory, even before they exist.
All explicitly supplied `PublicAPI.Shipped*.txt` and `PublicAPI.Unshipped*.txt`
files are merged. File names and diagnostic IDs follow Roslyn.

Foreground checks use the partial signature and report only declarations
belonging to the current file.

## Canonical F# lines

Each nonblank line is one exact declaration. Names are namespace/module-qualified;
generic type arity is written as F# parameters rather than CLR backticks. Primitive
types use F# aliases (`int`, `string`, `unit`, etc.). Function arrows, tuple groups,
struct tuples, arrays, list/option/voption types, generic arguments and null
annotations are explicit. Parameter names and optional/ParamArray markers are
retained. A canonical entry comes from the exported signature, so an `.fsi` hides
implementation-only APIs and supplies the public argument names.

```text
#nullable enable
module Acme.M
val Acme.M.curried : x:int -> y:int -> int
val Acme.M.tupled : x:int * y:string -> bool
type Acme.Choice = First of value:int | Second
member Acme.C.Name : string with get,set
```

Modules and types have their own header entries. Record fields and union cases
are included in the type line; class members and fields have separate entries.
Accessibility, static/abstract members, mutable values/fields, inline annotations,
generic parameters and constraints are part of the line. A signature change is
the deletion of the old line and addition of the new line.

No comments are recognized. `#nullable enable`, if present, must be the first
line. `*REMOVED*` may prefix a deleted entry only in an Unshipped file.
Baseline sorting is not itself validated.

| ID | Meaning |
|---|---|
| RS0016 | Exported API has no active declaration |
| RS0017 | Active declaration is absent from the exported signature |
| RS0024 | Invalid removed entry or nullable directive |
| RS0025 | Duplicate declaration |
| RS0048 | Exactly one of the Shipped/Unshipped sets exists |
| RS0050 | An API marked removed is still exported |

RS0016 offers an insertion into an Unshipped input. Missing, declared baseline
files can be created, including both files during bootstrapping, as Roslyn does.
Fix All deduplicates insertions and orders them ordinal-ignore-case with ordinal
tie-breaking, preserving the file's line ending. The CLI applies the same fix:

```text
fsharp-analyze App.fsproj --fix:RS0016
```

Pass `.editorconfig`/`.globalconfig` as additional inputs for
`dotnet_public_api_analyzer.require_api_files` and
`dotnet_public_api_analyzer.skip_namespaces` (comma/semicolon-separated ordinal
prefixes). `require_api_files=false` disables tracking while both sets are absent.
