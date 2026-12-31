---
name: port-roslyn-analyzer
description: Port a C# Roslyn analyzer (DiagnosticAnalyzer and its CodeFixProvider) to an F# analyzer on FSharp.Analyzers.Contracts. Use when asked to port, translate, or reimplement a Roslyn/C#/VB analyzer rule (CAxxxx, IDExxxx, RSxxxx, Sxxxx, MVCxxxx, third-party IDs) for F# code, or to write an F# analyzer that behaves like an existing C# one.
---

# Port a Roslyn analyzer to F#

Goal: an F# analyzer that reports what the C# analyzer reports, on the F# forms of the same code, with the same ID,
message, default severity and fix. You port behavior, not code. This file is self-contained; read it from its path if
your agent cannot load it as a skill.

## 1. Read the C# analyzer completely

Pin the upstream commit and record it. Analyzers move: Microsoft's CA rules moved from the archived
`dotnet/roslyn-analyzers` to `dotnet/roslyn` (`src/RoslynAnalyzers`); if a file is missing on `main`, use the last
release tag that has it. Then note, with file and line:

- Each `DiagnosticDescriptor`: ID, message format, default severity, enabled by default. Defaults are often indirect:
  `RuleLevel` (e.g. `IdeHidden_BulkConfigurable` = Hidden, `IdeSuggestion` = Info, `BuildWarning` = Warning) through
  `DiagnosticDescriptorHelper`, messages in `.resx`, Sonar defaults in the rule JSON and the "Sonar way" profile.
- `Initialize`: every `Register*Action`, the kinds it subscribes to, and `ConfigureGeneratedCodeAnalysis`.
- The conditions before each `ReportDiagnostic`, and the exact reported location (whole call, name, left side…).
- Constant and data-flow helpers the rule uses (`GetConstantValue`, assignment finders): they are part of behavior.
- `.editorconfig` options the rule reads, and their defaults; port them (see the options row below).
- The `CodeFixProvider` for the IDs: the edit, and Fix All support.
- The unit tests. Each test is one or more cases: note how many findings each expects, and where. Tests of other IDs
  of the same analyzer become negative cases for yours; port only the IDs you were asked for.

Do not write code before this list is complete.

## 2. Map each Roslyn concept

| Roslyn | F# analyzer |
|---|---|
| ID, default severity, enabled by default | `rule "ID" { severity Severity.Info; enabledByDefault false; ... }` (`enabledByDefault false` = on only with `--warnon:ID` / `WarnOn`) |
| Title, category, description, help link | `title "..."; category "Usage"; description "..."; helpLink "https://..."` in the rule (category drives `dotnet_analyzer_diagnostic.category-X.severity`) |
| `AnalyzerConfigOptionsProvider` (`.editorconfig` options) | `c.Options.TryGetValue "dotnet_code_quality.ID.option"` (per file, `voption`), `c.GlobalOptions` for project-wide values; port the upstream default when unset |
| `DiagnosticSeverity.Hidden` | `Severity.Hidden`: IDE only, not printed by builds |
| `OperationKind.Invocation` | `onTyped (fun (c: Context<IFSharpExprCall>) -> ..)`: callee `c.Node.Member`, instance receiver `c.Node.Object` |
| `IArgumentOperation.Parameter` / `ArgumentKind` | `c.Node.Arguments` on calls and creations gives `Expression`, optional formal `Parameter`, `Kind` (`Explicit`, `DefaultValue`, `ParamArray`), `IsNamed` and `IsExtensionReceiver`. Ordering is formal, not source order; `Args` remains the expression-only list. An extension receiver can be the first argument while `Object` is `None`; do not zip source arguments by position. |
| Parameter / return attributes | `IFSharpParameter.Attributes` includes imported IL metadata (for example `StringSyntaxAttribute`, `ConstantExpectedAttribute` and return annotations). Read constructor/named arguments as typed `ConstantValue` values; type adjustment preserves the attributes. |
| `OperationKind.ObjectCreation` | `IFSharpExprNewObject` (`c.Node.Constructor`) with `not c.Node.IsConstructorInitializer`. The flag also covers F# constructor initializers represented as `IFSharpExprCall`; inheritance, explicit base/self initializers and object-expression bases do not require syntax lookups. |
| `IOperation.Syntax` | `c.Node.Syntax: ISyntaxNode option` on typed nodes. Links are lazy, memoized and use the shared file syntax view; do not build span-keyed maps. `IFSharpFile.Syntax` still returns the complete syntax root. |
| Property read / write | `IFSharpExprCall` whose `Member.IsPropertyGetterMethod` / `IsPropertySetterMethod`; for a write the assigned value is the last argument. Fields: `IFSharpExprFSharpFieldGet`/`Set`, `IFSharpExprILFieldGet`/`Set`. |
| Symbol reference, `typeof`, attribute, method group | `onTyped (fun (c: Context<IFSharpSymbolUse>) -> ..)` with `IsFromUse`, `IsFromAttribute`, `IsFromType`. For evaluated references also require `not c.Node.IsFromNameOf`; this semantic fact handles intrinsic `nameof` (including generic operands) without treating a shadowing user function as `nameof`. Existing source-use categories are preserved. |
| `RegisterSyntaxNodeAction` | `onSyntax (fun (c: Context<ISyn...>) -> ..)`. Category interfaces (e.g. `ISynExpr`) select all their kinds; use `match c.Node.X with SynCategory.Case n -> ..` patterns. |
| `RegisterSymbolAction` on declarations | `IFSharpSymbolUse` with `IsFromDefinition`, or the typed file's declaration nodes |
| Operation block / compilation start + end | `onProject (fun (c: Context<IFSharpProject>) -> ..)`: all files, the assembly signature and references. Typed member ancestors include their `IFSharpImplementationFileDeclarationEntity` and the metadata `IFSharpFile`; implementation contents is a child of the file. `Member.DeclaringEntity` remains the semantic grouping key. |
| `Compilation.Options.OutputKind` | `project.OutputKind` in a configured registration, or `c.Project.OutputKind` / `c.Node.OutputKind` in `onProject`: `OutputKind.Exe`, `WinExe`, `Library`, `Module` |
| `Compilation.GetEntryPoint` | `c.Node.EntryPoint` in `onProject`. An explicit entry has `Symbol = Some member`; an implicit F# entry has `IsImplicit = true`, its last implementation file's `Span`, and no fabricated symbol (main is synthesized after type checking). Libraries/netmodules return `None`. |
| `Compilation.GetTypeByMetadataName("N.T")` | `c.Node.GetTypeByMetadataName "N.T"` in `onProject`: a typed `IFSharpEntity option`, cached per project input, including misses. Use CLR names (`N.Outer+Inner`, ``N.Generic`1``). Own types win, then the actual core library, then references; ambiguous reference definitions return `None`. |
| `ITypeSymbol.OriginalDefinition`, type full name, `SpecialType` | `Types.fullName t = Some "System.String"` or `Types.specialType t = SpecialType.System_String`. Both helpers unwrap F# abbreviations (`string`, `int`, `char`, `list`, user aliases) before inspecting the type. Do not call `TryTypeDefinition` directly and silently miss abbreviations. Structural types have no named definition; constructed generics have no `SpecialType`. |
| Symbol identity | `=` on symbol views. Use `CompiledName` when the rule is about the .NET member name. |
| Constant value | `IFSharpExprConst` and `ConstantValue`; a use of an F# `[<Literal>]` value already appears as `IFSharpExprConst`. A `let` value is not a constant. Literal initializers capture each type/field symbol use once; different symbols can still share a span. |
| `AdditionalFiles` read once | `configured [ "ID1"; "ID2" ] (fun project -> rules)` reading `project.AdditionalFiles` |
| `ReportDiagnostic` | `c.Report message` (node span) or `Diagnostic.create span message \|> c.Emit` with the upstream location |
| `CodeFixProvider` edit | `Diagnostic.withFix "Title" [ { Span = span; NewText = text } ]` before `c.Emit` |

Use the typed view for semantics and the syntax view for exact source forms and locations. Read a typed node's
optional `Syntax` link rather than indexing spans yourself; the metadata file's `IFSharpFile.Syntax` returns the
shared syntax root. `Typed.descendants` and `Syntax.descendants` do not include the start node.

## 3. Cover the F# forms of the same code

The typed view shows checked, desugared code. For each condition check these forms:

- Method call, F# function, partial application, pipelines `|>` and `<|`. Partial application and pipelines can add
  compiler `Let`/`Lambda`/`TupleGet` nodes between the call and the user's argument; resolve through those generated
  nodes only (not through user `let` values unless upstream does data flow), and report at the upstream location.
- FSharp.Core equivalents of BCL APIs (`String.concat`, `List`, `Seq`, `printfn`, `sprintf`, `failwith`, `raise`).
  `sprintf`/interpolated strings lower to FSharp.Core format calls, not `String.Format`.
- Computation expressions (`task`, `async`, `seq`): report on the user's source span, not on builder calls.
- String forms: verbatim `@"..."`, triple-quoted, interpolated `$"..."` (parts are separate nodes), byte strings.
- .NET interop still has `null` for reference types and `byref`/`outref` arguments (`&x`); only F#-defined types are
  non-null by default. Tuple returns are an alternative to `out`, not a replacement.
- F# optional parameters `?x: T` have type `T option`; decide from the C# rule's type test whether they count.
- Generated code: the host applies Roslyn's policy (file names, `<auto-generated>` header, `generated_code` in
  `.editorconfig`, `GeneratedCode` attribute). Port `ConfigureGeneratedCodeAnalysis(flags)` as
  `analyzer [...] |> withGeneratedCodeAnalysis flags`; read `c.IsGeneratedCode` where the rule branches on it.
  `Member.IsCompilerGenerated` is about the called symbol, not the analyzed code.

If a C# rule has no meaning in F# (for example `var` style or C# `switch` syntax), say so and stop.

## 4. Test before you claim parity

1. Write `Cases.fs`: one F# case per C# test from step 1, plus the forms from step 3. Keep the C# test name in a
   comment above each case. For C#-only declarations (record `init`, partial properties, `extern`), write the
   nearest F# form and state the difference.
2. Build and compile the cases with the analyzer: a project with `<Analyzer Include="path/to/YourAnalyzer.dll" />`.
   Build with normal verbosity (`-v:n`), or Info findings are not printed. Hidden findings are not printed by builds;
   to see them while testing, add `dotnet_diagnostic.ID.severity = warning` to the test project's `.editorconfig`.
3. Check full ranges: `fsc --test:ErrorRanges` prints start and end. Every expected finding appears once at its span
   (a C# test can expect several); every negative case has none. Do not de-duplicate output: a duplicate is a bug.
4. Apply each fix (`fsharp-analyze Project.fsproj --fix:ID`, plus `--severity info` for Info rules; `--format json`
   gives exact ranges and edits). The fixed code compiles, has no finding, and its text matches what the upstream
   fixer produces: its tests show the expected text (positional or named argument, spacing, literal form). Escape F#
   char and string literals fully (`'\''`, `'\\'`, control characters). Edit minimally: insert or replace only the
   text that changes, never regenerate existing arguments from the typed view (it drops `box`, parentheses, comments).
5. Keep test files byte-stable: a formatter that changes line endings changes multi-line string values.
6. List each case where F# and C# behavior differ, with the reason.

## 5. Package

- Target `netstandard2.0` and reference the **`FSharp.Analyzers.Authoring` NuGet package**.
  It brings the Contracts API transitively. Its build targets pack your assembly into `analyzers/dotnet/fs`.
  Report fixes as edits; the CLI and IDEs read them from FSharp.Compiler.Service. Do not reference Roslyn.
- If your module exports a function named `analyzer`, call the DSL's as `Dsl.analyzer`.
- Keep the upstream license as an F# comment (`//` or `(* *)`) and link the source file and commit.
- A port is a derived work of the upstream rule and tests. Do not port copyleft or source-available code (LGPL, GPL,
  SSAL) into a package with a permissive license.

## Done when

- Every C# test case has an F# case with the same outcome, or a stated reason why it differs.
- The F# forms from step 3 are covered, including negative cases.
- Severity, message and location match upstream; the fix, if any, gives code that compiles.