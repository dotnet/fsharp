// Copyright (c) 2013 Anh-Dung Phan and Fantomas contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/fantomas 6e286d12a12f023face10866c9b205cb92f4ed01, analyzers/Fantomas.Analyzers/UnusedOpensAnalyzer.fs, and dotnet/fsharp src/Compiler/Service/ServiceAnalysis.fs (UnusedOpens).
module UnusedOpensAnalyzer

open System
open System.Collections.Generic
open FSharp.Analyzers

let private contains (outer: SourceSpan) (inner: SourceSpan) =
    (outer.StartLine, outer.StartColumn) <= (inner.StartLine, inner.StartColumn)
    && (outer.EndLine, outer.EndColumn) >= (inner.EndLine, inner.EndColumn)

let private attribute name (symbol: IFSharpSymbol) =
    symbol.Attributes
    |> List.exists (fun attr -> attr.AttributeType.TryFullName = Some name)

let private firstIdentifier (line: string) column =
    let mutable index = min column line.Length - 1

    if index >= 1 && line[index] = '`' && line[index - 1] = '`' then
        index <- line.LastIndexOf("``", index - 2, StringComparison.Ordinal) - 1
    else
        while index >= 0
              && (Char.IsLetterOrDigit line[index] || line[index] = '_' || line[index] = '\'') do
            index <- index - 1

    index < 0 || line[index] <> '.'

let private revealed (entity: IFSharpEntity) =
    let symbols = HashSet<IFSharpSymbol>()

    let unionCases (entity: IFSharpEntity) =
        if
            entity.IsFSharpUnion
            && not (attribute "Microsoft.FSharp.Core.RequireQualifiedAccessAttribute" entity)
        then
            for case in entity.UnionCases do
                symbols.Add case |> ignore

    for nested in entity.NestedEntities do
        symbols.Add nested |> ignore

        if nested.IsFSharpRecord then
            for field in nested.FSharpFields do
                symbols.Add field |> ignore

        unionCases nested

        if attribute "System.Runtime.CompilerServices.ExtensionAttribute" nested then
            for memberSymbol in nested.MembersFunctionsAndValues do
                if attribute "System.Runtime.CompilerServices.ExtensionAttribute" memberSymbol then
                    symbols.Add memberSymbol |> ignore

    for case in entity.ActivePatternCases do
        symbols.Add case |> ignore

    if not (entity.IsNamespace || entity.IsFSharpModule) then
        for memberSymbol in entity.MembersFunctionsAndValues do
            symbols.Add memberSymbol |> ignore

        if entity.IsEnum then
            for field in entity.FSharpFields do
                if field.IsStatic && field.IsLiteral then
                    symbols.Add field |> ignore

        unionCases entity

    symbols

let rec private autoOpens nested (entity: IFSharpEntity) =
    [
        yield entity, nested
        for child in entity.NestedEntities do
            if
                child.IsFSharpModule
                && attribute "Microsoft.FSharp.Core.AutoOpenAttribute" child
            then
                yield! autoOpens true child
    ]

let private unusedOpens (c: Context<IFSharpFile>) =
    let syntax = c.Node.Syntax
    let lines = syntax.SourceText.Split '\n'

    let line number =
        let index = number - syntax.Span.StartLine

        if index >= 0 && index < lines.Length then
            lines[index]
        else
            ""

    let uses =
        c.Node.SymbolUses
        |> List.choose (fun usage ->
            let symbol = usage.Symbol

            let symbol =
                match symbol with
                | :? IFSharpMemberOrFunctionOrValue as constructor when constructor.IsConstructor && not usage.IsFromDefinition ->
                    constructor.DeclaringEntity
                    |> Option.map (fun entity -> entity :> IFSharpSymbol)
                    |> Option.defaultValue symbol
                | _ -> symbol

            let keep =
                match symbol with
                | :? IFSharpMemberOrFunctionOrValue as memberSymbol when memberSymbol.IsExtensionMember -> true
                | :? IFSharpMemberOrFunctionOrValue as memberSymbol when not memberSymbol.IsModuleValueOrMember || usage.IsFromDefinition ->
                    false
                | :? IFSharpGenericParameter -> false
                | :? IFSharpUnionCase when usage.IsFromDefinition -> false
                | :? IFSharpField as field when field.DeclaringEntity |> Option.exists _.IsFSharpRecord -> true
                | :? IFSharpField as field when field.IsUnionCaseField -> false
                | _ -> firstIdentifier (line usage.Span.StartLine) usage.Span.EndColumn

            if keep then Some(symbol, usage.Span) else None)

    let direct = Dictionary<IFSharpEntity, ResizeArray<SourceSpan>>()
    let other = ResizeArray<IFSharpSymbol * SourceSpan>()

    for symbol, span in uses do
        let entity, memberSymbol, importedByType =
            match symbol with
            | :? IFSharpMemberOrFunctionOrValue as memberSymbol -> memberSymbol.DeclaringEntity, true, not memberSymbol.IsInstanceMember
            | :? IFSharpField as field -> field.DeclaringEntity, false, field.IsStatic
            | :? IFSharpEntity as entity -> entity.DeclaringEntity, false, false
            | :? IFSharpUnionCase as case -> Some case.DeclaringEntity, false, false
            | _ -> None, false, false

        let moduleMember =
            memberSymbol
            && (entity
                |> Option.exists (fun entity -> entity.IsNamespace || entity.IsFSharpModule))

        if not moduleMember then
            other.Add(symbol, span)

        entity
        |> Option.iter (fun entity ->
            if moduleMember || importedByType then
                if not (direct.ContainsKey entity) then
                    direct.Add(entity, ResizeArray())

                direct[entity].Add span)

    let used = Dictionary<IFSharpEntity, ResizeArray<SourceSpan>>()

    let cached =
        Dictionary<IFSharpEntity, Lazy<HashSet<IFSharpSymbol>>>(HashIdentity.Reference)

    for declaration in c.Node.OpenDeclarations do
        match declaration.Range with
        | Some span when not declaration.IsOwnNamespace ->
            let scope = declaration.AppliedScope
            let text = line span.StartLine

            let globalOpen =
                span.StartColumn <= text.Length
                && text.Substring(span.StartColumn).StartsWith("global.", StringComparison.Ordinal)

            if not globalOpen then
                let groups =
                    [
                        yield! declaration.Modules
                        for ty in declaration.Types do
                            yield! ty.TryTypeDefinition |> Option.toList
                    ]
                    |> List.map (autoOpens false)
                    |> List.choose (fun group ->
                        let remaining =
                            group
                            |> List.filter (fun (entity, _) ->
                                match used.TryGetValue entity with
                                | true, scopes -> not (scopes |> Seq.exists (fun previous -> contains previous scope))
                                | _ -> true)

                        if remaining |> List.exists (snd >> not) then
                            Some remaining
                        else
                            None)

                let inScope useSpan =
                    contains scope useSpan
                    && (useSpan.StartLine, useSpan.StartColumn) > (span.EndLine, span.EndColumn)

                let usedGroups =
                    groups
                    |> List.filter (
                        List.exists (fun (entity, _) ->
                            (match direct.TryGetValue entity with
                             | true, ranges -> ranges |> Seq.exists inScope
                             | _ -> false)
                            || other
                               |> Seq.exists (fun (symbol, range) ->
                                   if not (inScope range) then
                                       false
                                   else
                                       if not (cached.ContainsKey entity) then
                                           cached.Add(entity, lazy (revealed entity))

                                       cached[entity].Value.Contains symbol))
                    )

                if usedGroups.IsEmpty then
                    Diagnostic.create
                        span
                        "Remove this `open` declaration. Nothing in the file resolves through it, so it is a name the reader has to hold and a dependency the file does not have."
                    |> c.Emit
                else
                    for group in usedGroups do
                        for entity, _ in group do
                            if not (used.ContainsKey entity) then
                                used.Add(entity, ResizeArray())

                            used[entity].Add scope
        | _ -> ()

[<AnalyzerExport>]
let register () =
    analyzer [ rule "FANTOMAS-OPENS-001" { onTyped unusedOpens } ]
