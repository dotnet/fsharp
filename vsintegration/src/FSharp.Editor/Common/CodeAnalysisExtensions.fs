[<AutoOpen>]
module internal Microsoft.VisualStudio.FSharp.Editor.CodeAnalysisExtensions

open Microsoft.CodeAnalysis
open FSharp.Compiler.Symbols
open FSharp.Compiler.Text
open System
open System.IO
open System.Text.RegularExpressions
open CancellableTasks

/// The source root that DeterministicSourcePaths maps to `/_/`, `/_1/` and so on, which Windows reads as `C:\_`.
let private mappedSourceRoot =
    Regex(@"^[a-z]:\\_\d*(?=\\)", RegexOptions.IgnoreCase ||| RegexOptions.CultureInvariant)

/// Whether the build's path map left the file name of a range relative to a root that the assembly does not record.
let isPathMapped (range: range) =
    try
        not (Path.IsPathRooted range.FileName)
        || mappedSourceRoot.IsMatch(Path.GetFullPathSafe range.FileName)
    with :? ArgumentException ->
        true // .NET Framework, for a name written for another OS

/// What a mapped file name leaves of the document's path, from a separator on.
let pathMappedTail (fileName: string) =
    let path = Path.GetFullPathSafe fileName
    let root = mappedSourceRoot.Match path

    if root.Success then
        path.Substring root.Length
    else
        // Any drive will do: GetFullPath resolves `.`, `..` and repeated separators under it.
        (Path.GetFullPathSafe $@"C:\{fileName}").Substring 2

/// Whether `text` is how the source names `symbol`, which can be used by another name: an abbreviation, `Is<Case>`.
let private isDeclaredAs (text: string) (symbol: FSharpSymbol) =
    let text = text.Replace("``", "")

    match symbol with
    | :? FSharpMemberOrFunctionOrValue as value when value.IsConstructor ->
        text = "new"
        || value.DeclaringEntity
           |> Option.exists (fun entity -> entity.DisplayNameCore = text)
    | :? FSharpMemberOrFunctionOrValue as value when value.IsUnionCaseTester -> value.DisplayNameCore = $"Is{text}"
    | :? FSharpActivePatternCase as case -> text.Split '|' |> Array.contains case.Name
    | _ -> symbol.DisplayNameCore = text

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
            Some(self.GetProject projId)
        else
            None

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

    /// The F# projects that compile the assembly.
    member self.GetFSharpProjectsOf(assembly: FSharpAssembly) =
        self.Projects
        |> Seq.filter (fun project ->
            project.IsFSharp
            && String.Equals(project.AssemblyName, assembly.SimpleName, StringComparison.OrdinalIgnoreCase))

    /// Where `symbol` is declared, given the range the compiler has for it. A path-mapped range gets the path of the
    /// document it is in; it stays as it is, which makes the symbol external, unless exactly one file of the assembly's
    /// projects ends with its name and names the symbol there.
    member self.GetDeclarationRange(symbol: FSharpSymbol, range: range) =
        cancellableTask {
            if not (isPathMapped range) then
                return range
            else
                let tail = pathMappedTail range.FileName

                let documents =
                    self.GetFSharpProjectsOf symbol.Assembly
                    |> Seq.collect _.Documents
                    |> Seq.filter (fun document ->
                        match document.FilePath with
                        | null -> false
                        | path -> path.EndsWith(tail, StringComparison.OrdinalIgnoreCase))
                    |> Seq.distinctBy _.FilePath
                    |> Seq.toArray

                match documents with
                | [| document |] ->
                    let! cancellationToken = CancellableTask.getCancellationToken ()
                    let! text = document.GetTextAsync cancellationToken

                    match RoslynHelpers.TryFSharpRangeToTextSpan(text, range) with
                    | ValueSome span when span.End <= text.Length && symbol |> isDeclaredAs (text.ToString span) ->
                        return Range.mkRange document.FilePath range.Start range.End
                    | _ -> return range
                | _ -> return range
        }

    /// Try to retrieve the corresponding DocumentId for the range's file in the solution
    /// and if a projectId is provided, only try to find the document within that project
    /// or a project referenced by that project
    member self.TryGetDocumentIdFromFSharpRange(range: range, ?projectId: ProjectId) =

        let filePath = System.IO.Path.GetFullPathSafe range.FileName

        let checkProjectId (docId: DocumentId) =
            if projectId.IsSome then
                docId.ProjectId = projectId.Value
            else
                false
        //The same file may be present in many projects. We choose one from current or referenced project.
        let rec matchingDoc =
            function
            | [] -> None
            | [ docId ] -> Some docId
            | (docId: DocumentId) :: _ when checkProjectId docId -> Some docId
            | docId :: tail ->
                match projectId with
                | Some projectId ->
                    if self.GetDependentProjectIds docId.ProjectId |> Seq.contains projectId then
                        Some docId
                    else
                        matchingDoc tail
                | None -> Some docId

        self.GetDocumentIdsWithFilePath filePath |> List.ofSeq |> matchingDoc

    /// Try to retrieve the corresponding Document for the range's file in the solution
    /// and if a projectId is provided, only try to find the document within that project
    /// or a project referenced by that project
    member self.TryGetDocumentFromFSharpRange(range: range, ?projectId: ProjectId) =
        match projectId with
        | Some projectId -> self.TryGetDocumentIdFromFSharpRange(range, projectId)
        | None -> self.TryGetDocumentIdFromFSharpRange range
        |> Option.map self.GetDocument
