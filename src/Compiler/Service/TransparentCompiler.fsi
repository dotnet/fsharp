namespace FSharp.Compiler.CodeAnalysis.TransparentCompiler

open Internal.Utilities.Collections

open FSharp.Compiler.AbstractIL.ILBinaryReader
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.CompilerConfig
open FSharp.Compiler.CompilerImports
open FSharp.Compiler.CheckBasics
open FSharp.Compiler.Diagnostics
open FSharp.Compiler.DiagnosticsLogger
open FSharp.Compiler.ScriptClosure
open FSharp.Compiler.Symbols
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.Text
open FSharp.Compiler.ParseAndCheckInputs
open FSharp.Compiler.GraphChecking
open FSharp.Compiler.Syntax
open FSharp.Compiler.NameResolution
open FSharp.Compiler.TypedTree
open FSharp.Compiler.CheckDeclarations
open FSharp.Compiler.EditorServices
open FSharp.Compiler.CodeAnalysis.ProjectSnapshot

/// Accumulated results of type checking. The minimum amount of state in order to continue type-checking following files.
[<NoEquality; NoComparison>]
type internal TcInfo =
    {
        tcState: TcState
        tcEnvAtEndOfFile: TcEnv

        /// Disambiguation table for module names
        moduleNamesDict: ModuleNamesDict

        topAttribs: TopAttribs option

        latestCcuSigForFile: ModuleOrNamespaceType option

        /// Accumulated diagnostics, last file first
        tcDiagnosticsRev: PhasedDiagnostic[] list

        tcDependencyFiles: string list

        sigNameOpt: (string * QualifiedNameOfFile) option

        graphNode: NodeToTypeCheck option

        stateContainsNodes: Set<NodeToTypeCheck>

        /// Ids of the TcIntermediate results that were used to build this state
        tcIntermediateIds: Set<int>

        sink: TcResultsSinkImpl list
    }

[<NoEquality; NoComparison>]
type internal TcIntermediate =
    {
        /// Unique for each computation, so results computed from different upstream results can be told apart
        id: int

        finisher: Finisher<NodeToTypeCheck, TcState, PartialResult>

        /// Disambiguation table for module names
        moduleNamesDict: ModuleNamesDict

        /// Accumulated diagnostics, last file first
        tcDiagnosticsRev: PhasedDiagnostic array list
        tcDependencyFiles: string list
        sink: TcResultsSinkImpl
    }

/// Things we need to start parsing and checking files for a given project snapshot
type internal BootstrapInfo =
    { Id: int
      AssemblyName: string
      OutFile: string
      TcConfig: TcConfig
      TcImports: TcImports
      TcGlobals: TcGlobals
      InitialTcInfo: TcInfo
      LoadedSources: (range * FSharpFileSnapshot) list
      LoadClosure: LoadClosure option
      LastFileName: string
      ImportsInvalidatedByTypeProvider: Event<unit> }

type internal TcIntermediateResult = TcInfo * TcResultsSinkImpl * CheckedImplFile option * string

[<RequireQualifiedAccess>]
type internal DependencyGraphType =

    /// A dependency graph for a single file - it will contain this file and all files before it,
    /// except the other implementation files backed by a signature
    | File

    /// A dependency graph for a single file - it will be missing files which this file does not depend on
    | FileDependencies

    /// A dependency graph for a project - it will contain all files in the project
    | Project

    /// A dependency graph for a project without the implementation files that have a signature file
    | ProjectSignatures

[<System.Runtime.CompilerServices.Extension; Class>]
type internal Extensions =

    /// The key of the dependency graph of the snapshot's source files. The graph is computed from their syntax trees,
    /// which depend on the parsing options (for example the defines) as well as on the file names and versions.
    [<System.Runtime.CompilerServices.Extension>]
    static member DependencyGraphKey:
        projectSnapshot: ProjectSnapshotBase<#IFileSnapshot> * graphType: DependencyGraphType ->
            ICacheKey<FSharpProjectIdentifier * DependencyGraphType * string, string>

[<Experimental("This FCS type is experimental and will likely change or be removed in the future.")>]
type CacheSizes =
    { ParseFileKeepStrongly: int
      ParseFileKeepWeakly: int
      ParseFileWithoutProjectKeepStrongly: int
      ParseFileWithoutProjectKeepWeakly: int
      ParseAndCheckFileInProjectKeepStrongly: int
      ParseAndCheckFileInProjectKeepWeakly: int
      ParseAndCheckAllFilesInProjectKeepStrongly: int
      ParseAndCheckAllFilesInProjectKeepWeakly: int
      ParseAndCheckProjectKeepStrongly: int
      ParseAndCheckProjectKeepWeakly: int
      FrameworkImportsKeepStrongly: int
      FrameworkImportsKeepWeakly: int
      BootstrapInfoStaticKeepStrongly: int
      BootstrapInfoStaticKeepWeakly: int
      BootstrapInfoKeepStrongly: int
      BootstrapInfoKeepWeakly: int
      TcLastFileKeepStrongly: int
      TcLastFileKeepWeakly: int
      TcIntermediateKeepStrongly: int
      TcIntermediateKeepWeakly: int
      DependencyGraphKeepStrongly: int
      DependencyGraphKeepWeakly: int
      ProjectExtrasKeepStrongly: int
      ProjectExtrasKeepWeakly: int
      AssemblyDataKeepStrongly: int
      AssemblyDataKeepWeakly: int
      SemanticClassificationKeepStrongly: int
      SemanticClassificationKeepWeakly: int
      ItemKeyStoreKeepStrongly: int
      ItemKeyStoreKeepWeakly: int
      ScriptClosureKeepStrongly: int
      ScriptClosureKeepWeakly: int }

    static member Create: sizeFactor: int -> CacheSizes

type internal CompilerCaches =

    new: cacheSizes: CacheSizes -> CompilerCaches

    member AssemblyData: AsyncMemoize<FSharpProjectIdentifier, string * string, ProjectAssemblyDataResult>

    member BootstrapInfo: AsyncMemoize<FSharpProjectIdentifier, string, BootstrapInfo option * FSharpDiagnostic array>

    member ParsingTcConfig: AsyncMemoize<FSharpProjectIdentifier, string, TcConfig option * FSharpDiagnostic array>

    member BootstrapInfoStatic:
        AsyncMemoize<FSharpProjectIdentifier, string * string, int * TcImports * TcGlobals * TcInfo * Event<unit>>

    member DependencyGraph:
        AsyncMemoize<
            FSharpProjectIdentifier * DependencyGraphType * string,
            string,
            Graph<NodeToTypeCheck> * Graph<FileIndex>
         >

    member FrameworkImports: AsyncMemoize<string, FrameworkImportsCacheKey, TcGlobals * TcImports>

    member ItemKeyStore: AsyncMemoize<string * FSharpProjectIdentifier, string, ItemKeyStore option>

    member ParseAndCheckAllFilesInProject: AsyncMemoizeDisabled<obj, obj, obj>

    member ParseAndCheckFileInProject:
        AsyncMemoize<string * FSharpProjectIdentifier, string * string, FSharpParseFileResults * FSharpCheckFileAnswer>

    member ParseAndCheckProject: AsyncMemoize<FSharpProjectIdentifier, string, FSharpCheckProjectResults>

    member ParseFile: AsyncMemoize<FSharpProjectIdentifier * string, string * string * bool, FSharpParsedFile>

    member ParseFileWithoutProject: AsyncMemoize<string, string, FSharpParseFileResults>

    member ProjectExtras: AsyncMemoizeDisabled<obj, obj, obj>

    member SemanticClassification:
        AsyncMemoize<string * FSharpProjectIdentifier, string, SemanticClassificationView option>

    member CacheSizes: CacheSizes

    member TcIntermediate: AsyncMemoize<string * FSharpProjectIdentifier, string * (int * Set<int>), TcIntermediate>

    member ScriptClosure: AsyncMemoize<string * FSharpProjectIdentifier, string, LoadClosure>

    member TcLastFile: AsyncMemoizeDisabled<obj, obj, obj>

    member ClearInvalidatedByTypeProvider: projects: Set<FSharpProjectIdentifier> -> unit

type internal TransparentCompiler =
    interface IBackgroundCompiler

    new:
        legacyReferenceResolver: LegacyReferenceResolver *
        projectCacheSize: int *
        keepAssemblyContents: bool *
        keepAllBackgroundResolutions: bool *
        tryGetMetadataSnapshot: ILReaderTryGetMetadataSnapshot *
        suggestNamesForErrors: bool *
        keepAllBackgroundSymbolUses: bool *
        enableBackgroundItemKeyStoreAndSemanticClassification: bool *
        enablePartialTypeChecking: bool *
        parallelReferenceResolution: ParallelReferenceResolution *
        shareImportedAssemblies: bool *
        captureIdentifiersWhenParsing: bool *
        getSource: (string -> Async<ISourceText option>) option *
        useChangeNotifications: bool *
        fsharpBinariesDirOverride: string option *
        ?cacheSizes: CacheSizes ->
            TransparentCompiler

    member FindReferencesInFile:
        fileName: string * projectSnapshot: ProjectSnapshot.ProjectSnapshot * symbol: FSharpSymbol * userOpName: string ->
            Async<range seq>

    member GetAssemblyData:
        projectSnapshot: ProjectSnapshot.ProjectSnapshot * fileName: string * _userOpName: string ->
            Async<ProjectAssemblyDataResult>

    member ParseAndCheckFileInProject:
        fileName: string * projectSnapshot: ProjectSnapshot.ProjectSnapshot * userOpName: string ->
            Async<FSharpParseFileResults * FSharpCheckFileAnswer>

    member ParseFile:
        fileName: string * projectSnapshot: ProjectSnapshot.ProjectSnapshot * _userOpName: 'a ->
            Async<FSharpParseFileResults>

    member SetCacheSize: cacheSize: CacheSizes -> unit
    member SetCacheSizeFactor: sizeFactor: int -> unit

    member Caches: CompilerCaches
