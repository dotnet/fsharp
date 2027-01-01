// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module FSharp.Analyzers.BannedApi.Analyzer

open System
open System.Collections.Generic
open System.IO
open System.Runtime.CompilerServices
open FSharp.Analyzers

type private Entry =
    {
        Id: string
        Message: string
        Span: SourceSpan
    }

type private Resolution =
    {
        Symbols: Dictionary<IFSharpSymbol, Entry>
        Matches: Dictionary<IFSharpSymbol, Entry option>
        Ids: HashSet<string>
    }

let private files (file: AdditionalText) =
    let name = Path.GetFileName file.Path

    name.StartsWith("BannedSymbols.", StringComparison.Ordinal)
    && name.EndsWith(".txt", StringComparison.Ordinal)

let private parse (inputs: AdditionalText list) =
    [
        for file in
            inputs
            |> List.filter files
            |> List.sortWith (fun a b -> StringComparer.Ordinal.Compare(a.Path, b.Path)) do
            for index, original in file.Text.Split '\n' |> Array.indexed do
                let comment = original.IndexOf("//", StringComparison.Ordinal)

                let line =
                    (if comment < 0 then
                         original
                     else
                         original.Substring(0, comment))
                        .Trim()

                let semicolon = line.IndexOf ';'

                let id, message =
                    if semicolon < 0 then
                        line, ""
                    else
                        line.Substring(0, semicolon).Trim(), line.Substring(semicolon + 1).Trim()

                if id.Length > 2 && id[1] = ':' && "TMPFEN".IndexOf(id[0]) >= 0 then
                    yield
                        {
                            Id = id
                            Message = message
                            Span =
                                {
                                    FileName = file.Path
                                    StartLine = index + 1
                                    StartColumn = 0
                                    EndLine = index + 1
                                    EndColumn = original.TrimEnd('\r').Length
                                }
                        }
    ]

let private identity (symbol: IFSharpSymbol) =
    match symbol with
    | :? IFSharpEntity as entity ->
        (if entity.IsNamespace then
             entity.TryFullName
             |> Option.map (fun name -> "N:" + name)
             |> Option.defaultValue ""
         else
             entity.XmlDocSig)
    | :? IFSharpMemberOrFunctionOrValue as memberValue -> memberValue.XmlDocSig
    | :? IFSharpField as field -> field.XmlDocSig
    | :? IFSharpUnionCase as case -> case.XmlDocSig
    | :? IFSharpActivePatternCase as case -> case.XmlDocSig
    | _ -> ""

let rec private sameType (a: IFSharpType) (b: IFSharpType) =
    let a =
        if a.IsAbbreviation then
            defaultArg a.TryAbbreviatedType a
        else
            a

    let b =
        if b.IsAbbreviation then
            defaultArg b.TryAbbreviatedType b
        else
            b

    if a = b then
        true
    elif a.IsGenericParameter && b.IsGenericParameter then
        true
    else
        let aa, bb =
            defaultArg a.TryGenericArguments [], defaultArg b.TryGenericArguments []

        a.TryTypeDefinition = b.TryTypeDefinition
        && a.IsFunctionType = b.IsFunctionType
        && a.IsTupleType = b.IsTupleType
        && not aa.IsEmpty
        && aa.Length = bb.Length
        && List.forall2 sameType aa bb

let private parameters (memberValue: IFSharpMemberOrFunctionOrValue) =
    memberValue.CurriedParameterGroups |> List.map (List.map _.Type)

let private sameParameters a b =
    List.length a = List.length b
    && List.forall2 (fun a b -> List.length a = List.length b && List.forall2 sameType a b) a b

let private inherited (memberValue: IFSharpMemberOrFunctionOrValue) =
    seq {
        if memberValue.IsOverrideOrExplicitInterfaceImplementation then
            let visited = HashSet<IFSharpEntity>()

            let rec members (entity: IFSharpEntity) name arguments =
                seq {
                    if visited.Add entity then
                        for candidate in entity.MembersFunctionsAndValues do
                            if candidate.LogicalName = name && sameParameters (parameters candidate) arguments then
                                yield candidate :> IFSharpSymbol

                        for ty in [ yield! entity.BaseType |> Option.toList; yield! entity.DeclaredInterfaces ] do
                            match ty.TryTypeDefinition with
                            | Some parent -> yield! members parent name arguments
                            | None -> ()
                }

            for signature in memberValue.ImplementedAbstractSignatures do
                match signature.DeclaringType.TryTypeDefinition with
                | Some entity -> yield! members entity signature.Name (signature.AbstractArguments |> List.map (List.map _.Type))
                | None -> ()

            match
                memberValue.DeclaringEntity
                |> Option.bind _.BaseType
                |> Option.bind _.TryTypeDefinition
            with
            | Some entity -> yield! members entity memberValue.LogicalName (parameters memberValue)
            | None -> ()
    }

let private memberStem (id: string) =
    let arguments = id.IndexOf '('
    let id = if arguments < 0 then id else id.Substring(0, arguments)
    let generic = id.IndexOf("``", StringComparison.Ordinal)
    let id = if generic < 0 then id else id.Substring(0, generic)
    id.Substring 2

[<AnalyzerExport>]
let register () =
    configured [ "RS0030"; "RS0031" ] (fun project ->
        let entries = parse project.AdditionalFiles
        let hasNamespaceBans = entries |> List.exists (fun entry -> entry.Id[0] = 'N')
        let banned = Dictionary<string, Entry>(StringComparer.Ordinal)

        for entry in List.rev entries do
            banned[entry.Id] <- entry

        let members =
            entries
            |> List.filter (fun entry -> entry.Id[0] <> 'T' && entry.Id[0] <> 'N')
            |> List.choose (fun entry ->
                let stem = memberStem entry.Id
                let dot = stem.LastIndexOf '.'

                if dot < 0 then
                    None
                else
                    Some(stem.Substring(0, dot), stem.Substring(dot + 1)))

        let names = HashSet<string>(members |> List.map snd, StringComparer.Ordinal)

        let typeNames =
            HashSet<string>(
                entries
                |> Seq.filter (fun entry -> entry.Id[0] = 'T')
                |> Seq.map (fun entry ->
                    let name = entry.Id.Substring 2
                    name.Substring(name.LastIndexOf '.' + 1)),
                StringComparer.Ordinal
            )

        let owners = Dictionary<string, HashSet<string>>(StringComparer.Ordinal)

        for owner, members in members |> List.groupBy fst do
            owners.Add(owner, HashSet<string>(members |> List.map snd, StringComparer.Ordinal))

        let entityPaths =
            [
                for entry in entries do
                    if entry.Id[0] = 'T' || entry.Id[0] = 'N' then
                        yield entry.Id.Substring 2

                        if entry.Id[0] = 'T' then
                            let dot = entry.Id.LastIndexOf '.'

                            if dot > 2 then
                                yield entry.Id.Substring(2, dot - 2)

                for owner, _ in members do
                    yield owner
            ]
            |> List.distinct

        let resolutions = ConditionalWeakTable<IFSharpProjectSignature, Lazy<Resolution>>()

        let resolve (cancellationToken: System.Threading.CancellationToken) (project: IFSharpProjectSignature) =
            let symbols = Dictionary<IFSharpSymbol, Entry>()
            let ids = HashSet<string>(StringComparer.Ordinal)

            let add (symbol: IFSharpSymbol) =
                let xmlId = identity symbol

                match banned.TryGetValue xmlId with
                | true, entry ->
                    ids.Add xmlId |> ignore
                    symbols[symbol] <- entry

                    match symbol with
                    | :? IFSharpMemberOrFunctionOrValue as value ->
                        let accessors =
                            if value.IsProperty then
                                [ value.TryGetterMethod; value.TrySetterMethod ]
                            elif value.IsEvent then
                                [ value.TryEventAddMethod; value.TryEventRemoveMethod ]
                            else
                                []

                        for accessor in accessors |> List.choose id do
                            symbols[accessor] <- entry
                    | _ -> ()
                | _ -> ()

            for assembly in
                [
                    yield project.Assembly
                    for assembly in project.ReferencedAssemblies do
                        yield assembly.Contents
                ] do
                cancellationToken.ThrowIfCancellationRequested()

                for path in entityPaths do
                    cancellationToken.ThrowIfCancellationRequested()

                    match assembly.FindEntityByPath(path.Split '.' |> List.ofArray) with
                    | Some entity ->
                        add entity

                        if typeNames.Count > 0 && entity.IsFSharpUnion then
                            for case in entity.UnionCases do
                                if typeNames.Contains case.Name then
                                    add case

                        match owners.TryGetValue path with
                        | true, wanted ->
                            for value in entity.MembersFunctionsAndValues do
                                if wanted.Contains(value.CompiledName.Replace('.', '#')) then
                                    add value

                            for field in entity.FSharpFields do
                                if wanted.Contains field.Name then
                                    add field

                            for case in entity.ActivePatternCases do
                                if wanted.Contains case.Name || case.Group.Name |> Option.exists wanted.Contains then
                                    add case
                        | _ -> ()
                    | None -> ()

            {
                Symbols = symbols
                Matches = Dictionary()
                Ids = ids
            }

        let resolution (context: Context<'T>) =
            let compilation = context.Compilation

            match resolutions.TryGetValue compilation with
            | true, cached -> cached.Value
            | _ ->
                let ct = context.CancellationToken
                resolutions.GetValue(compilation, fun project -> lazy (resolve ct project)).Value

        let rec find (resolved: Resolution) (symbol: IFSharpSymbol) =
            let containing entity =
                entity |> Option.bind (fun entity -> find resolved entity)

            match symbol with
            | :? IFSharpMemberOrFunctionOrValue as value ->
                match value.DeclaringEntity with
                | None -> None
                | Some owner when
                    names.Count = 0
                    || not (
                        names.Contains(value.CompiledName.Replace('.', '#'))
                        || names.Contains value.DisplayName
                    )
                    ->
                    find resolved owner
                | Some _ -> findCached resolved symbol
            | :? IFSharpField as value when not (names.Contains value.Name) -> containing value.DeclaringEntity
            | :? IFSharpUnionCase as value when not (typeNames.Contains value.Name) -> find resolved value.DeclaringEntity
            | :? IFSharpActivePatternCase as value when not (names.Contains(defaultArg value.Group.Name value.Name)) ->
                containing value.Group.DeclaringEntity
            | :? IFSharpEntity
            | :? IFSharpField
            | :? IFSharpUnionCase
            | :? IFSharpActivePatternCase -> findCached resolved symbol
            | _ -> None

        and findCached (resolved: Resolution) (symbol: IFSharpSymbol) =
            match resolved.Matches.TryGetValue symbol with
            | true, entry -> entry
            | _ ->
                let direct symbol =
                    match resolved.Symbols.TryGetValue symbol with
                    | true, entry -> Some entry
                    | _ -> None

                let resolveImplementationSymbol () =
                    // Implementation-only declarations may be absent from an explicit signature.
                    let candidate =
                        match symbol with
                        | :? IFSharpEntity as value -> typeNames.Contains value.CompiledName
                        | :? IFSharpUnionCase as value -> typeNames.Contains value.Name
                        | _ when names.Count = 0 -> false
                        | _ ->
                            let owner =
                                match symbol with
                                | :? IFSharpMemberOrFunctionOrValue as value when names.Contains(value.CompiledName.Replace('.', '#')) ->
                                    value.DeclaringEntity
                                | :? IFSharpField as value when names.Contains value.Name -> value.DeclaringEntity
                                | :? IFSharpActivePatternCase as value when names.Contains(defaultArg value.Group.Name value.Name) ->
                                    value.Group.DeclaringEntity
                                | _ -> None

                            owner
                            |> Option.exists (fun owner ->
                                let id = owner.XmlDocSig
                                id.Length > 2 && owners.ContainsKey(id.Substring 2))

                    if candidate then
                        match banned.TryGetValue(identity symbol) with
                        | true, entry ->
                            resolved.Symbols[symbol] <- entry
                            resolved.Ids.Add entry.Id |> ignore
                            Some entry
                        | _ -> None
                    else
                        None

                let inherited () =
                    match symbol with
                    | :? IFSharpMemberOrFunctionOrValue as value when names.Contains value.CompiledName || names.Contains value.DisplayName ->
                        inherited value |> Seq.tryPick direct
                    | _ -> None

                let containing (entity: IFSharpEntity option) =
                    entity |> Option.bind (fun entity -> find resolved entity)

                let entry =
                    direct symbol
                    |> Option.orElseWith resolveImplementationSymbol
                    |> Option.orElseWith inherited
                    |> Option.orElseWith (fun () ->
                        match symbol with
                        | :? IFSharpEntity as value ->
                            let rec namespaceEntry (name: string) =
                                match banned.TryGetValue("N:" + name) with
                                | true, entry -> Some entry
                                | _ ->
                                    let dot = name.LastIndexOf '.'

                                    if dot < 0 then
                                        None
                                    else
                                        namespaceEntry (name.Substring(0, dot))

                            (if hasNamespaceBans then
                                 value.Namespace |> Option.bind namespaceEntry
                             else
                                 None)
                            |> Option.orElseWith (fun () -> containing value.DeclaringEntity)
                        | :? IFSharpMemberOrFunctionOrValue as value -> containing value.DeclaringEntity
                        | :? IFSharpField as value -> containing value.DeclaringEntity
                        | :? IFSharpUnionCase as value -> containing (Some value.DeclaringEntity)
                        | :? IFSharpActivePatternCase as value -> containing value.Group.DeclaringEntity
                        | _ -> None)

                resolved.Matches[symbol] <- entry
                entry

        let duplicates =
            entries
            |> List.groupBy _.Id
            |> List.filter (fun (_, entries) -> entries.Length > 1)

        let rules =
            [
                rule "RS0030" {
                    onTyped (fun (context: Context<IFSharpFile>) ->
                        let mutable excludeGenerated = false

                        match context.Options.TryGetValue "dotnet_banned_api_analyzer.exclude_generated_code" with
                        | ValueSome value -> Boolean.TryParse(value, &excludeGenerated) |> ignore
                        | ValueNone -> ()

                        if not excludeGenerated || not context.IsGeneratedCode then
                            let resolved = lazy (resolution context)

                            for symbolUse in context.Node.SymbolUses do
                                context.CancellationToken.ThrowIfCancellationRequested()

                                if not symbolUse.IsFromDefinition then
                                    let symbol = symbolUse.Symbol

                                    match find resolved.Value symbol with
                                    | Some entry ->
                                        let suffix = if entry.Message = "" then "" else ": " + entry.Message

                                        Diagnostic.create
                                            symbolUse.Span
                                            $"""The symbol '{symbol.DisplayName}' is banned in this project{suffix}"""
                                        |> context.Emit
                                    | None -> ())
                }
                rule "RS0031" {
                    onProject (fun (context: Context<IFSharpProjectSignature>) ->
                        if not duplicates.IsEmpty then
                            let resolved = resolution context

                            for id, entries in duplicates do
                                if resolved.Ids.Contains id then
                                    for entry in List.tail entries do
                                        Diagnostic.create
                                            entry.Span
                                            $"The symbol '{id}' is listed multiple times in the list of banned APIs"
                                        |> context.Emit)
                }
            ]

        if entries.IsEmpty then [] else rules)
