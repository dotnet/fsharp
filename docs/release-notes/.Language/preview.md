`FromEndSlicing` remains available only with `--langversion:preview`. It is not assigned a stable language version.

Features assigned to F# 11.2 are listed in [11.2](https://fsharp.github.io/fsharp-compiler-docs/release-notes/Language.html#11.2). New, unassigned language features belong here.

### Added

* Allow interpolated strings in constant expressions, such as `[<Literal>] let Items = $"{Root}/items"` and `[<Obsolete($"Use {nameof f} instead")>]`, when each hole is a non-null constant string, integer, decimal, character, Boolean or `float` that prints the same on every .NET runtime (such as `1.5` or `100.0`) with no alignment and no format specifier other than a bare `%s`, `%d`, `%i`, `%c` or `%M` that matches the type (`ConstantInterpolatedStrings` preview feature). ([Suggestion #1347](https://github.com/fsharp/fslang-suggestions/issues/1347), [RFC FS-1352](https://github.com/fsharp/fslang-design/blob/main/RFCs/FS-1352-interpolated-strings-in-constant-expressions.md), [PR #20753](https://github.com/dotnet/fsharp/pull/20753), [PR #20754](https://github.com/dotnet/fsharp/pull/20754))
* Warn (FS3926) when a `Span` or other `IsByRefLike` value created from the address of a local, such as `Span<int>(&x)` or `view &x`, is returned or stored where it can outlive the local. A Span-like local that is assigned such a value, directly, through a field or through a byref local, is only reported when it escapes, including in a later loop iteration. Arguments passed to `out` or `outref` parameters, and addresses passed to `scoped` parameters, are not counted (`WarnOnSpanOverLocalEscape` preview feature). ([Issue #21078](https://github.com/dotnet/fsharp/issues/21078), [PR #21155](https://github.com/dotnet/fsharp/pull/21155))

### Fixed

### Changed
