namespace Microsoft.VisualStudio.FSharp.Editor

open System
open System.Runtime.Caching
open System.Threading
open System.Threading.Tasks
open Microsoft.CodeAnalysis
open CancellableTasks

[<Struct>]
type internal DocumentVersion =
    {
        TextVersion: VersionStamp
        SemanticVersion: VersionStamp
        FilePathsStamp: int
    }

    /// Renaming a file, here or in a referenced F# project, changes its module name but moves neither version.
    static member FilePathsStampOf(project: Project) =
        let referenced =
            project.Solution.GetProjectDependencyGraph().GetProjectsThatThisProjectTransitivelyDependsOn project.Id
            |> Seq.map project.Solution.GetProject
            |> Seq.filter (fun referenced -> referenced.Language = LanguageNames.FSharp)

        (0,
         seq {
             yield project
             yield! referenced
         })
        ||> Seq.fold (fun stamp project ->
            (stamp, project.Documents)
            // The case of a file name is part of the module name.
            ||> Seq.fold (fun stamp document -> stamp * 31 + StringComparer.Ordinal.GetHashCode document.FilePath))

    static member OfDocument(document: Document, ct: CancellationToken) =
        task {
            let! textVersion = document.GetTextVersionAsync ct
            let! semanticVersion = document.Project.GetDependentSemanticVersionAsync ct

            return
                {
                    TextVersion = textVersion
                    SemanticVersion = semanticVersion
                    FilePathsStamp = DocumentVersion.FilePathsStampOf document.Project
                }
        }

[<Sealed; NoComparison; NoEquality>]
type DocumentCache<'Value when 'Value: not struct>(name: string, [<Struct>] ?cacheItemPolicy: CacheItemPolicy) =

    [<Literal>]
    let defaultSlidingExpiration = 2.

    let cache = new MemoryCache(name)

    let policy =
        defaultValueArg cacheItemPolicy (CacheItemPolicy(SlidingExpiration = (TimeSpan.FromSeconds defaultSlidingExpiration)))

    static let tryGetCachedValueAsync (doc: Document, cache: MemoryCache, ct: CancellationToken) =
        if ct.IsCancellationRequested then
            Task.FromCanceled<'Value voption>(ct)
        else
            task {
                let! version = DocumentVersion.OfDocument(doc, ct)

                match cache.Get(doc.Id.ToString()) with
                | null -> return ValueNone
                | :? (DocumentVersion * 'Value) as value ->
                    if fst value = version then
                        return ValueSome(snd value)
                    else
                        return ValueNone
                | _ -> return ValueNone
            }

    static let setCacheValueAsync (doc: Document, value: 'Value, cache: MemoryCache, policy: CacheItemPolicy, ct: CancellationToken) =
        if ct.IsCancellationRequested then
            Task.FromCanceled<unit>(ct)
        else
            task {
                let! version = DocumentVersion.OfDocument(doc, ct)
                do cache.Set(doc.Id.ToString(), (version, value), policy)
            }

    new(name: string, slidingExpirationSeconds: float) =
        new DocumentCache<'Value>(name, CacheItemPolicy(SlidingExpiration = (TimeSpan.FromSeconds slidingExpirationSeconds)))

    member _.TryGetValueAsync(doc: Document) : CancellableTask<'Value voption> =
        fun ct -> tryGetCachedValueAsync (doc, cache, ct)

    member _.SetAsync(doc: Document, value: 'Value) : CancellableTask<unit> =
        fun ct -> setCacheValueAsync (doc, value, cache, policy, ct)

    interface IDisposable with
        member _.Dispose() = cache.Dispose()
