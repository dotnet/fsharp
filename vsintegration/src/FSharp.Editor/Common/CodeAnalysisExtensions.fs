[<AutoOpen>]
module internal Microsoft.VisualStudio.FSharp.Editor.CodeAnalysisExtensions

open Microsoft.CodeAnalysis
open FSharp.Compiler.Symbols
open FSharp.Compiler.Text
open System
open System.Collections.Concurrent
open System.Collections.Immutable
open System.IO
open System.Runtime.CompilerServices

/// A compiler range's file name. A build with a path map (DeterministicSourcePaths) leaves it relative to a root the
/// assembly never records, so it only gives the tail of a document's path. .NET Framework throws on a name written for another OS.
let (|RootedFileName|MappedFileName|) (fileName: string) =
    try
        if Path.IsPathRooted fileName then
            RootedFileName
        else
            MappedFileName
    with :? ArgumentException ->
        MappedFileName

/// The directories and the file a mapped name spells, read from its end. None where the name climbs above its start: what
/// it denotes depends on the root a path map never records.
let private mappedNameTail (fileName: string) =
    let tail = Array.zeroCreate<char> (fileName.Length + 1)
    let mutable start = tail.Length
    let mutable rest = fileName.AsSpan()
    let mutable parents = 0

    while not rest.IsEmpty do
        let separator = rest.LastIndexOfAny('/', '\\')
        let segment = rest.Slice(separator + 1)
        rest <- rest.Slice(0, max 0 separator)

        if segment.SequenceEqual("..".AsSpan()) then
            parents <- parents + 1
        elif segment.IsEmpty || segment.SequenceEqual(".".AsSpan()) then
            ()
        elif parents > 0 then
            parents <- parents - 1
        else
            start <- start - segment.Length
            segment.CopyTo(tail.AsSpan start)
            start <- start - 1
            tail[start] <- Path.DirectorySeparatorChar

    if parents > 0 || start = tail.Length then
        ValueNone
    else
        ValueSome(String(tail, start, tail.Length - start))

let private endsWithMappedName (path: string) (tail: string) =
    path.AsSpan().EndsWith(tail.AsSpan(), StringComparison.OrdinalIgnoreCase)

let isTheFileAt (path: string) (fileName: string) =
    match fileName with
    | null -> false
    | RootedFileName -> String.Equals(Path.GetFullPathSafe fileName, path, StringComparison.OrdinalIgnoreCase)
    | MappedFileName -> mappedNameTail fileName |> ValueOption.exists (endsWithMappedName path)

/// One scan of the solution's documents per name: every link of a tooltip and every project searched asks again.
let private documentsByMappedName =
    ConditionalWeakTable<Solution, ConcurrentDictionary<string, ImmutableArray<DocumentId>>>()

let private candidatesForMappedName (solution: Solution) (name: string) =
    let byName =
        documentsByMappedName.GetValue(solution, fun _ -> ConcurrentDictionary(StringComparer.OrdinalIgnoreCase))

    byName.GetOrAdd(
        name,
        fun name ->
            match mappedNameTail name with
            | ValueNone -> ImmutableArray.empty
            | ValueSome tail ->
                seq {
                    for project in solution.Projects do
                        for document in project.Documents do
                            if endsWithMappedName document.FilePath tail then
                                document.Id
                }
                |> Seq.toImmutableArray
    )

type Project with

    /// Returns the projectIds of all projects within the same solution that directly reference this project
    member this.GetDependentProjectIds() =
        this.Solution.GetProjectDependencyGraph().GetProjectsThatDirectlyDependOnThisProject this.Id

    /// Returns all projects within the same solution that directly reference this project.
    member this.GetDependentProjects() =
        this.Solution.GetProjectDependencyGraph().GetProjectsThatDirectlyDependOnThisProject this.Id
        |> Seq.map this.Solution.GetProject

    /// Returns the ProjectIds of all of the projects that this project directly or transitively depends on
    member this.GetProjectIdsOfAllProjectsThisProjectDependsOn() =
        let graph = this.Solution.GetProjectDependencyGraph()

        let transitiveDependencies =
            graph.GetProjectsThatThisProjectTransitivelyDependsOn this.Id

        let directDependencies = graph.GetProjectsThatThisProjectDirectlyDependsOn this.Id
        Seq.append directDependencies transitiveDependencies

    /// The list all of the projects that this project directly or transitively depends on
    member this.GetAllProjectsThisProjectDependsOn() =
        this.GetProjectIdsOfAllProjectsThisProjectDependsOn()
        |> Seq.map this.Solution.GetProject

/// Whether the reader takes `assembly` as a binary. A path map leaves only the files of such an assembly relative: the
/// sources of the reader and of the projects it references are on disk under their own paths.
let private readsAsBinary (reader: Project) (assembly: string) =
    // Compared in place: a reader has hundreds of references, and few assemblies are ever asked about.
    let isFileOfAssembly (path: string) =
        let start = path.LastIndexOf '.' - assembly.Length

        start > 0
        && (path[start - 1] = '\\' || path[start - 1] = '/')
        && String.Compare(path, start, assembly, 0, assembly.Length, StringComparison.OrdinalIgnoreCase) = 0

    reader.MetadataReferences
    |> Seq.exists (function
        | :? PortableExecutableReference as file ->
            match file.FilePath with
            | null -> false
            | path -> isFileOfAssembly path
        | _ -> false)

/// The documents of the one file ending with the mapped `name` in the assemblies `isDeclarer` accepts: none where two files do.
let private documentsOfMappedName (solution: Solution) (name: string) (isDeclarer: string -> bool) =
    let candidates =
        candidatesForMappedName solution name
        |> Seq.filter (fun documentId -> isDeclarer (solution.GetProject(documentId.ProjectId).AssemblyName))
        |> Seq.toImmutableArray

    let isTheFirstFile (documentId: DocumentId) =
        String.Equals(
            solution.GetDocument(documentId).FilePath,
            solution.GetDocument(candidates[0]).FilePath,
            StringComparison.OrdinalIgnoreCase
        )

    if candidates |> Seq.forall isTheFirstFile then
        candidates
    else
        ImmutableArray.empty

type Solution with

    /// Checks if the file path is associated with a document in the solution.
    member self.ContainsDocumentWithFilePath filePath =
        self.GetDocumentIdsWithFilePath(filePath).IsEmpty |> not

    /// Try to get a document inside the solution using the document's name
    member self.TryGetDocumentNamed docName =
        self.Projects
        |> Seq.tryPick (fun proj -> proj.Documents |> Seq.tryFind (fun doc -> doc.Name = docName))

    /// Try to find the document corresponding to the provided filepath within this solution
    member self.TryGetDocumentFromPath filePath =
        // It's crucial to normalize file path here (specifically, remove relative parts),
        // otherwise Roslyn does not find documents.
        self.GetDocumentIdsWithFilePath(Path.GetFullPath filePath)
        |> ImmutableArray.tryHeadV
        |> ValueOption.map (fun docId -> self.GetDocument docId)

    /// Try to get a project inside the solution using the project's id
    member self.TryGetProject(projId: ProjectId) =
        if self.ContainsProject projId then
            ValueSome(self.GetProject projId)
        else
            ValueNone

    /// Returns the projectIds of all projects within this solution that directly reference the provided project
    member self.GetDependentProjects(projectId: ProjectId) =
        self.GetProjectDependencyGraph().GetProjectsThatDirectlyDependOnThisProject projectId
        |> Seq.map self.GetProject

    /// Returns the projectIds of all projects within this solution that directly reference the provided project
    member self.GetDependentProjectIds(projectId: ProjectId) =
        self.GetProjectDependencyGraph().GetProjectsThatDirectlyDependOnThisProject projectId

    /// Returns the ProjectIds of all of the projects that directly or transitively depends on
    member self.GetProjectIdsOfAllProjectReferences(projectId: ProjectId) =
        let graph = self.GetProjectDependencyGraph()

        let transitiveDependencies =
            graph.GetProjectsThatThisProjectTransitivelyDependsOn projectId

        let directDependencies = graph.GetProjectsThatThisProjectDirectlyDependsOn projectId
        Seq.append directDependencies transitiveDependencies

    /// Returns all of the projects that this project that directly or transitively depends on
    member self.GetAllProjectsThisProjectDependsOn(projectId: ProjectId) =
        self.GetProjectIdsOfAllProjectReferences projectId |> Seq.map self.GetProject

    /// The documents of a range's file; for a mapped name, the one file ending with it in `declaringAssembly` or in an
    /// assembly `readBy` takes as a binary.
    member self.GetDocumentIdsWithFSharpFileName(fileName: string, [<Struct>] ?declaringAssembly: string, [<Struct>] ?readBy: Project) =
        match fileName with
        | null -> ImmutableArray.empty
        | RootedFileName -> self.GetDocumentIdsWithFilePath(Path.GetFullPathSafe fileName)
        | MappedFileName ->
            match declaringAssembly, readBy with
            | ValueSome assembly, _ ->
                documentsOfMappedName self fileName (fun name -> String.Equals(name, assembly, StringComparison.OrdinalIgnoreCase))
            | ValueNone, ValueSome reader -> documentsOfMappedName self fileName (readsAsBinary reader)
            | ValueNone, ValueNone -> ImmutableArray.empty

    /// Try to retrieve the corresponding DocumentId for the range's file in the solution
    /// and if a projectId is provided, only try to find the document within that project
    /// or a project referenced by that project
    member self.TryGetDocumentIdFromFSharpRange(range: range, [<Struct>] ?projectId: ProjectId, [<Struct>] ?declaringAssembly: string) =
        let documentIds =
            self.GetDocumentIdsWithFSharpFileName(
                range.FileName,
                ?declaringAssembly = declaringAssembly,
                ?readBy = (projectId |> ValueOption.bind self.TryGetProject)
            )

        //The same file may be present in many projects. We choose one from current or referenced project.
        match projectId with
        | ValueSome projectId when documentIds.Length > 1 ->
            documentIds
            |> Seq.tryFindV (fun documentId ->
                documentId.ProjectId = projectId
                || self.GetDependentProjectIds documentId.ProjectId |> Seq.contains projectId)
            |> ValueOption.orElse (ValueSome documentIds[documentIds.Length - 1])
        | _ -> documentIds |> ImmutableArray.tryHeadV

    /// Try to retrieve the corresponding Document for the range's file in the solution
    /// and if a projectId is provided, only try to find the document within that project
    /// or a project referenced by that project
    member self.TryGetDocumentFromFSharpRange(range: range, [<Struct>] ?projectId: ProjectId, [<Struct>] ?declaringAssembly: string) =
        self.TryGetDocumentIdFromFSharpRange(range, ?projectId = projectId, ?declaringAssembly = declaringAssembly)
        |> ValueOption.map self.GetDocument

/// Whether `declared`, one name in a declaration's range, can declare `name`: a constructor is declared as `new`, a union
/// case tester as its case, and a tooltip writes an attribute without its suffix.
let private declares (name: ReadOnlySpan<char>) (declared: ReadOnlySpan<char>) =
    declared.SequenceEqual name
    || declared.SequenceEqual("new".AsSpan())
    || (declared.Length = name.Length + "Attribute".Length
        && declared.StartsWith(name, StringComparison.Ordinal)
        && declared.EndsWith("Attribute".AsSpan(), StringComparison.Ordinal))
    || (name.Length = "Is".Length + declared.Length
        && name.StartsWith("Is".AsSpan(), StringComparison.Ordinal)
        && name.EndsWith(declared, StringComparison.Ordinal))

/// Whether the text of a declaration's range can declare `name`: a module's or an active pattern's range can hold several.
let private spells (name: string) (declared: string) =
    // Around an operator's or an active pattern's name, and before a typar's.
    let marks = " ()'^".AsSpan()
    let name = name.Replace("``", "").AsSpan().Trim marks
    let declared = declared.Replace("``", "").AsSpan().Trim marks
    let mutable rest = declared
    let mutable found = declared.SequenceEqual name

    while not found && not rest.IsEmpty do
        let length =
            match rest.IndexOfAny('.', '|') with
            | -1 -> rest.Length
            | separator -> separator

        let part = rest.Slice(0, length).Trim marks
        found <- not part.IsEmpty && declares name part
        rest <- rest.Slice(min rest.Length (length + 1))

    found

type Document with

    /// Whether this document can hold the declaration of `name` at `range`. A rooted range names its file; a mapped
    /// one also reaches the source of another build of an assembly of the same simple name, with other names there.
    member document.CanDeclare(range: range, name: string) =
        match range.FileName with
        | RootedFileName -> true
        | MappedFileName ->
            let text =
                match document.TryGetText() with
                | true, text -> text
                | _ -> document.GetTextAsync().GetAwaiter().GetResult()

            match RoslynHelpers.TryFSharpRangeToTextSpan(text, range) with
            | ValueSome span when span.End <= text.Length ->
                let declared = text.ToString span
                declared = name || declared |> spells name
            | _ -> false

    /// Whether this document can hold the declaration at `range` of `symbol`, used as `name`: a constructor called
    /// through an abbreviation is declared under the name of the type it constructs.
    member document.CanDeclare(range: range, name: string, symbol: FSharpSymbol) =
        document.CanDeclare(range, name)
        || match symbol with
           | :? FSharpMemberOrFunctionOrValue as constructor when constructor.IsConstructor ->
               constructor.DeclaringEntity
               |> Option.exists (fun entity -> document.CanDeclare(range, entity.DisplayName))
           | _ -> false
