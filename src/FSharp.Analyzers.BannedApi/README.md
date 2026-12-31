# FSharp.Analyzers.BannedApi

Reports uses of banned APIs listed in `BannedSymbols*.txt`, hosted by `fsc`, FCS and `fsharp-analyze` through `FSharp.Analyzers.Contracts`.

```xml
<PackageReference Include="FSharp.Analyzers.BannedApi" Version="0.9.0" />
<AdditionalFiles Include="BannedSymbols.txt" />
```

Inputs are the explicitly supplied `BannedSymbols.txt` and `BannedSymbols.*.txt`
files, case-sensitive and processed in ordinal path order. Blank lines and `//`
comments are ignored. An entry is an XML documentation ID, optionally followed by
`; message`. The IDs and file names are the same as Roslyn's banned API analyzer.

```text
T:System.Random; Use the project RNG
P:System.DateTime.Now; Pass a clock
M:System.Object.ToString; Do not stringify this value
```

`RS0030` reports a symbol use with `: message` appended when supplied. Type and
namespace bans also cover contained symbols. Constructor, property, type,
attribute, operator and conversion occurrences are checked when supplied by the
typed symbol-use view. XML IDs identify generic definitions; inherited and
implemented abstract members are considered for overrides. `RS0031` reports
duplicate resolved entries. Unresolvable IDs have no effect. No fixes are offered.

Declarations hidden by an `.fsi` resolve on their first matching use.

Set `dotnet_banned_api_analyzer.exclude_generated_code = true` in `.editorconfig`
or a global analyzer config to exclude generated files. The host classifies files
from their names, leading comments and `generated_code` overrides.
