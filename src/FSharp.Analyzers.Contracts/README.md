# FSharp.Analyzers.Contracts

The `netstandard2.0` API shared by F# analyzers and their compiler and FCS hosts.
Its only package dependency is FSharp.Core. It contains no build targets,
Roslyn references or authoring tools, so FCS consumers remain Roslyn-free.

To write and pack an analyzer, reference
[FSharp.Analyzers.Authoring](../FSharp.Analyzers.Authoring/README.md) instead.
Authoring brings Contracts transitively and uses the same package version.
See the [analyzer sample](../../docs/fcs-samples/Analyzers/README.md).

## Find the API

Views are interfaces. IntelliSense shows their members and the package's XML documentation.

| Source | Contents |
| --- | --- |
| [Syntax.Generated.fs](Syntax.Generated.fs) | Parsed syntax views: `ISyn*`, `IParsed*` and trivia |
| [Typed.Generated.fs](Typed.Generated.fs) | Checked expressions and file declarations: `IFSharpExpr*`, `IFSharpDeclaredSymbol` |
| [Symbols.Generated.fs](Symbols.Generated.fs) | Symbols and types: `IFSharpMemberOrFunctionOrValue`, `IFSharpEntity`, `IFSharpType` |
| [Patterns.Generated.fs](Patterns.Generated.fs) | Active patterns such as `SynExpr.Const` that return the views |
| [Traversal.fsi](Traversal.fsi) | `Syntax` and `Typed` navigation, `Syntax.containsDirectives` |

- `IExprNode.Syntax` links a checked node to the source syntax with the same span.
- The compiler rewrites some forms. A call written as `x |> f` links to the syntax of `f`. Its checked argument can carry that span too, so read the written argument from the syntax.
- An implicit conversion, such as a list passed where a `seq` is expected, appears as `IFSharpExprCoerce` around the argument.

## File declarations

```fsharp
rule "API001" {
    onTyped (fun (context: Context<IFSharpDeclaredSymbol>) ->
        let symbol = context.Node.Symbol
        if symbol.Accessibility.IsPublic then
            Diagnostic.create context.Node.Span $"Declared: {symbol.DisplayName}"
            |> context.Emit)
}
```

- `FSharpDeclaredSymbol` selects one file-declaration kind.
- Registration infers that kind from the callback's node type.
- Declaration registrations use `AnalysisView.Declarations`.
- `IFSharpDeclarationFile` owns the declaration tree and exposes its file name.
- Declaration parents expose no checked file or symbol-use APIs.
- `onTyped<IExprNode>` selects checked nodes only.
- Register declaration and checked-expression kinds in separate callbacks.
- The host reads the current file's checked signature.
- It does not construct an assembly-signature view or convert expression bodies.
- A signature location in this file includes the declaration.
- A signature location in another file excludes it.
- Only a missing signature location allows the declaration location to decide membership.
- A paired signature file owns its implementation's exported declarations.
- Standalone signature checks expose their declarations.
- The host includes type abbreviations and extension members.
- The host excludes compiler-generated members and fields.
- Local values and parameter declarations stay on their existing expression or symbol owners.
- Parents and children preserve lexical declaration ownership.
- Rules select accessibility themselves.

Use `onProject` with `Context<IFSharpProjectSignature>` for whole-assembly checks such as removed public APIs.

`FSharpCheckFileResults.GetDeclarationView` returns the declaration root without requiring `keepAssemblyContents`.
`GetTypedView` retains its checked-file contract and contains no file-declaration nodes.

## Compilation context

- `Context.Compilation` shares one signature-only root for each check.
- That root exposes no file trees, including through casts or parent navigation.
- `onSignature` and `onProject<IFSharpProjectSignature>` need no symbol-use capture.
- `onProject<IFSharpProject>` supplies complete checked files through `Context.Node.Files`.
- Checked-file registrations retain complete symbol-use navigation.
- `IFSharpSignatureFile` remains a checked-file registration because it exposes symbol uses.
- Generated-code filtering reads resolved declaration attributes without capturing symbol uses.
