// Copyright (c) 2019 Lambda Factory. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/FSharp.EventHorizon dec152d36d66baf8d8d9a28398bbdbc5942bbfcc, src/FSharp.EventHorizon.Analyzer/Library.fs.
module EventHorizonAnalyzer

open System
open System.Collections.Generic
open FSharp.Analyzers

let rec private members (entity: IFSharpEntity) =
    seq {
        if not entity.IsProvided then
            for symbol in entity.MembersFunctionsAndValues do
                if
                    not (
                        symbol.IsInstanceMember
                        || symbol.IsPropertyGetterMethod
                        || symbol.IsPropertySetterMethod
                        || symbol.IsEvent
                    )
                then
                    yield symbol

            for nested in entity.NestedEntities do
                yield! members nested
    }

let private signature (symbol: IFSharpMemberOrFunctionOrValue) =
    [
        for group in symbol.CurriedParameterGroups do
            for parameter in group do
                yield parameter.Type
        yield symbol.ReturnParameter.Type
    ]

let private flat (types: IFSharpType list) =
    types
    |> List.collect (fun ty ->
        if ty.IsFunctionType then
            defaultArg ty.TryGenericArguments []
        else
            [ ty ])

let private matches expected suggested =
    let substitutions = Dictionary<IFSharpGenericParameter, IFSharpType>()

    let rec compare expected suggested =
        let expected, suggested = flat expected, flat suggested

        expected.Length = suggested.Length
        && List.forall2
            (fun (a: IFSharpType) (b: IFSharpType) ->
                if a = b then
                    true
                elif b.IsGenericParameter then
                    match b.TryGenericParameter with
                    | Some parameter when parameter.Constraints.IsEmpty ->
                        match substitutions.TryGetValue parameter with
                        | true, previous -> previous = a
                        | _ ->
                            substitutions.Add(parameter, a)
                            true
                    | _ -> false
                else
                    let aa, bb =
                        defaultArg a.TryGenericArguments [], defaultArg b.TryGenericArguments []

                    a.TryTypeDefinition.IsSome
                    && a.TryTypeDefinition = b.TryTypeDefinition
                    && not aa.IsEmpty
                    && aa.Length = bb.Length
                    && compare aa bb)
            expected
            suggested

    compare expected suggested

let private hidden (symbol: IFSharpMemberOrFunctionOrValue) =
    symbol.Attributes
    |> List.exists (fun attribute ->
        attribute.NamedArguments
        |> List.exists (fun (_, name, _, value) -> name = "IsHidden" && value.TryBoolean = Some true))

let private shortName (name: string) =
    [
        "Microsoft.FSharp.Core.Operators."
        "Microsoft.FSharp.Core."
        "Microsoft.FSharp.Collections."
        "Microsoft.FSharp.Control."
        "Microsoft.FSharp.Text."
    ]
    |> List.fold (fun (name: string) prefix -> name.Replace(prefix, "")) name

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "TON 618" {
                onProject (fun (c: Context<IFSharpProject>) ->
                    let assemblies =
                        [
                            yield c.Node.Assembly
                            for _, assemblies in c.Node.ReferencedAssemblies |> List.groupBy _.FileName |> List.rev do
                                for assembly in assemblies do
                                    yield assembly.Contents
                        ]

                    let candidates =
                        [
                            for assembly in assemblies do
                                let seen = HashSet<string * string>()

                                for entity in assembly.Entities do
                                    for memberSymbol in members entity do
                                        match memberSymbol.TryFullName with
                                        | Some name ->
                                            let display = memberSymbol.DisplayName

                                            let compiled = memberSymbol.CompiledName

                                            for identifier in
                                                [
                                                    yield display
                                                    if
                                                        display.StartsWith("(", StringComparison.Ordinal)
                                                        && compiled.StartsWith("op_", StringComparison.Ordinal)
                                                    then
                                                        yield compiled
                                                ] do
                                                if seen.Add(name, identifier) && not (hidden memberSymbol) then
                                                    yield memberSymbol
                                        | _ -> ()
                        ]

                    for file in c.Node.Files do
                        for node in Typed.descendantsOfType<IFSharpExprCall> file do
                            if node.Member.TryFullName = Some "EventHorizon.Hole.hole" then
                                let types = node.MemberTypeArgs

                                let replacements =
                                    candidates
                                    |> List.filter (signature >> matches types)
                                    |> List.choose _.TryFullName
                                    |> List.map shortName
                                    |> List.sortBy (fun name -> name |> Seq.filter ((=) '.') |> Seq.length)

                                let typeText =
                                    types
                                    |> flat
                                    |> List.map (fun ty -> shortName ty.DisplayName)
                                    |> String.concat " -> "

                                let names = String.concat "\n  * " replacements

                                let mutable diagnostic =
                                    Diagnostic.create
                                        node.Span
                                        $"Found black hole of type `{typeText}`\nCan be replaced with:\n  * {names}"

                                for replacement in replacements do
                                    diagnostic <-
                                        diagnostic
                                        |> Diagnostic.withFix
                                            replacement
                                            [
                                                {
                                                    Span = node.Span
                                                    NewText = replacement
                                                }
                                            ]

                                c.Emit diagnostic)
            }
        ]
