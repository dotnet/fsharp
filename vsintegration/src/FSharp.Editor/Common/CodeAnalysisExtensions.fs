[<AutoOpen>]
module internal Microsoft.VisualStudio.FSharp.Editor.CodeAnalysisExtensions

open Microsoft.CodeAnalysis
open FSharp.Compiler.Text
open System.IO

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

type Document with

    /// Runs a lookup against this document's solution and, when it finds nothing, against the
    /// workspace's current solution: the document may come from a snapshot taken before every
    /// project of the solution finished loading.
    member document.TryFindInSolutions(find: Solution -> 'T voption) =
        match find document.Project.Solution with
        | ValueSome found -> ValueSome found
        | ValueNone -> find document.Project.Solution.Workspace.CurrentSolution

    /// Every document with the file path, from whichever project includes it. A snapshot taken while the
    /// solution was loading may hold only some of them, so the current solution adds the ones it lacks.
    member document.GetSolutionDocumentsWithFilePath(filePath: string) =
        let filePath = Path.GetFullPathSafe filePath
        let snapshot = document.Project.Solution
        let current = snapshot.Workspace.CurrentSolution
        let own = snapshot.GetDocumentIdsWithFilePath filePath

        [
            for id in own do
                snapshot.GetDocument id

            for id in current.GetDocumentIdsWithFilePath filePath do
                if not (own.Contains id) then
                    current.GetDocument id
        ]

    /// The document for the range's file, preferring this document's project or one it depends on.
    /// A snapshot that predates the project this one depends on can still hold the file in another instance
    /// of a multi-targeted project: that is the answer only when the current solution has no better one.
    member document.TryGetSolutionDocumentFromFSharpRange(range: range) =
        let projectId = document.Project.Id
        let snapshot = document.Project.Solution

        let find (solution: Solution) =
            solution.TryGetDocumentFromFSharpRange(range, projectId) |> ValueOption.ofOption

        let isOwnOrReferenced (found: Document) =
            found.Project.Id = projectId
            || found.Project.Solution.GetDependentProjectIds found.Project.Id
               |> Seq.contains projectId

        match find snapshot with
        | ValueSome found when isOwnOrReferenced found -> ValueSome found
        | fromSnapshot ->
            let current = snapshot.Workspace.CurrentSolution

            if obj.ReferenceEquals(current, snapshot) then
                fromSnapshot
            else
                match find current with
                | ValueSome found when fromSnapshot.IsNone || isOwnOrReferenced found -> ValueSome found
                | _ -> fromSnapshot

    /// The document with the file path, preferring this document's project or one it depends on: the
    /// instances of a multi-targeted project hold the same file, and the file is read under the defines of
    /// whichever instance answers, so the origin's own instance is the one that answers about its own code.
    member document.TryGetSolutionDocumentFromPath(filePath: string) =
        Range.mkRange filePath Position.pos0 Position.pos0
        |> document.TryGetSolutionDocumentFromFSharpRange
