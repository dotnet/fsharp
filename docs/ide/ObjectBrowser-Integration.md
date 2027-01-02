# Object Browser and Class View for F#

Implemented in `vsintegration/src/FSharp.Editor/ObjectBrowser/`. This note records how it works and
what is deliberately left out.

Object Browser and Class View are served by **one** library object. The shell asks the same
`IVsSimpleLibrary2` for both and distinguishes them only by passing `LLF_TRUENESTING` for Class View.
The design follows Roslyn's (`roslyn/src/VisualStudio/Core/Def/Library/**`), because the window
protocol — list types, category fields, `IVsNavInfo` paths — is fixed by the shell, not by the
language. Where Roslyn queries a `Compilation` for `ISymbol`s, we query FCS for `FSharpEntity` and
friends.

## Files

| File | Contents |
|---|---|
| `NavInfo.fs` | `IVsNavInfo`/`IVsNavInfo2`/`IVsNavInfoNode` and their enumerator: the canonical path `[owner, "Project References"] → library → namespace → class → member`, rendered two ways (dotted names expanded for canonical, whole for presentation). |
| `ObjectBrowserModel.fs` | List kinds, list-type/flag helpers, the item record, the glyph mapping, and `IObjectBrowserHost` — the seam that lets lists build children without depending on the manager that creates them. |
| `CSharpNames.fs` | The names of members as the C# library writes them: `IndexOf(string, int)`. |
| `ObjectBrowserItems.fs` | FCS symbol graph → immutable item arrays. Every symbol access is guarded, because an entity imported from a broken reference throws rather than reporting itself unresolved. |
| `ProjectSymbolsCache.fs` | The background project checks: their results, which of them a workspace change has outdated, and the update counters. |
| `ObjectBrowserDescription.fs` | The description pane: F# declaration, "Member of …" hyperlink, and the XML summary via `XmlDocumentation.AppendXmlComment` — the same path QuickInfo uses, so plain-text doc comments and metadata symbols' companion XML files both work. |
| `ObjectBrowserList.fs` | `IVsSimpleObjectList2` — display data, category fields, expandability, child-list dispatch, Go To Definition, per-item NavInfo — and `IVsBrowseContainersList`, which tells the shell the assembly or project behind a root row. |
| `ObjectBrowserLibrary.fs` | `IVsSimpleLibrary2` — library flags, root list, `CreateNavInfo`, navigation, Find Symbol. |

Registration is the two `protected virtual` hooks Roslyn's `AbstractPackage` already provides:
`FSharpPackage.RegisterObjectBrowserLibraryManager` / `UnregisterObjectBrowserLibraryManager`
(`LanguageService/LanguageService.fs`). The base class calls them on the main thread after package
load and skips them in command-line mode, so there is no pkgdef entry and no scheduling of our own.
The library GUID is `Guids.fsharpLibraryId` in `Common/Constants.fs`; it ends up in persisted window
state, so it must never change.

## What the shell expects from a list

Two answers decide whether a row gets an expander, and a wrong one fails without an error:

- `GetCategoryField2` is called for the whole list first, with `0xFFFFFFFF` as the index and
  `LC_LISTTYPE` as the category. The answer says which child lists the rows have. A list that rejects
  the index is drawn as a list of leaves, whatever `GetExpandable3` says. `LC_HIERARCHYTYPE` also
  describes the list, not a row.
- `GetFlags` returns `_VSTREEFLAGS`, not the `_LIB_LISTFLAGS` the list was requested with. The values
  overlap: `LLF_IGNORESUBSET` is `TF_NOEXPANSION`.

## The one problem that is not Roslyn's

The whole `IVsSimpleObjectList2` surface is synchronous COM on the UI thread, and Roslyn blocks on
`GetCompilationAsync` inside it. F# cannot: populating a project means `ParseAndCheckProject`, which
can take seconds to minutes on a cold solution. Blocking there would hang Visual Studio.

Instead:

- A project node whose symbols are not cached yet renders a single non-expandable placeholder item
  and starts the check in the background. The shell asks for the namespaces and for the types outside
  them together, so only the namespaces list carries the placeholder.
- When the check lands, the update counters move; the shell re-reads the list and the placeholder is
  replaced by real content. `FSharpObjectList` rebuilds its items exactly when its counter moves.
  A renamed project moves the package counter too, because its name is a root row.
  Lists sourced from a reference node follow a version that every project has for its references. It moves
  when a check has read them for the first time, when the references are replaced and when a project that
  they come from is edited, so an edit in the project itself does not re-walk the assemblies.
- An edit outdates the symbols of the projects that depend on the edited one too, directly or not. They stay
  on show until somebody looks at them, and that starts the next check.
- At most one check per project is in flight, and a re-check after an edit is delayed to coalesce typing
  bursts. A check takes the stale mark away and only then reads the project, so an edit that comes later
  marks it again. A failed check leaves the placeholder without bumping the counters, so there is no retry
  loop. When a project is replaced or removed under its check, the result is thrown away. The workspace
  reports changes to several projects at once as `SolutionChanged`, so that event names replaced projects
  too. It is also how several removed projects are reported.

Everything below the project node — namespaces, types, members, base types — is an in-memory walk of
symbols the check already produced, so those expansions are immediate.

## Where the data comes from

`Project.GetFSharpCompilationOptionsAsync()` → `FSharpChecker.ParseAndCheckProject` →

- `AssemblySignature.Entities`, flattened, for namespaces, modules and types (nested types are listed
  beside their containers and qualified by them, `Outer.Inner`, as Object Browser does for C#; FCS
  reports no namespace for them, so they take their container's);
- `MembersFunctionsAndValues`, `FSharpFields`, `UnionCases` for members, plus members walked up the
  base chain and marked `LCMI_INHERITED`;
- `BaseType` and `DeclaredInterfaces` for the Base Types folder.

A base type is listed with the arguments that the derived type gives it, `Shelf<int>`, and so is everything
inherited through it: `Content: int list`. The path of such a row still names the declaration, `Shelf<'Item>`,
because that is the row it has to be found at.

Reference rows deliberately do **not** come from that check. As for C#/VB, they are read from the
Roslyn project: `MetadataReferences`, plus the output path of every project in `ProjectReferences`.
The project system fills both from the design-time build, so no file has to be open. Object Browser
lists them beside the projects, without the outputs of projects in the solution, which have rows of their
own. Two versions of an assembly are two rows; the files are read for it only when two paths have one name.

Object Browser shows an assembly once, however many libraries list it: of the rows with the same name and
version it keeps the one whose library registered first, and that depends on the order in which the language
packages load. To keep `System.*` from reading as F# in one session and as C# in the next, an assembly that a
C# or VB project references too says `LCPT_GLOBAL` as its container type, and the shell takes any other row
before such a one. The exception is an assembly compiled from F#, which the assembly attribute
`FSharpInterfaceDataVersionAttribute` tells. The row must not be left out instead: Browse Definition from
Class View looks for it in the list of the library that it starts from. The shell then makes the path in the
other library from the canonical nodes, so these name a generic type as C# does, `Dictionary<TKey, TValue>`
without the apostrophes, and a member of an assembly that is not compiled from F# too: `IndexOf(string, int)`.
The names of tuple items are not in them, because FCS does not report these, and such a member is not found.

Expanding a reference then resolves the `FSharpAssembly` by name from the owning project's
`ProjectContext.GetReferencedAssemblies()`, and its contents come from `FSharpAssembly.Contents`. Only what
the project can use is listed, protected members included, by the same rule as in Roslyn:
`FSharpSymbol.IsAccessible` with the project's access rights.

Go To Definition uses `DeclarationLocation` and the existing `IFSharpDocumentNavigationService` for
source symbols. For symbols from metadata it does what F12 does in the editor, through
`GoToDefinition.NavigateToExternalDeclarationAsync`: the generated signature with the caret on the symbol.

Find Symbol looks in the assemblies as well as in the projects, as for C#. It leaves out those that the C# and VB
library searches itself. A search below a project looks in its references only when `VSOBSO_LOOKINREFS` is set.
The shell asks for the results again after every edit. The assemblies take most of the time, up to a second for
all of the framework, so what was found in them is kept until the version of the references moves.

An `IVsNavInfo` path names the assembly that declares the symbol, which for a base type or an inherited
member need not be the one the row is listed in. Class View puts the owning project and its Project
References folder before an assembly, and before everything in it.

## Not implemented

- **Find All References from an Object Browser node.** The shell's Class View context menus are
  returned and routed through the library as an `IOleCommandTarget`, but it forwards everything to
  the shell rather than handling `FindReferences` itself.
- **Sync with Class View** (`VSStd2KCmdID.SYNCCLASSVIEW` from the editor).
- Drag/drop, rename, delete, the Properties window browse object, and `LF_SUPPORTSCLASSDESIGNER` — F# has no class designer.
- **Wildcard search.** Find Symbol matches case-insensitive substrings, as Roslyn's does.

## Relationship to Roslyn issue 85089

Navigating from a metadata node opens the generated `.fsi` stub, the same one F12 has always produced.
`dotnet/roslyn#85089` proposes a symbol-free MetadataAsSource seam keyed on `(assembly path, documentation comment id)`.
Object Browser items already carry both, so adopting it is a replacement of the call in
`ObjectBrowserLibrary.goToSignature` — nothing about the tree changes. It is an improvement to this
feature, not a prerequisite for it.

## Testing

`vsintegration/tests/FSharp.Editor.Tests/ObjectBrowserNavInfoTests.fs` covers the pure logic: NavInfo
canonical vs. presentation node construction, the Class-View-only reference-owner prefix, symbol
type, and the list-type/flag mapping. `ObjectBrowserListTests.fs` covers the lists over a scripted
host: what they answer to the shell, which rows expand, and how rows are named. `ProjectSymbolsCacheTests.fs`
covers the moments at which a check and a workspace change overlap. How the windows draw
all this needs the VSIX in an experimental instance — check Class View and Object Browser, Find
Symbol, Go To Definition on source and metadata nodes, and that a list refreshes while a project is
still being checked.
