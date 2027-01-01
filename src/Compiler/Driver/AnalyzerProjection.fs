// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module internal FSharp.Compiler.AnalyzerProjection

open System
open System.Buffers
open System.Threading
open FSharp.Analyzers
open FSharp.Compiler.AnalyzerTree
open FSharp.Compiler.NameResolution
open FSharp.Compiler.Symbols
open FSharp.Compiler.Syntax
open FSharp.Compiler.SyntaxTrivia
open FSharp.Compiler.Text

let emptySource = Source("", lazy SourceText.ofString "")

let identifierTrivia trivia =
    match trivia with
    | IdentTrivia.OriginalNotation text ->
        {
            OriginalNotation = Some text
            LeftParen = None
            RightParen = None
        }
    | IdentTrivia.OriginalNotationWithParen(left, text, right) ->
        {
            OriginalNotation = Some text
            LeftParen = Some(span left)
            RightParen = Some(span right)
        }
    | IdentTrivia.HasParenthesis(left, right) ->
        {
            OriginalNotation = None
            LeftParen = Some(span left)
            RightParen = Some(span right)
        }

let token (value: Ident) =
    {
        Text = value.idText
        Span = span value.idRange
        Trivia = None
    }

let identifier (SynIdent(value, trivia)) =
    { token value with
        Trivia = Option.map identifierTrivia trivia
    }

let longIdentifier (value: SynLongIdent) =
    let (SynLongIdent(ids, dots, trivia)) = value

    {
        Text = FSharp.Compiler.SyntaxTreeOps.textOfLid ids
        Identifiers = List.map token ids
        Dots = List.map span dots
        Trivia = List.map (Option.map identifierTrivia) trivia
        Span = span value.Range
        SpanWithoutTrailingDot = span value.RangeWithoutAnyExtraDot
        HasTrailingDot = value.ThereIsAnExtraDotAtTheEnd
    }

let access value =
    match value with
    | SynAccess.Public m ->
        {
            Kind = SyntaxAccessKind.Public
            Span = span m
        }
    | SynAccess.Internal m ->
        {
            Kind = SyntaxAccessKind.Internal
            Span = span m
        }
    | SynAccess.Private m ->
        {
            Kind = SyntaxAccessKind.Private
            Span = span m
        }

let position (value: pos) =
    {
        Line = value.Line
        Column = value.Column
    }

let xmlText (value: FSharp.Compiler.Xml.XmlDoc) =
    {
        Lines = List.ofArray value.UnprocessedLines
        Span = span value.Range
        ExternalFile = None
        Signature = None
    }

let xml (value: FSharp.Compiler.Xml.PreXmlDoc) = xmlText (value.ToXmlDoc(false, None))

let guarded (read: unit -> 'T) =
    try
        Some(read ())
    with
    | :? InvalidOperationException -> None
    | :? ArgumentException -> None
    | error when error.GetType() = typeof<Exception> -> None

let rec sameType (a: FSharpType) (b: FSharpType) =
    let a, b = a.StripAbbreviations(), b.StripAbbreviations()

    a.Equals b
    || (a.IsFunctionType && b.IsFunctionType
        || a.IsTupleType && b.IsTupleType && a.IsStructTupleType = b.IsStructTupleType
        || a.HasTypeDefinition
           && b.HasTypeDefinition
           && a.TypeDefinition.IsEffectivelySameAs b.TypeDefinition)
       && a.GenericArguments.Count = b.GenericArguments.Count
       && Seq.forall2 sameType a.GenericArguments b.GenericArguments

let typeHash (value: FSharpType) =
    let value = value.StripAbbreviations()

    if value.IsMeasureType then
        0
    elif value.HasTypeDefinition then
        value.TypeDefinition.GetEffectivelySameAsHash()
    elif value.IsFunctionType || value.IsTupleType then
        value.GenericArguments.Count
    else
        value.GetHashCode()

[<AbstractClass>]
type SymbolUseData(occurrence: ItemOccurrence, m: range) =
    abstract Symbol: FSharpSymbol
    member _.Occurrence = occurrence
    member _.Range = m

type CapturedSymbolUseData(environment: Lazy<SymbolEnv>, item: Item, occurrence, m) =
    inherit SymbolUseData(occurrence, m)

    [<VolatileField>]
    let mutable symbol: FSharpSymbol option = None

    override _.Symbol =
        match symbol with
        | None ->
            let environment = environment.Value

            let created =
                match item with
                | Item.Value value when not value.Deref.IsClassConstructor ->
                    FSharpMemberOrFunctionOrValue.Shared(environment, value) :> FSharpSymbol
                | _ -> FSharpSymbol.Create(environment, item)

            match Interlocked.CompareExchange(&symbol, Some created, None) with
            | None -> created
            | Some existing -> existing
        | Some existing -> existing

type FileData =
    {
        IsSignature: bool
        Contents: Lazy<FSharpImplementationFileContents option>
        Signature: Lazy<FSharpAssemblySignature>
        SymbolUses: Lazy<SymbolUseData list>
        NameOfOperators: Lazy<range list>
        OpenDeclarations: Lazy<FSharpOpenDeclaration list>
    }

type FileViewData(file: FileData, syntax: Lazy<ISyntaxNode>) =
    let declarations =
        lazy
            (match file.Contents.Value with
             | Some contents -> AnalyzerDeclarations.normalize contents.Declarations
             | None -> [])

    let symbolUses =
        lazy
            (let uses = ResizeArray<_>(file.SymbolUses.Value)
             orderBySource uses _.Range
             List.ofSeq uses)

    member _.File = file
    member _.Syntax = syntax
    member _.Declarations = declarations
    member _.SymbolUses = symbolUses

type DeclarationData =
    {
        Symbols: CancellationToken -> AnalyzerDeclaredSymbols.Declaration list
        GeneratedAttributes: CancellationToken -> range list
    }

type DeclarationViewData(data: DeclarationData) =
    let gate = obj ()
    let mutable symbols: AnalyzerDeclaredSymbols.Declaration list option = None
    member _.Data = data

    member _.Symbols(cancellationToken) =
        lock gate (fun () ->
            match symbols with
            | Some symbols -> symbols
            | None ->
                let created = data.Symbols cancellationToken
                symbols <- Some created
                created)

type ProjectSignatureData =
    {
        Assembly: Lazy<FSharpAssemblySignature>
        SourceFiles: string list
        ReferencedAssemblies: Lazy<FSharpAssembly list>
    }

type ProjectData =
    {
        Files: Lazy<IFSharpFile list>
        Signature: ProjectSignatureData
        OutputKind: OutputKind
        EntryPoint: Lazy<ProjectEntryPoint option>
        GetTypeByMetadataName: string -> IFSharpEntity option
    }

let inline private returnTypeOwner
    (value: obj)
    (start: 'Cursor voption)
    ([<InlineIfLambda>] read: 'Cursor -> struct (obj * 'Cursor voption))
    =
    let mutable result = ValueNone

    match value with
    | :? SynType as target ->
        let mutable current = start

        while current.IsSome && result.IsNone do
            let ancestor = current.Value
            let struct (owner, next) = read ancestor

            match owner with
            | :? SynBinding as binding ->
                match binding with
                | SynBinding(returnInfo = Some(SynBindingReturnInfo(typeName = actual) as info)) when obj.ReferenceEquals(actual, target) ->
                    result <- ValueSome(struct (ancestor, info))
                | _ -> ()
            | _ -> ()

            current <- next
    | _ -> ()

    result

type ICollector =
    abstract CancellationToken: CancellationToken
    abstract Add: typeId: int * slot: int * index: int * value: obj -> unit
    abstract WantsType: typeId: int -> bool
    abstract IsReturnTypeAlias: value: obj -> bool

type IProjection =
    abstract Source: Source
    abstract IsSyntax: bool
    abstract ExpressionTypeId: int
    abstract Gate: obj
    abstract Normalize: typeId: int * value: obj -> obj
    abstract Describe: typeId: int * value: obj * fallback: range -> struct (int * range)
    abstract Collect: typeId: int * value: obj * collector: ICollector -> unit
    abstract Wrap: frame: Frame -> IAnalysisNode
    abstract AdaptNode: typeId: int * value: obj -> IAnalysisNode
    abstract ReachableKinds: int[][]
    abstract Branches: bool[]
    abstract SyntaxFor: node: IAnalysisNode -> ISyntaxNode option
    abstract IsFromNameOf: span: SourceSpan -> bool

and [<Sealed>] Frame
    (projection: IProjection, typeId: int, value: obj, parent: Frame option, slot: int, index: int, fallback: range, ?origin: Lazy<Frame>) =
    let value = projection.Normalize(typeId, value)
    let struct (kind, m) = projection.Describe(typeId, value, fallback)

    [<VolatileField>]
    let mutable occurrenceHash: int option = None

    let mutable node: IAnalysisNode option = None
    let mutable children: Frame list option = None

    member _.Projection = projection
    member _.TypeId = typeId
    member _.Value = value
    member _.IsRoot = origin.IsNone && parent.IsNone

    member _.Parent =
        match origin with
        | Some original -> original.Value.Parent
        | None -> parent

    member _.Slot =
        match origin with
        | Some original -> original.Value.Slot
        | None -> slot

    member _.Index =
        match origin with
        | Some original -> original.Value.Index
        | None -> index

    member _.Kind = kind
    member _.Range = m

    member private _.ReturnTypeOwner(value: obj) =
        returnTypeOwner value (ValueOption.ofOption parent) (fun ancestor -> struct (ancestor.Value, ValueOption.ofOption ancestor.Parent))

    member this.IsReturnTypeAlias(value: obj) = this.ReturnTypeOwner(value).IsSome

    member this.Node =
        lock projection.Gate (fun () ->
            match node with
            | Some node -> node
            | None ->
                let created = projection.Wrap this
                node <- Some created
                created)

    member this.Children =
        lock projection.Gate (fun () ->
            match children with
            | Some children -> children
            | None ->
                let found = ResizeArray<Frame>()

                projection.Collect(
                    typeId,
                    value,
                    { new ICollector with
                        member _.CancellationToken = CancellationToken.None
                        member _.WantsType _ = true
                        member _.IsReturnTypeAlias value = this.IsReturnTypeAlias value

                        member _.Add(typeId, slot, index, value) =
                            let child = Frame(projection, typeId, value, Some this, slot, index, m)

                            if child.Kind <> 0 then
                                found.Add child
                    }
                )

                if projection.IsSyntax then
                    orderBySource found (fun frame -> frame.Range)

                let ordered = List.ofSeq found

                children <- Some ordered
                ordered)

    member this.Child(typeId, slot, index, value) =
        lock projection.Gate (fun () ->
            let alias =
                match this.Value with
                | :? SynExpr as expression ->
                    match expression with
                    | SynExpr.Typed(_, target, _) when obj.ReferenceEquals(target, value) -> this.ReturnTypeOwner value
                    | _ -> ValueNone
                | _ -> ValueNone

            match alias with
            | ValueSome(struct (owner, info)) ->
                let returnInfo =
                    owner.Children
                    |> List.find (fun child -> obj.ReferenceEquals(child.Value, info))

                returnInfo.Children
                |> List.find (fun child -> obj.ReferenceEquals(child.Value, value))
            | ValueNone ->
                match children with
                | Some children ->
                    children
                    |> List.tryFind (fun child -> child.TypeId = typeId && child.Slot = slot && child.Index = index)
                    |> Option.defaultWith (fun () -> invalidOp "A generated field is not an owning edge.")
                | None -> Frame(projection, typeId, value, Some this, slot, index, m))

    member this.SameOccurrence(other: Frame) =
        let mutable left = Some this
        let mutable right = Some other
        let mutable same = obj.ReferenceEquals(projection, other.Projection)

        while same && left.IsSome && right.IsSome do
            let a, b = left.Value, right.Value

            if obj.ReferenceEquals(a, b) then
                left <- None
                right <- None
            else
                same <- a.TypeId = b.TypeId && a.Slot = b.Slot && a.Index = b.Index

                if a.Parent.IsNone && b.Parent.IsNone then
                    same <- same && obj.ReferenceEquals(a.Value, b.Value)

                left <- a.Parent
                right <- b.Parent

        same && left.IsNone && right.IsNone

    member _.OccurrenceHash =
        match origin with
        | Some original -> original.Value.OccurrenceHash
        | None ->
            match occurrenceHash with
            | Some cached -> cached
            | None ->
                let owner =
                    match parent with
                    | Some parent -> parent.OccurrenceHash
                    | None ->
                        System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode projection
                        ^^^ System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode value

                let created = ((owner * 397) ^^^ typeId) * 397 ^^^ slot * 31 ^^^ index
                occurrenceHash <- Some created
                created

let inline owningChild<'Node when 'Node :> IAnalysisNode> (frame: Frame) typeId slot index value =
    frame.Child(typeId, slot, index, value).Node :?> 'Node

let collectList<'T when 'T: not struct and 'T: not null> (collector: ICollector) typeId slot (items: 'T list) =
    let mutable index = 0

    for item in items do
        collector.Add(typeId, slot, index, item :> obj)
        index <- index + 1

let collectOption<'T when 'T: not struct and 'T: not null> (collector: ICollector) typeId slot (item: 'T option) =
    match item with
    | Some value -> collector.Add(typeId, slot, 0, value :> obj)
    | None -> ()

let pathOf (frame: Frame option) =
    let found = ResizeArray<SyntaxNode>()
    let mutable current = frame
    let mutable inAttribute = false

    while current.IsSome && not inAttribute do
        let f = current.Value

        match f.Value with
        | :? SynAttribute -> inAttribute <- true
        | :? SynExpr as e -> found.Add(SyntaxNode.SynExpr e)
        | :? SynPat as p -> found.Add(SyntaxNode.SynPat p)
        | :? SynType as t -> found.Add(SyntaxNode.SynType t)
        | :? SynModuleDecl as d -> found.Add(SyntaxNode.SynModule d)
        | :? SynModuleOrNamespace as m -> found.Add(SyntaxNode.SynModuleOrNamespace m)
        | :? SynTypeDefn as t -> found.Add(SyntaxNode.SynTypeDefn t)
        | :? SynMemberDefn as m -> found.Add(SyntaxNode.SynMemberDefn m)
        | :? SynMatchClause as c -> found.Add(SyntaxNode.SynMatchClause c)
        | :? SynBinding as b -> found.Add(SyntaxNode.SynBinding b)
        | :? SynModuleOrNamespaceSig as m -> found.Add(SyntaxNode.SynModuleOrNamespaceSig m)
        | :? SynModuleSigDecl as d -> found.Add(SyntaxNode.SynModuleSigDecl d)
        | :? SynValSig as v -> found.Add(SyntaxNode.SynValSig v)
        | :? SynTypeDefnSig as t -> found.Add(SyntaxNode.SynTypeDefnSig t)
        | :? SynMemberSig as m -> found.Add(SyntaxNode.SynMemberSig m)
        | _ -> ()

        current <- f.Parent

    if inAttribute then None else Some(List.ofSeq found)

[<AbstractClass>]
type NodeAdapter<'Node when 'Node :> IAnalysisNode>(frame: Frame) =
    member _.Frame = frame

    override _.Equals other =
        match other with
        | :? NodeAdapter<'Node> as other -> frame.SameOccurrence other.Frame
        | _ -> false

    override _.GetHashCode() = frame.OccurrenceHash
    abstract SourceText: string
    default _.SourceText = frame.Projection.Source.Text frame.Range
    abstract AnalysisChildren: IAnalysisNode list
    default _.AnalysisChildren = frame.Children |> List.map _.Node

    interface IAnalysisNode with
        member _.Span = span frame.Range
        member this.SourceText = this.SourceText
        member _.Parent = frame.Parent |> Option.map _.Node
        member this.Children = this.AnalysisChildren

[<AbstractClass>]
type SyntaxAdapter(frame: Frame) =
    inherit NodeAdapter<ISyntaxNode>(frame)

    interface ISyntaxNode with
        member this.Kind = enum<SyntaxKind> this.Frame.Kind

        member this.Parent =
            this.Frame.Parent |> Option.map (fun parent -> parent.Node :?> ISyntaxNode)

        member this.Children =
            this.Frame.Children |> List.map (fun child -> child.Node :?> ISyntaxNode)

[<AbstractClass>]
type TypedAdapter(frame: Frame) =
    inherit NodeAdapter<IExprNode>(frame)

    abstract Children: IExprNode list

    default this.Children =
        this.Frame.Children |> List.map (fun child -> child.Node :?> IExprNode)

    override this.AnalysisChildren =
        this.Children |> List.map (fun child -> child :> IAnalysisNode)

    override this.SourceText =
        if this.Frame.IsRoot then
            this.Frame.Projection.Source.File.SourceText
        else
            base.SourceText

    interface IExprNode with
        member this.Kind = enum<ExprKind> this.Frame.Kind
        member this.Syntax = this.Frame.Projection.SyntaxFor(this :> IAnalysisNode)

        member this.Parent =
            this.Frame.Parent |> Option.map (fun parent -> parent.Node :?> IExprNode)

        member this.Children = this.Children

[<AbstractClass>]
type ValueAdapter(owner: Frame option, source: Source, m: range) =
    interface IAnalysisNode with
        member _.Span = span m
        member _.SourceText = source.Text m
        member _.Parent = owner |> Option.map _.Node
        member _.Children = []

    interface ISyntaxValue

[<Struct; NoEquality; NoComparison>]
type private VisitFrame =
    {
        TypeId: int
        Value: obj
        Slot: int
        Index: int
        Kind: int
        Range: range
        Depth: int
        Materialized: Frame option
    }

type private VisitBuffer() =
    let pool = ArrayPool<VisitFrame>.Shared
    let mutable entries: VisitFrame[] = Array.empty
    let mutable count = 0

    member _.Count = count

    member _.Item
        with get index = entries[index]
        and set index value = entries[index] <- value

    member _.Add value =
        if count = entries.Length then
            let old = entries
            entries <- pool.Rent(max 16 (count * 2))
            Array.Copy(old, entries, count)

            if old.Length > 0 then
                pool.Return(old, clearArray = true)

        entries[count] <- value
        count <- count + 1

    member _.Truncate size =
        if size < count then
            Array.Clear(entries, size, count - size)
            count <- size

    member _.Pop() =
        count <- count - 1
        let value = entries[count]
        entries[count] <- Unchecked.defaultof<_>
        value

    member _.OrderBySource() =
        let mutable index = 1

        while index < count
              && not (Position.posGt entries[index - 1].Range.Start entries[index].Range.Start) do
            index <- index + 1

        if index < count then
            let pool = ArrayPool<struct (int * int * int)>.Shared
            let keys = pool.Rent count

            try
                for i = 0 to count - 1 do
                    let m = entries[i].Range
                    keys[i] <- struct (m.StartLine, m.StartColumn, i)

                Array.Sort(keys, entries, 0, count)
            finally
                pool.Return keys

    interface IDisposable with
        member _.Dispose() =
            if entries.Length > 0 then
                pool.Return(entries, clearArray = true)

let private visitCore
    (root: Frame)
    (wanted: bool[])
    (callback: IAnalysisNode -> unit)
    (cancellationToken: CancellationToken)
    (summary: AnalyzerTypedPruning.Summary option)
    =
    let projection = root.Projection
    let branches = projection.Branches
    let symbolUseKind = int ExprKind.FSharpSymbolUse

    let mutable streamSymbols =
        not projection.IsSyntax
        && symbolUseKind < wanted.Length
        && wanted[symbolUseKind]

    for kind in 0 .. wanted.Length - 1 do
        if wanted[kind] && kind <> symbolUseKind then
            streamSymbols <- false

    let reaches =
        projection.ReachableKinds
        |> Array.map (Array.exists (fun kind -> kind < wanted.Length && wanted[kind]))

    let initial =
        {
            TypeId = root.TypeId
            Value = root.Value
            Slot = 0
            Index = 0
            Kind = root.Kind
            Range = root.Range
            Depth = 0
            Materialized = Some root
        }

    use pending = new VisitBuffer()
    use found = new VisitBuffer()
    use ancestors = new VisitBuffer()
    let mutable current = initial

    let materialize () =
        let mutable first = ancestors.Count - 1

        while ancestors[first].Materialized.IsNone do
            first <- first - 1

        for index in first + 1 .. ancestors.Count - 1 do
            let entry = ancestors[index]

            let frame =
                Frame(projection, entry.TypeId, entry.Value, ancestors[index - 1].Materialized, entry.Slot, entry.Index, entry.Range)

            ancestors[index] <- { entry with Materialized = Some frame }

        ancestors[ancestors.Count - 1].Materialized.Value

    let collector =
        { new ICollector with
            member _.CancellationToken = cancellationToken

            member _.WantsType typeId =
                typeId < reaches.Length && reaches[typeId]

            member _.IsReturnTypeAlias value =
                let start = ancestors.Count - 2

                let result =
                    returnTypeOwner value (if start >= 0 then ValueSome start else ValueNone) (fun index ->
                        struct (ancestors[index].Value, if index > 0 then ValueSome(index - 1) else ValueNone))

                result.IsSome

            member _.Add(typeId, slot, index, value) =
                let relevant =
                    match summary, value with
                    | Some summary, (:? FSharpExpr as expression) ->
                        match expression.SourceExpression with
                        | ValueSome source -> summary.MayProduce source
                        | ValueNone -> true
                    | _ -> true

                if relevant && typeId < reaches.Length && reaches[typeId] then
                    let value = projection.Normalize(typeId, value)
                    let struct (kind, m) = projection.Describe(typeId, value, current.Range)

                    if streamSymbols && kind = symbolUseKind then
                        cancellationToken.ThrowIfCancellationRequested()
                        let frame = Frame(projection, typeId, value, Some(materialize ()), slot, index, m)
                        callback frame.Node
                    elif kind <> 0 && (branches[kind] || (kind < wanted.Length && wanted[kind])) then
                        found.Add
                            {
                                TypeId = typeId
                                Value = value
                                Slot = slot
                                Index = index
                                Kind = kind
                                Range = m
                                Depth = current.Depth + 1
                                Materialized = None
                            }
        }

    pending.Add initial

    while pending.Count > 0 do
        cancellationToken.ThrowIfCancellationRequested()
        current <- pending.Pop()

        if ancestors.Count > current.Depth then
            ancestors.Truncate current.Depth

        ancestors.Add current

        if current.Kind < wanted.Length && wanted[current.Kind] then
            callback (materialize ()).Node

        if branches[current.Kind] then
            found.Truncate 0
            projection.Collect(current.TypeId, current.Value, collector)

            if projection.IsSyntax then
                found.OrderBySource()

            let mutable index = found.Count - 1

            while index >= 0 do
                pending.Add found[index]
                index <- index - 1

let private bodyOrigin (root: Frame) (key: obj) =
    let rec search (frames: Frame list) =
        match frames with
        | [] -> ValueNone
        | frame :: tail ->
            let found =
                match frame.Value with
                | :? FSharpImplementationFileDeclaration as declaration ->
                    match declaration, key with
                    | FSharpImplementationFileDeclaration.Entity _, _ -> search frame.Children
                    | FSharpImplementationFileDeclaration.MemberOrFunctionOrValue(value, _, _),
                      (:? FSharp.Compiler.TypedTree.Binding as binding) ->
                        match value.Item with
                        | Item.Value value when obj.ReferenceEquals(value.Deref, binding.Var) -> ValueSome frame.Children.Head
                        | _ -> ValueNone
                    | FSharpImplementationFileDeclaration.InitAction body, (:? FSharp.Compiler.TypedTree.Expr as source) ->
                        match body.SourceExpression with
                        | ValueSome expression when obj.ReferenceEquals(expression, source) -> ValueSome frame.Children.Head
                        | _ -> ValueNone
                    | _ -> ValueNone
                | :? FileViewData
                | :? FSharpImplementationFileContents -> search frame.Children
                | _ -> ValueNone

            match found with
            | ValueSome frame -> ValueSome frame
            | ValueNone -> search tail

    match search [ root ] with
    | ValueSome frame -> frame
    | ValueNone -> invalidOp "The selected body has no canonical declaration."

let visit (root: Frame) wanted callback cancellationToken pruneTyped =
    let plan = AnalyzerTypedPruning.interest wanted

    let summary =
        if pruneTyped && not root.Projection.IsSyntax && plan.Mask <> 0UL then
            Some(AnalyzerTypedPruning.Summary(plan.Mask, cancellationToken))
        else
            None

    match summary with
    | Some summary when plan.Exclusive ->
        let contents =
            match root.Value with
            | :? FileViewData as data -> data.File.Contents.Value
            | :? FSharpImplementationFileContents as contents -> Some contents
            | _ -> None

        match contents with
        | Some contents ->
            for selection in AnalyzerTypedPruning.select summary cancellationToken contents do
                let body =
                    Frame(
                        root.Projection,
                        root.Projection.ExpressionTypeId,
                        selection.Body,
                        None,
                        0,
                        0,
                        selection.Body.Range,
                        origin = lazy (bodyOrigin root selection.Key)
                    )

                visitCore body wanted callback cancellationToken (Some summary)
        | None -> visitCore root wanted callback cancellationToken (Some summary)
    | _ -> visitCore root wanted callback cancellationToken summary

[<Sealed>]
type View<'Node when 'Node :> IAnalysisNode>(root: Frame) =
    member _.Root = unbox<'Node> root.Node

    member _.Visit(wanted: bool[], callback: 'Node -> unit, ?cancellationToken: CancellationToken, ?pruneTyped: bool) =
        visit
            root
            wanted
            (fun node -> callback (unbox<'Node> node))
            (defaultArg cancellationToken CancellationToken.None)
            (defaultArg pruneTyped true)
