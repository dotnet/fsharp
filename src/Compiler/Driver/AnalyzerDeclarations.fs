// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module internal FSharp.Compiler.AnalyzerDeclarations

open System.Collections.Generic
open FSharp.Compiler.Symbols

let rec normalize declarations =
    let members =
        Dictionary<FSharpEntity, ResizeArray<FSharpImplementationFileDeclaration>>()

    for declaration in declarations do
        match declaration with
        | FSharpImplementationFileDeclaration.Entity(entity, _) when not entity.IsFSharpModule && not entity.IsNamespace ->
            members[entity] <- ResizeArray()
        | _ -> ()

    let retained = ResizeArray()

    for declaration in declarations do
        let owner =
            match declaration with
            | FSharpImplementationFileDeclaration.MemberOrFunctionOrValue(value, _, _) -> value.DeclaringEntity
            | FSharpImplementationFileDeclaration.Entity _
            | FSharpImplementationFileDeclaration.InitAction _ -> None

        match owner with
        | Some entity when members.ContainsKey entity -> members[entity].Add declaration
        | _ -> retained.Add declaration

    [
        for declaration in retained do
            match declaration with
            | FSharpImplementationFileDeclaration.Entity(entity, children) ->
                let children =
                    match members.TryGetValue entity with
                    | true, added -> [ yield! children; yield! added ]
                    | _ -> children

                yield FSharpImplementationFileDeclaration.Entity(entity, normalize children)
            | FSharpImplementationFileDeclaration.MemberOrFunctionOrValue _
            | FSharpImplementationFileDeclaration.InitAction _ -> yield declaration
    ]
