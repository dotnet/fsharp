// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module internal FSharp.Compiler.AnalyzerDeclaredSymbols

open System.Collections.Generic
open System.Threading
open Internal.Utilities.Collections
open Internal.Utilities.Library
open FSharp.Compiler.NameResolution
open FSharp.Compiler.Symbols
open FSharp.Compiler.Text
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeBasics

[<NoEquality; NoComparison>]
type Declaration =
    {
        Symbol: FSharpSymbol
        Range: range
        Children: Declaration list
    }

let create (environment: SymbolEnv) fileName (cancellationToken: CancellationToken) (signature: ModuleOrNamespaceType) =
    let seen = HashSet<FSharpSymbol>()

    let location (symbol: FSharpSymbol) =
        match symbol.SignatureLocation with
        | Some location ->
            if AnalyzerLoader.pathComparer.Equals(location.FileName, fileName) then
                ValueSome location
            else
                ValueNone
        | None ->
            match symbol.DeclarationLocation with
            | Some location when AnalyzerLoader.pathComparer.Equals(location.FileName, fileName) -> ValueSome location
            | _ -> ValueNone

    let add (symbol: FSharpSymbol) children =
        cancellationToken.ThrowIfCancellationRequested()

        let generated =
            match symbol with
            | :? FSharpMemberOrFunctionOrValue as value -> value.IsCompilerGenerated
            | :? FSharpField as field -> field.IsCompilerGenerated
            | _ -> false

        match location symbol with
        | ValueSome location when not generated && seen.Add symbol ->
            [
                {
                    Symbol = symbol
                    Range = location
                    Children = children
                }
            ]
        | _ -> children

    let memberSymbols (value: FSharpMemberOrFunctionOrValue) =
        let cases =
            match value.Item with
            | Item.Value value ->
                [
                    for case in ActivePatternElemsOfValRef environment.g value do
                        yield! add (FSharpSymbol.Create(environment, Item.ActivePatternCase case)) []
                ]
            | _ -> []

        add value cases

    let rec entitySymbols (entity: FSharpEntity) =
        cancellationToken.ThrowIfCancellationRequested()

        let children =
            if entity.IsFSharpAbbreviation then
                []
            else
                [
                    for memberValue in entity.MembersFunctionsAndValues do
                        yield! memberSymbols memberValue
                    for field in entity.FSharpFields do
                        yield! add field []
                    for case in entity.UnionCases do
                        let fields =
                            [
                                for field in case.Fields do
                                    yield! add field []
                            ]

                        yield! add case fields
                    for entity in entity.NestedEntities do
                        yield! entitySymbols entity
                ]

        add entity children

    [
        for entity in signature.AllEntities |> QueueList.toList do
            yield! entitySymbols (FSharpEntity(environment, mkLocalEntityRef entity))
        for value in signature.AllValsAndMembers do
            yield! memberSymbols (FSharpMemberOrFunctionOrValue.Shared(environment, mkLocalValRef value))
    ]

let generatedAttributes
    (environment: SymbolEnv)
    (signature: ModuleOrNamespaceType option)
    (implementation: CheckedImplFile option)
    (cancellationToken: CancellationToken)
    =
    let ranges = ResizeArray<range>()

    let attributes (attributes: Attribs) =
        for attribute in attributes do
            cancellationToken.ThrowIfCancellationRequested()
            let entity = FSharpEntity(environment, attribute.TyconRef)

            if entity.TryFullName = Some "System.CodeDom.Compiler.GeneratedCodeAttribute" then
                ranges.Add attribute.Range

    let value (value: Val) =
        attributes value.Attribs

        for parameter in value.Typars do
            attributes parameter.Attribs

        match value.ValReprInfo with
        | Some(ValReprInfo(args = args; result = result)) ->
            for group in args do
                for argument in group do
                    attributes (argument.Attribs.AsList())

            attributes (result.Attribs.AsList())
        | None -> ()

    let rec entity (entity: Entity) =
        cancellationToken.ThrowIfCancellationRequested()
        attributes entity.Attribs

        for parameter in entity.Typars do
            attributes parameter.Attribs

        if entity.IsModuleOrNamespace then
            moduleSignature entity.ModuleOrNamespaceType
        else
            for field in entity.AllFieldsArray do
                attributes field.PropertyAttribs
                attributes field.FieldAttribs

            for case in entity.UnionCasesArray do
                attributes case.Attribs

                for field in case.RecdFieldsArray do
                    attributes field.PropertyAttribs
                    attributes field.FieldAttribs

            for memberValue in entity.MembersOfFSharpTyconSorted do
                value memberValue.Deref

    and moduleSignature (signature: ModuleOrNamespaceType) =
        for item in signature.AllEntities |> QueueList.toList do
            entity item

        for item in signature.AllValsAndMembers do
            value item

    let rec contents body =
        cancellationToken.ThrowIfCancellationRequested()

        match body with
        | TMDefs definitions -> List.iter contents definitions
        | TMDefLet(binding, _) -> value binding.Var
        | TMDefRec(_, _, entities, bindings, _) ->
            List.iter entity entities

            for binding in bindings do
                match binding with
                | ModuleOrNamespaceBinding.Binding binding -> value binding.Var
                | ModuleOrNamespaceBinding.Module(moduleEntity, body) ->
                    attributes moduleEntity.Attribs
                    contents body
        | TMDefOpens _
        | TMDefDo _ -> ()

    match implementation with
    | Some implementation -> contents implementation.Contents
    | None -> signature |> Option.iter moduleSignature

    List.ofSeq ranges
