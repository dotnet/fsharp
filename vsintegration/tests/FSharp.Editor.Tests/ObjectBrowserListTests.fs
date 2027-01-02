// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Editor.Tests

open System
open System.Collections.Immutable
open System.IO

open Xunit

open Microsoft.CodeAnalysis
open Microsoft.CodeAnalysis.CSharp
open Microsoft.VisualStudio
open Microsoft.VisualStudio.Shell.Interop
open Microsoft.VisualStudio.FSharp.Editor

open FSharp.Compiler.Symbols
open FSharp.Editor.Tests.Helpers

open CancellableTasks

/// Exercises FSharpObjectList against a scripted host: no Visual Studio shell, no checker.
module ObjectBrowserListTests =

    let private emptySymbols =
        {
            Types = ImmutableArray.Empty
            ReferencedAssemblies = ImmutableArray.Empty
            IsListed = fun _ -> true
        }

    type private ScriptedHost(symbols: ProjectSymbols voption) =
        member val PackageCounter = 0u with get, set
        member val ContentCounter = 0u with get, set
        member val ReferencesVersion = 0u with get, set
        member val Symbols = symbols with get, set
        member val ProjectName = "TestProject" with get, set
        abstract OnSearch: ObjectSearch -> unit
        default _.OnSearch _ = ()

        interface IObjectBrowserHost with
            member _.NavInfoFactory = FSharpNavInfoFactory(Guid.NewGuid())
            member _.CommandTarget = null

            member this.UpdateCounter kind =
                match kind with
                | ObjectListKind.Projects
                | ObjectListKind.References -> this.PackageCounter
                | _ -> this.ContentCounter

            member this.ProjectName _ = this.ProjectName
            member _.TryGetProjectIcon _ = ValueNone
            member _.TryGetBrowseContainer _ = ValueNone
            member _.ReferenceItems _ = ImmutableArray.Empty
            member this.TryGetProjectSymbols _ = this.Symbols
            member this.ReferencesVersion _ = this.ReferencesVersion
            member _.GoToSource _ = ()
            member _.FillDescription(_, _, _) = false

            member this.Search(_, _, search) =
                this.OnSearch search
                fun () -> ImmutableArray.Empty

    let private projectId = ProjectId.CreateNewId()

    let private projectsList (host: ScriptedHost) flags =
        FSharpObjectList(
            ObjectListKind.Projects,
            flags,
            host,
            ValueNone,
            ValueNone,
            fun () -> ImmutableArray.Create(ObjectBrowserItems.projectItem projectId "TestProject")
        )
        :> IVsSimpleObjectList2

    let private classViewFlags = uint32 _LIB_LISTFLAGS.LLF_TRUENESTING

    let private childList (list: IVsSimpleObjectList2) index listType flags =
        let mutable child = null
        let result = list.GetList2(index, listType, flags, null, &child)
        result, child

    let private itemCount (list: IVsSimpleObjectList2) =
        let mutable count = 0u
        list.GetItemCount(&count) |> ignore
        count

    let private textOf (list: IVsSimpleObjectList2) index =
        let mutable text = null

        list.GetTextWithOwnership(index, VSTREETEXTOPTIONS.TTO_DISPLAYTEXT, &text)
        |> ignore

        text

    [<Fact>]
    let ``Project References folder expands into the project's references`` () =
        // The folder's children belong to the project item the folder stands in for; resolving them
        // through the wrong ancestor used to return E_INVALIDARG here.
        let host = ScriptedHost(ValueSome emptySymbols)
        let root = projectsList host classViewFlags

        let hierarchyResult, hierarchy =
            childList root 0u (uint32 _LIB_LISTTYPE.LLT_HIERARCHY) classViewFlags

        Assert.Equal(VSConstants.S_OK, hierarchyResult)
        Assert.Equal(1u, itemCount hierarchy)
        Assert.Equal(SR.ObjectBrowserProjectReferences(), textOf hierarchy 0u)

        let referencesResult, references =
            childList hierarchy 0u (uint32 _LIB_LISTTYPE.LLT_PACKAGE) classViewFlags

        Assert.Equal(VSConstants.S_OK, referencesResult)
        Assert.Equal(0u, itemCount references)

    [<Fact>]
    let ``Unchecked project renders a single pending placeholder`` () =
        let host = ScriptedHost ValueNone
        let root = projectsList host classViewFlags

        let result, namespaces =
            childList root 0u (uint32 _LIB_LISTTYPE.LLT_NAMESPACES) classViewFlags

        Assert.Equal(VSConstants.S_OK, result)
        Assert.Equal(1u, itemCount namespaces)
        Assert.Equal(SR.ObjectBrowserPending(), textOf namespaces 0u)

        let _, types = childList root 0u (uint32 _LIB_LISTTYPE.LLT_CLASSES) classViewFlags
        Assert.Equal(0u, itemCount types)

        let mutable expandable = 1
        namespaces.GetExpandable3(0u, 0u, &expandable) |> ignore
        Assert.Equal(0, expandable)

        let mutable canNavigate = 1

        namespaces.CanGoToSource(0u, VSOBJGOTOSRCTYPE.GS_DEFINITION, &canNavigate)
        |> ignore

        Assert.Equal(0, canNavigate)

    [<Fact>]
    let ``Checked project with no types renders empty child lists`` () =
        let host = ScriptedHost(ValueSome emptySymbols)
        let root = projectsList host classViewFlags

        let result, namespaces =
            childList root 0u (uint32 _LIB_LISTTYPE.LLT_NAMESPACES) classViewFlags

        Assert.Equal(VSConstants.S_OK, result)
        Assert.Equal(0u, itemCount namespaces)

    [<Fact>]
    let ``UpdateCounter rebuilds items only when the counter moves`` () =
        let host = ScriptedHost ValueNone
        let mutable produced = 0

        let list =
            FSharpObjectList(
                ObjectListKind.Projects,
                0u,
                host,
                ValueNone,
                ValueNone,
                fun () ->
                    produced <- produced + 1
                    ImmutableArray.Empty
            )
            :> IVsSimpleObjectList2

        Assert.Equal(1, produced)

        let mutable version = 0u
        list.UpdateCounter(&version) |> ignore
        Assert.Equal(1, produced)

        host.PackageCounter <- 1u
        list.UpdateCounter(&version) |> ignore
        Assert.Equal(1u, version)
        Assert.Equal(2, produced)

    [<Theory>]
    [<InlineData(_LIB_LISTTYPE.LLT_NAMESPACES)>]
    [<InlineData(_LIB_LISTTYPE.LLT_CLASSES)>]
    let ``A reference expanded before the project is checked is read again when the check lands`` (listType: _LIB_LISTTYPE) =
        let host = ScriptedHost(ValueNone, ReferencesVersion = 5u, ContentCounter = 5u)

        let references =
            FSharpObjectList(
                ObjectListKind.Projects,
                0u,
                host,
                ValueNone,
                ValueNone,
                fun () -> ImmutableArray.Create(ObjectBrowserItems.referenceItem projectId "Library" ValueNone)
            )
            :> IVsSimpleObjectList2

        let _, children = childList references 0u (uint32 listType) 0u

        let counter () =
            let mutable version = 0u
            children.UpdateCounter(&version) |> ignore
            version

        let unchecked = counter ()

        host.Symbols <- ValueSome emptySymbols
        host.ReferencesVersion <- 6u
        host.ContentCounter <- 6u
        let landed = counter ()
        Assert.NotEqual(unchecked, landed)
        Assert.Equal(0u, itemCount children)

        // An edit in the project does not change what the assembly holds.
        host.ContentCounter <- 7u
        Assert.Equal(landed, counter ())

        // The assembly comes from a project that was edited, or the reference was replaced.
        host.ReferencesVersion <- 7u
        host.ContentCounter <- 8u
        Assert.NotEqual(landed, counter ())

    [<Fact>]
    let ``Invalid index is rejected without touching the host`` () =
        let host = ScriptedHost ValueNone
        let root = projectsList host 0u

        let mutable text = null
        Assert.Equal(VSConstants.E_INVALIDARG, root.GetTextWithOwnership(99u, VSTREETEXTOPTIONS.TTO_DISPLAYTEXT, &text))

        let result, _ = childList root 99u (uint32 _LIB_LISTTYPE.LLT_NAMESPACES) 0u
        Assert.Equal(VSConstants.E_INVALIDARG, result)

    /// The shell hands 0xFFFFFFFF to mean "no item". Converting it to a signed int yields -1, which
    /// passes a signed bounds check and then indexes out of the array.
    [<Theory>]
    [<InlineData(0xFFFFFFFFu)>]
    [<InlineData(0xFFFFFFFEu)>]
    [<InlineData(1u)>]
    let ``Out-of-range indices are rejected rather than indexing the item array`` (index: uint32) =
        let host = ScriptedHost(ValueSome emptySymbols)
        let root = projectsList host classViewFlags
        Assert.Equal(1u, itemCount root)

        let mutable field = 0u
        Assert.Equal(VSConstants.E_INVALIDARG, root.GetCategoryField2(index, int LIB_CATEGORY.LC_VISIBILITY, &field))

        let mutable text = null
        Assert.Equal(VSConstants.E_INVALIDARG, root.GetTextWithOwnership(index, VSTREETEXTOPTIONS.TTO_DISPLAYTEXT, &text))

        let display = Array.zeroCreate<VSTREEDISPLAYDATA> 1
        Assert.Equal(VSConstants.E_INVALIDARG, root.GetDisplayData(index, display))

        let mutable fileName = null
        let mutable line = 0u
        Assert.Equal(VSConstants.E_NOTIMPL, root.GetSourceContextWithOwnership(index, &fileName, &line))

        let mutable navInfo = null
        Assert.Equal(VSConstants.E_INVALIDARG, root.GetNavInfo(index, &navInfo))

        let mutable node = null
        Assert.Equal(VSConstants.E_INVALIDARG, root.GetNavInfoNode(index, &node))

        let mutable menuGuid = Guid.Empty
        let mutable menuId = 0
        let mutable target = null
        Assert.Equal(VSConstants.E_INVALIDARG, root.GetContextMenu(index, &menuGuid, &menuId, &target))

        let mutable expandable = 1
        Assert.Equal(VSConstants.S_OK, root.GetExpandable3(index, 0u, &expandable))
        Assert.Equal(0, expandable)

        let mutable canNavigate = 1
        Assert.Equal(VSConstants.S_OK, root.CanGoToSource(index, VSOBJGOTOSRCTYPE.GS_DEFINITION, &canNavigate))
        Assert.Equal(0, canNavigate)

        Assert.Equal(VSConstants.E_INVALIDARG, root.GoToSource(index, VSOBJGOTOSRCTYPE.GS_DEFINITION))

        let result, _ =
            childList root index (uint32 _LIB_LISTTYPE.LLT_NAMESPACES) classViewFlags

        Assert.Equal(VSConstants.E_INVALIDARG, result)

    [<Fact>]
    let ``GetDisplayData rejects a buffer it cannot write into`` () =
        let host = ScriptedHost ValueNone
        let root = projectsList host 0u

        Assert.Equal(VSConstants.E_INVALIDARG, root.GetDisplayData(0u, null))
        Assert.Equal(VSConstants.E_INVALIDARG, root.GetDisplayData(0u, Array.empty))

    [<Fact>]
    let ``LocateNavInfoNode finds items by display text and reports misses`` () =
        let host = ScriptedHost ValueNone
        let root = projectsList host 0u

        let mutable index = 0u
        Assert.Equal(VSConstants.S_OK, root.LocateNavInfoNode(FSharpNavInfoNode("TestProject", _LIB_LISTTYPE.LLT_PACKAGE), &index))
        Assert.Equal(0u, index)

        Assert.Equal(VSConstants.S_FALSE, root.LocateNavInfoNode(FSharpNavInfoNode("Unknown", _LIB_LISTTYPE.LLT_PACKAGE), &index))
        Assert.Equal(UInt32.MaxValue, index)

    [<Fact>]
    let ``Path-backed reference nav info round-trips through LocateNavInfoNode`` () =
        let host = ScriptedHost(ValueSome emptySymbols)

        let references =
            FSharpObjectList(
                ObjectListKind.References,
                classViewFlags,
                host,
                ValueNone,
                ValueNone,
                fun () ->
                    ValueSome(Path.Combine("refs", "FSharp.Core.dll"))
                    |> ObjectBrowserItems.referenceItem projectId "FSharp.Core"
                    |> ImmutableArray.Create
            )
            :> IVsSimpleObjectList2

        let mutable navInfo = null
        Assert.Equal(VSConstants.S_OK, references.GetNavInfo(0u, &navInfo))

        let mutable enumerate = null
        navInfo.EnumCanonicalNodes(&enumerate) |> ignore

        let buffer = Array.zeroCreate<IVsNavInfoNode> 1

        let rec lastPackageName acc =
            let mutable fetched = 0u

            if enumerate.Next(1u, buffer, &fetched) = VSConstants.S_OK && fetched = 1u then
                let mutable name = null
                let mutable listType = 0u
                buffer[0].get_Name (&name) |> ignore
                buffer[0].get_Type (&listType) |> ignore

                if listType = uint32 _LIB_LISTTYPE.LLT_PACKAGE then
                    lastPackageName (ValueSome name)
                else
                    lastPackageName acc
            else
                acc

        match lastPackageName ValueNone with
        | ValueNone -> Assert.Fail "canonical nodes carry no package node"
        | ValueSome assemblyNode ->
            let mutable nodeName = null
            let mutable node = null
            Assert.Equal(VSConstants.S_OK, references.GetNavInfoNode(0u, &node))
            node.get_Name (&nodeName) |> ignore
            Assert.Equal<string>(assemblyNode, nodeName)

            let mutable index = UInt32.MaxValue
            Assert.Equal(VSConstants.S_OK, references.LocateNavInfoNode(FSharpNavInfoNode(assemblyNode, _LIB_LISTTYPE.LLT_PACKAGE), &index))
            Assert.Equal(0u, index)

    let private coreLibraryPath = typeof<obj>.Assembly.Location
    let private libraryOutputPath = Path.Combine("bin", "Library.dll")

    let private projectWithReferences () =
        let library =
            (RoslynTestHelpers.CreateProjectInfo (ProjectId.CreateNewId()) "Library.fsproj" []).WithOutputFilePath(libraryOutputPath)

        let app =
            (RoslynTestHelpers.CreateProjectInfo projectId "App.fsproj" [])
                .WithMetadataReferences([ MetadataReference.CreateFromFile coreLibraryPath ])
                .WithProjectReferences([ ProjectReference library.Id ])

        (RoslynTestHelpers.CreateSolution [ library; app ]).GetProject projectId

    [<Fact>]
    let ``Reference rows come from the workspace while the project has no F# options`` () =
        let rows =
            projectWithReferences ()
            |> ObjectBrowserItems.referenceItemsOfProject
            |> Seq.map (fun item ->
                match item.Data with
                | ObjectItemData.Reference(name, ValueSome path, _) -> name, path
                | _ -> item.DisplayText, "")
            |> Seq.toArray

        Assert.Equal<(string * string)[]>(
            [|
                "Library", libraryOutputPath
                Path.GetFileNameWithoutExtension coreLibraryPath, coreLibraryPath
            |],
            rows
        )

    [<Fact>]
    let ``Assemblies beside the projects appear once and leave out the projects' own outputs`` () =
        let project = projectWithReferences ()

        let rows =
            ObjectBrowserItems.referenceItemsOfProjects ObjectBrowserItems.readAssemblyFile project.Solution [| project; project |]
            |> Seq.map _.DisplayText
            |> Seq.toArray

        Assert.Equal<string[]>([| Path.GetFileNameWithoutExtension coreLibraryPath |], rows)

    /// The assemblies Object Browser lists for F# when an F# project and another project reference these files,
    /// and whether the row of another library goes before each.
    let private rowsBeside tryReadAssembly otherLanguage fsharpReferences otherReferences =
        let references paths : seq<MetadataReference> =
            paths |> Seq.map (fun (path: string) -> MetadataReference.CreateFromFile path)

        let app =
            (RoslynTestHelpers.CreateProjectInfo projectId "App.fsproj" []).WithMetadataReferences(references fsharpReferences)

        let other =
            ProjectInfo.Create(
                ProjectId.CreateNewId(),
                VersionStamp.Default,
                "Other",
                "Other",
                otherLanguage,
                metadataReferences = references otherReferences
            )

        let solution = RoslynTestHelpers.CreateSolution [ app; other ]

        let rows =
            ObjectBrowserItems.referenceItemsOfProjects tryReadAssembly solution [| solution.GetProject projectId |]

        let list =
            FSharpObjectList(ObjectListKind.Projects, 0u, ScriptedHost ValueNone, ValueNone, ValueNone, (fun () -> rows))
            :> IVsSimpleObjectList2

        rows
        |> Seq.mapi (fun index row ->
            let mutable field = 0u

            Assert.Equal(VSConstants.S_OK, list.GetCategoryField2(uint32 index, int _LIB_CATEGORY2.LC_PHYSICALCONTAINERTYPE, &field))

            row.DisplayText, enum<_LIBCAT_PHYSICALCONTAINERTYPE> (int field) = _LIBCAT_PHYSICALCONTAINERTYPE.LCPT_GLOBAL)
        |> Seq.toArray

    let private coreLibraryName = Path.GetFileNameWithoutExtension coreLibraryPath
    let private fsharpCorePath = typeof<list<int>>.Assembly.Location

    [<Theory>]
    [<InlineData(LanguageNames.CSharp, true)>]
    [<InlineData(LanguageNames.VisualBasic, true)>]
    [<InlineData(LanguageNames.FSharp, false)>]
    let ``A shared assembly gives way to the other language unless F# compiled it`` (otherLanguage: string, givesWay: bool) =
        let shared = [ coreLibraryPath; fsharpCorePath ]

        Assert.Equal<(string * bool)[]>(
            [| "FSharp.Core", false; coreLibraryName, givesWay |],
            rowsBeside ObjectBrowserItems.readAssemblyFile otherLanguage shared shared
        )

    [<Fact>]
    let ``An assembly gives way only to one the other language lists`` () =
        let references = [ coreLibraryPath ]

        Assert.Equal<(string * bool)[]>(
            [| coreLibraryName, false |],
            rowsBeside ObjectBrowserItems.readAssemblyFile LanguageNames.CSharp references []
        )

        // Nothing is known about a file that cannot be read.
        Assert.Equal<(string * bool)[]>(
            [| coreLibraryName, false |],
            rowsBeside (fun _ -> ValueNone) LanguageNames.CSharp references references
        )

    [<Fact>]
    let ``An assembly gives way to one with its name when their versions are equal`` () =
        let read version isFSharp : AssemblyFileInfo voption =
            ValueSome
                {
                    Version = Version version
                    IsFSharp = isFSharp
                }

        let folder = Path.GetDirectoryName coreLibraryPath
        let referencedByFSharp = coreLibraryPath

        let referencedByCSharp =
            Path.Combine(folder, "..", Path.GetFileName folder, Path.GetFileName coreLibraryPath)

        let givesWay otherVersion =
            let tryRead path =
                read
                    (if path = referencedByFSharp then
                         "2.0.0.0"
                     else
                         otherVersion)
                    false

            rowsBeside tryRead LanguageNames.CSharp [ referencedByFSharp ] [ referencedByCSharp ]

        Assert.Equal<(string * bool)[]>([| coreLibraryName, true |], givesWay "2.0.0.0")
        Assert.Equal<(string * bool)[]>([| coreLibraryName, false |], givesWay "1.0.0.0")

    [<Fact>]
    let ``Both versions of an assembly are listed, and two copies of one version are not`` () =
        let folder = Path.GetDirectoryName coreLibraryPath
        let fileName = Path.GetFileName coreLibraryPath
        let another = Path.Combine(folder, "..", Path.GetFileName folder, fileName)

        let rows anotherVersion =
            let tryRead path : AssemblyFileInfo voption =
                ValueSome
                    {
                        Version = Version(if path = another then anotherVersion else "1.0.0.0")
                        IsFSharp = false
                    }

            rowsBeside tryRead LanguageNames.CSharp [ coreLibraryPath; another; coreLibraryPath ] []
            |> Array.map fst

        Assert.Equal<string[]>([| coreLibraryName; coreLibraryName |], rows "2.0.0.0")
        Assert.Equal<string[]>([| coreLibraryName |], rows "1.0.0.0")

    [<Fact>]
    let ``An assembly file says its version and whether F# compiled it`` () =
        let read (assembly: Reflection.Assembly) =
            match ObjectBrowserItems.readAssemblyFile assembly.Location with
            | ValueSome info -> info.Version, info.IsFSharp
            | ValueNone -> failwith $"'{assembly.Location}' is an assembly"

        for assembly, isFSharp in
            [
                typeof<obj>.Assembly, false
                typeof<Workspace>.Assembly, false
                typeof<list<int>>.Assembly, true
                typeof<FSharpEntity>.Assembly, true
            ] do
            Assert.Equal((assembly.GetName().Version, isFSharp), read assembly)

        let nativeLibrary = Path.Combine(Environment.SystemDirectory, "kernel32.dll")
        Assert.True((ObjectBrowserItems.readAssemblyFile nativeLibrary).IsNone)

    [<Fact>]
    let ``A reference row is found by the path of its assembly`` () =
        let references =
            FSharpObjectList(
                ObjectListKind.References,
                0u,
                ScriptedHost ValueNone,
                ValueNone,
                ValueNone,
                fun () ->
                    ImmutableArray.Create(
                        ObjectBrowserItems.referenceItem projectId "Library" (ValueSome libraryOutputPath),
                        ObjectBrowserItems.referenceItem projectId "Core" (ValueSome coreLibraryPath)
                    )
            )
            :> IVsBrowseContainersList

        let find path =
            let wanted =
                [|
                    VSCOMPONENTSELECTORDATA(``type`` = VSCOMPONENTTYPE.VSCOMPONENTTYPE_ComPlus, bstrFile = path)
                |]

            let mutable index = UInt32.MaxValue
            references.FindContainer(wanted, &index), index

        Assert.Equal((VSConstants.S_OK, 1u), find coreLibraryPath)
        Assert.Equal((VSConstants.E_FAIL, 0u), find "Other.dll")

    [<Fact>]
    let ``Only an added or removed reference counts as a reference change`` () =
        let project = projectWithReferences ()

        let changes (edit: Project -> Project) =
            let edited = edit project
            ObjectBrowserItems.haveReferencesChanged project edited, ObjectBrowserItems.haveReferencesChanged edited project

        Assert.Equal((true, true), changes (fun project -> project.RemoveMetadataReference(Seq.exactlyOne project.MetadataReferences)))
        Assert.Equal((true, true), changes (fun project -> project.RemoveProjectReference(Seq.exactlyOne project.ProjectReferences)))
        Assert.Equal((false, false), changes (fun project -> project.AddDocument("New.fs", "module New").Project))

    [<Fact>]
    let ``Project category fields report a visible project node`` () =
        let host = ScriptedHost ValueNone
        let root = projectsList host 0u

        let mutable field = 0u
        Assert.Equal(VSConstants.S_OK, root.GetCategoryField2(0u, int LIB_CATEGORY.LC_VISIBILITY, &field))
        Assert.Equal(uint32 _LIBCAT_VISIBILITY.LCV_VISIBLE, field)

        Assert.Equal(VSConstants.S_OK, root.GetCategoryField2(0u, int LIB_CATEGORY.LC_LISTTYPE, &field))
        Assert.Equal(uint32 _LIB_LISTTYPE.LLT_NAMESPACES ||| uint32 _LIB_LISTTYPE.LLT_CLASSES, field)

    /// "No item" is how the shell asks about the list as a whole. While that was rejected, every row was
    /// drawn as a leaf in both windows.
    [<Fact>]
    let ``The list type is answered without an item`` () =
        let root = projectsList (ScriptedHost ValueNone) 0u

        let mutable field = 0u
        Assert.Equal(VSConstants.S_OK, root.GetCategoryField2(UInt32.MaxValue, int LIB_CATEGORY.LC_LISTTYPE, &field))
        Assert.Equal(uint32 _LIB_LISTTYPE.LLT_NAMESPACES ||| uint32 _LIB_LISTTYPE.LLT_CLASSES, field)

        Assert.Equal(VSConstants.S_OK, root.GetCategoryField2(UInt32.MaxValue, int _LIB_CATEGORY2.LC_HIERARCHYTYPE, &field))
        Assert.Equal(uint32 _LIBCAT_HIERARCHYTYPE.LCHT_UNKNOWN, field)

    [<Fact>]
    let ``Request flags are not reported back as tree flags`` () =
        let root = projectsList (ScriptedHost ValueNone) 7u

        let mutable treeFlags = UInt32.MaxValue
        Assert.Equal(VSConstants.E_NOTIMPL, root.GetFlags(&treeFlags))
        Assert.Equal(0u, treeFlags)

    [<Fact>]
    let ``Class View root also offers the hierarchy folder`` () =
        let host = ScriptedHost ValueNone
        let root = projectsList host classViewFlags

        let mutable field = 0u
        root.GetCategoryField2(0u, int LIB_CATEGORY.LC_LISTTYPE, &field) |> ignore

        Assert.Equal(
            uint32 _LIB_LISTTYPE.LLT_NAMESPACES
            ||| uint32 _LIB_LISTTYPE.LLT_CLASSES
            ||| uint32 _LIB_LISTTYPE.LLT_HIERARCHY,
            field
        )

    let private symbolsOf source =
        let document = RoslynTestHelpers.GetFsDocument source

        let _, results =
            document.GetFSharpParseAndCheckResultsAsync("ObjectBrowserListTests")
            |> CancellableTask.runSynchronouslyWithoutCancellation

        ObjectBrowserItems.projectSymbols results.PartialAssemblySignature results.ProjectContext

    let private shapesSource =
        """
namespace Shapes

type IShape =
    abstract Area: float

type IRoundShape =
    inherit IShape

[<AbstractClass>]
type NamedShape(name: string) =
    member _.Name = name
    member private _.Secret = name
    abstract Describe: unit -> string
    default _.Describe() = name

type Circle(radius: float) =
    inherit NamedShape("circle")
    member _.Radius = radius

type Level =
    | Low = 0
    | High = 1

type Token =
    | Number of value: int * scale: float
    | Word of string
    | Lazy of (unit -> string)
    | End

type IGauge =
    abstract Level: int
    abstract Limit: int with get, set
    abstract Reset: unit -> unit

    [<CLIEvent>]
    abstract Changed: IEvent<System.EventHandler, System.EventArgs>

type Gauge() =
    let changed = Event<System.EventHandler, System.EventArgs>()

    interface IGauge with
        member _.Level = 1

        member _.Limit
            with get () = 2
            and set _ = ()

        member _.Reset() = ()

        [<CLIEvent>]
        member _.Changed = changed.Publish

type SmallGauge() =
    inherit Gauge()

module Geometry =
    type Segment = { Length: float }

    module Constants =
        let tau = 6.28
"""

    let private shapes = lazy (symbolsOf shapesSource)

    let private typeNamed name =
        shapes.Value.Types |> Seq.find (fun entity -> entity.DisplayName = name)

    let private rowTexts (rows: ObjectListItem seq) =
        rows |> Seq.map _.DisplayText |> Seq.toArray

    [<Fact>]
    let ``Everything nested in a module is listed inside the module's namespace`` () =
        let types = shapes.Value.Types

        Assert.Empty(ObjectBrowserItems.globalTypeItems projectId "Shapes" types)

        let ns =
            ObjectBrowserItems.namespaceItems projectId "Shapes" types |> Seq.exactlyOne

        Assert.Equal("Shapes", ns.DisplayText)

        Assert.Equal<string[]>(
            [|
                "Circle"
                "Gauge"
                "Geometry"
                "Geometry.Constants"
                "Geometry.Segment"
                "IGauge"
                "IRoundShape"
                "IShape"
                "Level"
                "NamedShape"
                "SmallGauge"
                "Token"
            |],
            types |> ObjectBrowserItems.typeItems projectId "Shapes" |> rowTexts
        )

    [<Fact>]
    let ``Generic types are listed with their type parameters`` () =
        let symbols =
            symbolsOf
                """
namespace Shapes

type Box<'Content> = { Content: 'Content }

module Boxes =
    type Pair<'First, 'Second> = Pair of 'First * 'Second
"""

        let namesOf types =
            types |> ObjectBrowserItems.typeItems projectId "Shapes" |> rowTexts

        Assert.Equal<string[]>([| "Box<'Content>"; "Boxes"; "Boxes.Pair<'First, 'Second>" |], namesOf symbols.Types)

        let collections =
            symbols.ReferencedAssemblies
            |> Seq.collect (ObjectBrowserItems.typesOfAssembly symbols.IsListed)
            |> Seq.filter (fun entity -> entity.DisplayName = "KeyCollection")
            |> namesOf

        Assert.Contains("Dictionary<'TKey, 'TValue>.KeyCollection", collections)

    [<Fact>]
    let ``Abbreviations are listed like other types and names without the backticks of source`` () =
        let symbols =
            symbolsOf
                """
namespace Shapes

type ``lazy``<'T> = System.Lazy<'T>

module Aliases =
    type Id = int
    type Row<'Key, 'Value> = System.Collections.Generic.KeyValuePair<'Key, 'Value>

    let ``total area`` = 1.0
    let (+!) (left: Id) (right: Id) = left + right
"""

        Assert.Equal<string[]>(
            [| "Aliases"; "Aliases.Id"; "Aliases.Row<'Key, 'Value>"; "lazy<'T>" |],
            symbols.Types |> ObjectBrowserItems.typeItems projectId "Shapes" |> rowTexts
        )

        Assert.Equal<string[]>(
            [| "(+!): Id -> Id -> Id"; "total area: float" |],
            symbols.Types
            |> Seq.find _.IsFSharpModule
            |> ObjectBrowserItems.memberItems projectId "Shapes" symbols.IsListed []
            |> rowTexts
        )

        let fsharpCoreTypes =
            symbols.ReferencedAssemblies
            |> Seq.find (fun assembly -> assembly.SimpleName = "FSharp.Core")
            |> ObjectBrowserItems.typesOfAssembly symbols.IsListed
            |> ObjectBrowserItems.typeItems projectId "FSharp.Core"
            |> rowTexts

        Assert.Contains("lazy<'T>", fsharpCoreTypes)
        Assert.Contains("IEvent<'T>", fsharpCoreTypes)

    [<Theory>]
    [<InlineData("Pair<'Left, 'Right>")>]
    [<InlineData("Pair<Left, Right>")>]
    let ``A generic type is found by its F# name and by its C# name`` (name: string) =
        let symbols =
            symbolsOf
                """
namespace Shapes

type Other<'Left> = { Only: 'Left }
type Pair<'Left, 'Right> = { Left: 'Left; Right: 'Right }
"""

        let types =
            FSharpObjectList(
                ObjectListKind.Types,
                0u,
                ScriptedHost(ValueSome symbols),
                ValueNone,
                ValueNone,
                fun () -> symbols.Types |> ObjectBrowserItems.typeItems projectId "Shapes"
            )
            :> IVsSimpleObjectList2

        let mutable index = 0u
        Assert.Equal(VSConstants.S_OK, types.LocateNavInfoNode(FSharpNavInfoNode(name, _LIB_LISTTYPE.LLT_CLASSES), &index))
        Assert.Equal("Pair<'Left, 'Right>", textOf types index)

    [<Fact>]
    let ``Member rows use F# names and list an abstract member with a default once`` () =
        Assert.Equal<string[]>(
            [|
                "Describe: unit -> string"
                "Name: string"
                "Secret: string"
                "new: string -> NamedShape"
            |],
            typeNamed "NamedShape"
            |> ObjectBrowserItems.memberItems projectId "Shapes" shapes.Value.IsListed []
            |> rowTexts
        )

    [<Fact>]
    let ``Union case rows show what the case carries`` () =
        let rows =
            typeNamed "Token"
            |> ObjectBrowserItems.memberItems projectId "Shapes" shapes.Value.IsListed []
            |> rowTexts

        Assert.Contains("Number of value: int * scale: float", rows)
        Assert.Contains("Word of string", rows)
        Assert.Contains("Lazy of (unit -> string)", rows)
        Assert.Contains("End", rows)

    [<Theory>]
    [<InlineData("Gauge",
                 "IGauge.Changed: IEvent<EventHandler,EventArgs>|IGauge.Level: int|IGauge.Limit: int|IGauge.Reset: unit -> unit|new: unit -> Gauge")>]
    [<InlineData("SmallGauge", "new: unit -> SmallGauge")>]
    let ``Members that implement an interface carry its name and are not inherited`` (name: string, expected: string) =
        let rows =
            typeNamed name
            |> ObjectBrowserItems.memberItems projectId "TestProject" shapes.Value.IsListed []

        Assert.Equal<string>(expected, rows |> rowTexts |> String.concat "|")

    [<Fact>]
    let ``An enum lists the names of its values and nothing else of its own`` () =
        let ownMembersOf (entity: FSharpEntity) isListed =
            entity
            |> ObjectBrowserItems.memberItems projectId "Shapes" isListed []
            |> Seq.filter (fun row ->
                match row.Data with
                | ObjectItemData.Member(_, _, isInherited) -> not isInherited
                | _ -> false)
            |> rowTexts

        let symbols = shapes.Value

        let fromMetadata =
            symbols.ReferencedAssemblies
            |> Seq.collect (ObjectBrowserItems.typesOfAssembly symbols.IsListed)
            |> Seq.find (fun entity -> entity.TryFullName = Some "System.StringSplitOptions")

        Assert.Equal<string[]>([| "High"; "Low" |], ownMembersOf (typeNamed "Level") symbols.IsListed |> Array.sort)

        let rows = ownMembersOf fromMetadata symbols.IsListed
        Assert.Contains("RemoveEmptyEntries", rows)
        Assert.DoesNotContain("value__: int", rows)

    [<Fact>]
    let ``Constructors and private members of a base type are not inherited`` () =
        let rows =
            typeNamed "Circle"
            |> ObjectBrowserItems.memberItems projectId "Shapes" shapes.Value.IsListed []
            |> rowTexts

        Assert.Contains("Name: string", rows)
        Assert.Contains("new: float -> Circle", rows)
        Assert.DoesNotContain("new: string -> NamedShape", rows)
        Assert.DoesNotContain("Secret: string", rows)

    let private nameOf (node: IVsNavInfoNode) =
        let mutable name = null
        node.get_Name (&name) |> ignore
        name

    let private namesOf (enumerate: IVsEnumNavInfoNodes) =
        let nodes = Array.zeroCreate<IVsNavInfoNode> 8
        let mutable fetched = 0u
        enumerate.Next(uint32 nodes.Length, nodes, &fetched) |> ignore

        nodes |> Array.truncate (int fetched) |> Array.map nameOf

    let private navInfoOf (list: IVsSimpleObjectList2) index =
        let mutable navInfo = null
        Assert.Equal(VSConstants.S_OK, list.GetNavInfo(index, &navInfo))
        navInfo

    let private navPathOf list index =
        let mutable enumerate = null

        (navInfoOf list index).EnumPresentationNodes(classViewFlags, &enumerate)
        |> ignore

        namesOf enumerate

    let private indexOf (list: IVsSimpleObjectList2) name =
        let mutable index = 0u
        Assert.Equal(VSConstants.S_OK, list.LocateNavInfoNode(FSharpNavInfoNode(name, _LIB_LISTTYPE.LLT_CLASSES), &index))
        index

    [<Theory>]
    [<InlineData(true)>]
    [<InlineData(false)>]
    let ``The path to anything in an assembly goes through its project in Class View only`` (isClassView: bool) =
        let flags = if isClassView then classViewFlags else 0u

        let references =
            FSharpObjectList(
                ObjectListKind.References,
                flags,
                ScriptedHost(ValueSome shapes.Value),
                ValueNone,
                ValueNone,
                fun () -> ImmutableArray.Create(ObjectBrowserItems.referenceItem projectId "FSharp.Core" ValueNone)
            )
            :> IVsSimpleObjectList2

        let assembly =
            [|
                if isClassView then
                    "TestProject"
                    SR.ObjectBrowserProjectReferences()

                "FSharp.Core"
            |]

        let _, namespaces =
            childList references 0u (uint32 _LIB_LISTTYPE.LLT_NAMESPACES) flags

        let core = indexOf namespaces "Microsoft.FSharp.Core"

        let _, types = childList namespaces core (uint32 _LIB_LISTTYPE.LLT_CLASSES) flags

        let optionModule = indexOf types "OptionModule"

        let _, members =
            childList types optionModule (uint32 _LIB_LISTTYPE.LLT_MEMBERS) flags

        Assert.Equal<string[]>(assembly, navPathOf references 0u)
        Assert.Equal<string[]>([| yield! assembly; "Microsoft.FSharp.Core" |], navPathOf namespaces core)
        Assert.Equal<string[]>([| yield! assembly; "Microsoft.FSharp.Core"; "OptionModule" |], navPathOf types optionModule)

        Assert.Equal<string[]>(
            [|
                yield! assembly
                "Microsoft.FSharp.Core"
                "OptionModule"
                textOf members 0u
            |],
            navPathOf members 0u
        )

    [<Fact>]
    let ``Paths in Class View follow the project row that is shown while a rename is on its way`` () =
        let host = ScriptedHost(ValueSome shapes.Value)
        let projects = projectsList host classViewFlags
        host.ProjectName <- "Renamed"

        let _, namespaces =
            childList projects 0u (uint32 _LIB_LISTTYPE.LLT_NAMESPACES) classViewFlags

        let ns = textOf namespaces 0u

        let _, types =
            childList namespaces 0u (uint32 _LIB_LISTTYPE.LLT_CLASSES) classViewFlags

        Assert.Equal<string[]>([| "TestProject" |], navPathOf projects 0u)
        Assert.Equal<string[]>([| "TestProject"; ns |], navPathOf namespaces 0u)
        Assert.Equal<string[]>([| "TestProject"; ns; textOf types 0u |], navPathOf types 0u)

    [<Fact>]
    let ``What a type gets from another assembly is found in that assembly`` () =
        let symbols =
            symbolsOf
                """
namespace Shapes

type ShapeException() =
    inherit System.ArgumentException()

type UnknownShapeException() =
    inherit ShapeException()

    interface System.IDisposable with
        member _.Dispose() = ()
"""

        let coreLibrary =
            symbols.ReferencedAssemblies
            |> Seq.find (fun assembly ->
                ObjectBrowserItems.typesOfAssembly symbols.IsListed assembly
                |> Seq.exists (fun entity -> entity.TryFullName = Some "System.ArgumentException"))

        let entity =
            symbols.Types
            |> Seq.find (fun entity -> entity.DisplayName = "UnknownShapeException")

        let librariesOf (rows: ObjectListItem seq) =
            rows
            |> Seq.chooseV (fun row ->
                match row.DisplayText, row.NavPath with
                | ("new: unit -> UnknownShapeException" | "ParamName: string" | "ShapeException" | "IDisposable" as name), ValueSome path ->
                    ValueSome(name, path.Library)
                | _ -> ValueNone)
            |> Seq.toArray

        Assert.Equal<(string * string)[]>(
            [|
                "new: unit -> UnknownShapeException", "Shapes"
                "ParamName: string", coreLibrary.SimpleName
            |],
            entity
            |> ObjectBrowserItems.memberItems projectId "Shapes" symbols.IsListed []
            |> librariesOf
        )

        Assert.Equal<(string * string)[]>(
            [| "IDisposable", coreLibrary.SimpleName; "ShapeException", "Shapes" |],
            entity |> ObjectBrowserItems.baseTypeItems projectId "Shapes" [] |> librariesOf
        )

    [<Fact>]
    let ``What a generic base type declares is listed with the arguments the derived type gives it`` () =
        let symbols =
            symbolsOf
                """
namespace Shapes

type IHolder<'Held> =
    abstract Held: 'Held

[<AbstractClass>]
type Box<'Content>(content: 'Content) =
    member _.Content = content
    member _.Swap(other: 'Content, tag: 'Tag) = content, tag
    abstract Size: 'Content -> int

type Shelf<'Item>(items: 'Item list) =
    inherit Box<'Item list>(items)
    override _.Size items = items.Length

type IntShelf() =
    inherit Shelf<int>([])

    interface IHolder<Shelf<string>> with
        member _.Held = Shelf []
"""

        let list kind (rows: ImmutableArray<ObjectListItem>) =
            FSharpObjectList(kind, 0u, ScriptedHost(ValueSome symbols), ValueNone, ValueNone, (fun () -> rows)) :> IVsSimpleObjectList2

        let types = symbols.Types |> ObjectBrowserItems.typeItems projectId "Shapes"

        let textsOf (rows: IVsSimpleObjectList2) =
            [| for index in 0u .. itemCount rows - 1u -> textOf rows index |]

        let basesOf rows index =
            childList rows index (uint32 _LIB_LISTTYPE.LLT_USESCLASSES) 0u |> snd

        let membersOf rows index =
            childList rows index (uint32 _LIB_LISTTYPE.LLT_MEMBERS) 0u |> snd

        let typeList = list ObjectListKind.Types types
        let intShelf = indexOf typeList "IntShelf"

        let bases = basesOf typeList intShelf
        Assert.Equal<string[]>([| "IHolder<Shelf<string>>"; "Shelf<int>" |], textsOf bases)
        Assert.Equal<string[]>([| "Held: Shelf<string>" |], textsOf (membersOf bases 0u))
        Assert.Equal<string[]>([| "Box<int list>" |], textsOf (basesOf bases 1u))
        Assert.Contains("new: int list -> Shelf<int>", textsOf (membersOf bases 1u))

        let members = membersOf typeList intShelf

        let inherited =
            textsOf members
            |> Seq.filter (fun text ->
                text.StartsWith("Content", StringComparison.Ordinal)
                || text.StartsWith("S", StringComparison.Ordinal))
            |> Seq.sort
            |> Seq.toArray

        // `Size` is declared in `Box` and overridden in `Shelf`, and with the arguments it is one member.
        Assert.Equal<string[]>(
            [|
                "Content: int list"
                "Size: int list -> int"
                "Swap: int list * 'Tag -> int list * 'Tag"
            |],
            inherited
        )

        // The path leads to the declaration, where the type has parameters.
        let content = textsOf members |> Array.findIndex ((=) "Content: int list") |> uint32
        Assert.Equal<string[]>([| "Shapes"; "Shapes"; "Box<'Content>"; "Content: 'Content" |], navPathOf members content)
        Assert.Equal<string[]>([| "Shapes"; "Shapes"; "Shelf<'Item>" |], navPathOf bases 1u)
        Assert.Equal(content, indexOf members "Content: 'Content")
        Assert.Equal(1u, indexOf bases "Shelf<Item>")

    /// What the C# library shows for the members of a type: the format of Roslyn's `CSharpLibraryService`.
    let private csharpMemberFormat =
        SymbolDisplayFormat(
            typeQualificationStyle = SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
            genericsOptions =
                (SymbolDisplayGenericsOptions.IncludeTypeParameters
                 ||| SymbolDisplayGenericsOptions.IncludeVariance),
            memberOptions =
                (SymbolDisplayMemberOptions.IncludeExplicitInterface
                 ||| SymbolDisplayMemberOptions.IncludeParameters),
            parameterOptions = SymbolDisplayParameterOptions.IncludeType,
            miscellaneousOptions = SymbolDisplayMiscellaneousOptions.UseSpecialTypes
        )

    [<Theory>]
    [<InlineData("System.String")>]
    [<InlineData("System.Decimal")>]
    [<InlineData("System.Array")>]
    [<InlineData("System.BitConverter")>]
    [<InlineData("System.DateTime")>]
    [<InlineData("System.StringSplitOptions")>]
    [<InlineData("System.Tuple")>]
    [<InlineData("System.AppDomain")>]
    [<InlineData("System.Threading.Interlocked")>]
    [<InlineData("System.Collections.Generic.List`1")>]
    [<InlineData("System.Collections.Generic.Dictionary`2")>]
    [<InlineData("System.Collections.Generic.Dictionary`2.KeyCollection")>]
    [<InlineData("System.Runtime.InteropServices.Marshal")>]
    [<InlineData("System.Runtime.CompilerServices.Unsafe")>]
    [<InlineData("System.Threading.Tasks.Task`1")>]
    [<InlineData("System.Numerics.BigInteger")>]
    [<InlineData("System.Linq.Enumerable")>]
    let ``Canonical nodes name the members of a shared assembly as its C# row does`` (typeName: string) =
        let symbols = shapes.Value

        let entity =
            symbols.ReferencedAssemblies
            |> Seq.collect (ObjectBrowserItems.typesOfAssembly symbols.IsListed)
            |> Seq.find (fun entity -> entity.TryFullName = Some typeName)

        let compilation =
            CSharpCompilation.Create(
                "Names",
                references =
                    (symbols.ReferencedAssemblies
                     |> Seq.choose _.FileName
                     |> Seq.map (fun path -> MetadataReference.CreateFromFile path :> MetadataReference))
            )

        let metadataName = typeName.Replace(".KeyCollection", "+KeyCollection")

        let csharpNames =
            compilation.GetTypeByMetadataName(metadataName).GetMembers()
            // FCS does not report the names of tuple items.
            |> Seq.map _.ToDisplayString(csharpMemberFormat).Replace("(TKey Key, TValue Value)", "(TKey, TValue)")
            |> Seq.toArray

        let unknown =
            entity
            |> ObjectBrowserItems.memberItems projectId "Core" symbols.IsListed []
            |> Seq.filter (fun row ->
                match row.Data with
                | ObjectItemData.Member(isInherited = isInherited) -> not isInherited
                | _ -> false)
            |> Seq.chooseV (fun row -> row.NavPath |> ValueOption.bind _.CanonicalMember)
            |> Seq.filter (fun name -> not (Array.contains name csharpNames))
            |> Seq.toArray

        Assert.Equal<string[]>([||], unknown)

    [<Fact>]
    let ``A member of a shared assembly is found by the name its C# row has`` () =
        let symbols = shapes.Value

        let text =
            symbols.ReferencedAssemblies
            |> Seq.collect (ObjectBrowserItems.typesOfAssembly symbols.IsListed)
            |> Seq.find (fun entity -> entity.TryFullName = Some "System.String")

        let rows =
            text
            |> ObjectBrowserItems.memberItems projectId "System.Runtime" symbols.IsListed []

        let members =
            FSharpObjectList(ObjectListKind.Members, 0u, ScriptedHost(ValueSome symbols), ValueNone, ValueNone, (fun () -> rows))
            :> IVsSimpleObjectList2

        let index = indexOf members "IndexOf(string, int)"
        Assert.Equal("IndexOf: string * int -> int", textOf members index)
        Assert.Equal(index, indexOf members "IndexOf: string * int -> int")

        let mutable canonical = null
        (navInfoOf members index).EnumCanonicalNodes(&canonical) |> ignore
        Assert.Equal<string[]>([| "System.Runtime"; "System"; "String"; "IndexOf(string, int)" |], namesOf canonical)

    let private searchOnce symbols kind searchText (rows: ObjectListItem seq) =
        ObjectBrowserItems.search (fun _ -> symbols) (fun _ -> 0u) kind searchText (fun () -> ImmutableArray.CreateRange rows) ()

    [<Theory>]
    [<InlineData("Radius")>]
    [<InlineData("Circle.Radius")>]
    [<InlineData("shapes.circle.rad")>]
    let ``A search finds a member by its own and by its qualified name`` (searchText: string) =
        Assert.Equal<string[]>(
            [| "Radius: float" |],
            [| ObjectBrowserItems.projectItem projectId "Shapes" |]
            |> searchOnce (ValueSome shapes.Value) ObjectListKind.Members searchText
            |> rowTexts
        )

    [<Fact>]
    let ``A search finds what a referenced assembly declares and its path starts with the assembly`` () =
        let find (symbols: ProjectSymbols voption) rows =
            rows
            |> searchOnce symbols ObjectListKind.Types "Core.OptionModule"
            |> Seq.map (fun row -> row.DisplayText, row.NavPath |> ValueOption.map _.Library)
            |> Seq.toArray

        let project = ObjectBrowserItems.projectItem projectId "Shapes"
        let reference = ObjectBrowserItems.referenceItem projectId "FSharp.Core" ValueNone
        let symbols = ValueSome shapes.Value

        Assert.Equal<(string * string voption)[]>([| "OptionModule", ValueSome "FSharp.Core" |], find symbols [| project; reference |])
        Assert.Empty(find symbols [| project |])

        // One row stands for everything in the project that is not checked yet.
        Assert.Equal<(string * string voption)[]>([| SR.ObjectBrowserPending(), ValueNone |], find ValueNone [| project; reference |])

    [<Fact>]
    let ``A repeated search reads the assemblies again only when the references have moved`` () =
        let symbols = ref shapes.Value
        let version = ref 1u

        let find =
            ObjectBrowserItems.search (fun _ -> ValueSome symbols.Value) (fun _ -> version.Value) ObjectListKind.Types "e" (fun () ->
                ImmutableArray.Create(
                    ObjectBrowserItems.projectItem projectId "Shapes",
                    ObjectBrowserItems.referenceItem projectId "FSharp.Core" ValueNone
                ))

        let librariesFound () =
            find ()
            |> Seq.chooseV _.NavPath
            |> Seq.map _.Library
            |> Seq.distinct
            |> Seq.toArray

        Assert.Equal<string[]>([| "Shapes"; "FSharp.Core" |], librariesFound ())

        symbols.Value <-
            { shapes.Value with
                Types = ImmutableArray.Empty
                ReferencedAssemblies = ImmutableArray.Empty
            }

        Assert.Equal<string[]>([| "FSharp.Core" |], librariesFound ())

        version.Value <- 2u
        Assert.Equal<string[]>([||], librariesFound ())

    [<Theory>]
    [<InlineData(_VSOBSEARCHOPTIONS.VSOBSO_NONE, false)>]
    [<InlineData(_VSOBSEARCHOPTIONS.VSOBSO_LOOKINREFS, true)>]
    let ``A search below a project looks in its references when it is told to`` (options: _VSOBSEARCHOPTIONS, expected: bool) =
        let mutable asked = ValueNone

        let host =
            { new ScriptedHost(ValueSome emptySymbols) with
                override _.OnSearch search = asked <- ValueSome search
            }

        let criteria =
            [| VSOBSEARCHCRITERIA2(szName = "Text", grfOptions = uint32 options) |]

        let mutable found = null

        (projectsList host 0u).GetList2(0u, uint32 _LIB_LISTTYPE.LLT_CLASSES, uint32 _LIB_LISTFLAGS.LLF_USESEARCHFILTER, criteria, &found)
        |> ignore

        Assert.Equal(
            ValueSome
                {
                    Text = "Text"
                    LooksInReferences = expected
                },
            asked
        )

    [<Fact>]
    let ``A referenced assembly lists only what the project can use`` () =
        let symbols = shapes.Value

        // `mscorlib` may be a facade here, so the assembly is found by what it declares.
        let coreLibrary, everything =
            symbols.ReferencedAssemblies
            |> Seq.pick (fun assembly ->
                let types = ObjectBrowserItems.typesOfAssembly (fun _ -> true) assembly

                if types |> Seq.exists (fun entity -> entity.TryFullName = Some "System.Object") then
                    Some(assembly, types)
                else
                    None)

        let listed = ObjectBrowserItems.typesOfAssembly symbols.IsListed coreLibrary

        Assert.Contains("<Module>", everything |> Seq.map _.CompiledName)
        Assert.DoesNotContain("<Module>", listed |> Seq.map _.CompiledName)

        // A protected member is of use to a derived type, so it stays.
        Assert.Contains(
            "MemberwiseClone: unit -> obj",
            listed
            |> Seq.find (fun entity -> entity.TryFullName = Some "System.Object")
            |> ObjectBrowserItems.memberItems projectId "Core" symbols.IsListed []
            |> rowTexts
        )

    [<Fact>]
    let ``A constructor from metadata returns its type`` () =
        let symbols = shapes.Value

        let version =
            symbols.ReferencedAssemblies
            |> Seq.collect (ObjectBrowserItems.typesOfAssembly symbols.IsListed)
            |> Seq.find (fun entity -> entity.TryFullName = Some "System.Version")

        let rows =
            version
            |> ObjectBrowserItems.memberItems projectId "Core" symbols.IsListed []
            |> rowTexts

        Assert.Contains("new: string -> Version", rows)

    [<Fact>]
    let ``Internal modules of a referenced F# assembly are not listed`` () =
        let symbols = shapes.Value

        let fsharpCore =
            symbols.ReferencedAssemblies
            |> Seq.find (fun assembly -> assembly.SimpleName = "FSharp.Core")

        let notPublic isListed =
            ObjectBrowserItems.typesOfAssembly isListed fsharpCore
            |> Seq.filter (fun entity -> not entity.Accessibility.IsPublic)

        Assert.NotEmpty(notPublic (fun _ -> true))
        Assert.Empty(notPublic symbols.IsListed)

    [<Theory>]
    [<InlineData("Geometry", false)>]
    [<InlineData("IShape", false)>]
    [<InlineData("IRoundShape", true)>]
    [<InlineData("Circle", true)>]
    let ``Only a type with something above it expands`` (name: string, expected: bool) =
        let rows = [| typeNamed name |] |> ObjectBrowserItems.typeItems projectId "Shapes"

        let list =
            FSharpObjectList(ObjectListKind.Types, 0u, ScriptedHost ValueNone, ValueNone, ValueNone, (fun () -> rows))
            :> IVsSimpleObjectList2

        let mutable expandable = -1
        Assert.Equal(VSConstants.S_OK, list.GetExpandable3(0u, 0u, &expandable))
        Assert.Equal((if expected then 1 else 0), expandable)
