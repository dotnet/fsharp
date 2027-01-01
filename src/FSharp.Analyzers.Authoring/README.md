# FSharp.Analyzers.Authoring

Build-time support for F# analyzer authors. One reference supplies the
Contracts API and analyzer packing targets:

```xml
<PackageReference Include="FSharp.Analyzers.Authoring" Version="0.9.0" />
```

Target `netstandard2.0`. Packing puts your assembly and private dependencies in
`analyzers/dotnet/fs`, excluding host-provided Contracts and FSharp.Core.
The analyzer package is a development dependency and has no library assets.
Set `IsFSharpAnalyzerPackage=false` to pack a library.
Multi-targeting packs the first framework unless `FSharpAnalyzerTargetFramework`
selects another.

This development dependency has no library assets or `buildTransitive` targets.
Contracts flows to authors but never depends on Authoring. Both packages share a version.
Analyzers describe fixes as titles and edits. The CLI and IDE hosts read the same
fix data from FSharp.Compiler.Service. Authors do not reference Roslyn.

The package also ships `skills/port-roslyn-analyzer/SKILL.md`.
See the [analyzer sample](../../docs/fcs-samples/Analyzers/README.md).
