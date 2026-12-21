`FromEndSlicing` remains available only with `--langversion:preview`. It is not assigned a stable language version.

Features assigned to F# 11.2 are listed in [11.2](https://fsharp.github.io/fsharp-compiler-docs/release-notes/Language.html#11.2). New, unassigned language features belong here.

### Added

* Allow a quotation to read fields of a captured struct local, such as `v.Position` or `h.C.Value`, instead of reporting FS3155 (`CaptureStructFieldReadsInQuotations` preview feature). Method calls and property getters that need the captured local's address still report FS3155. ([Issue #20376](https://github.com/dotnet/fsharp/issues/20376), [PR #20989](https://github.com/dotnet/fsharp/pull/20989))
* Allow interpolated strings in constant expressions, such as `[<Literal>] let Items = $"{Root}/items"` and `[<Obsolete($"Use {nameof f} instead")>]`, when each hole is a non-null constant string, integer, decimal, character, Boolean or `float` that prints the same on every .NET runtime (such as `1.5` or `100.0`) with no alignment and no format specifier other than a bare `%s`, `%d`, `%i`, `%c` or `%M` that matches the type (`ConstantInterpolatedStrings` preview feature). ([Suggestion #1347](https://github.com/fsharp/fslang-suggestions/issues/1347), [RFC FS-1352](https://github.com/fsharp/fslang-design/blob/main/RFCs/FS-1352-interpolated-strings-in-constant-expressions.md), [PR #20753](https://github.com/dotnet/fsharp/pull/20753), [PR #20754](https://github.com/dotnet/fsharp/pull/20754))

### Fixed

### Changed
