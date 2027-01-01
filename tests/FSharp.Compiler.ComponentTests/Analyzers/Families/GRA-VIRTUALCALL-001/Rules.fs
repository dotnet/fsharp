// Copyright (c) G-Research. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from G-Research/fsharp-analyzers 7ab2d8906209560ed96808a27e57f41fe05000fa, src/FSharp.Analyzers/VirtualCallAnalyzer.fs.
module VirtualCallAnalyzer

open System
open FSharp.Analyzers

let private allCollections =
    set [ "length"; "max"; "min"; "contains"; "exists"; "foldBack"; "fold" ]

let private arrayAndList =
    set
        [
            "average"
            "head"
            "tryHead"
            "last"
            "tryLast"
            "exactlyOne"
            "tryExactlyOne"
            "sum"
            "averageBy"
            "compareWith"
            "countBy"
            "exists2"
            "find"
            "findBack"
            "findIndex"
            "findIndexBack"
            "fold2"
            "foldBack2"
            "forall2"
            "item"
            "iteri"
            "iter2"
            "iteri2"
            "maxBy"
            "minBy"
            "pick"
            "reduce"
            "reduceBack"
            "sumBy"
            "tryFind"
            "tryFindBack"
            "tryFindIndex"
            "tryFindIndexBack"
            "tryItem"
            "tryPick"
        ]

let private logicalName (ty: IFSharpType) =
    ty.TryTypeDefinition |> Option.map _.LogicalName

let private coerceToCollection includeSet (node: IFSharpExpr) =
    match node with
    | :? IFSharpExprCoerce as conversion when logicalName conversion.TargetType = Some "seq`1" ->
        let definition = conversion.Expr.Type.TryTypeDefinition

        let name =
            definition
            |> Option.bind (fun entity ->
                if entity.IsFSharpAbbreviation then
                    entity.TryAbbreviatedType
                    |> Option.bind (fun ty ->
                        ty.BasicQualifiedName
                        |> Option.filter (fun name -> name.StartsWith("Microsoft.FSharp", StringComparison.Ordinal))
                        |> Option.bind (fun _ -> logicalName ty))
                elif
                    entity.AccessPath = "Microsoft.FSharp.Collections"
                    || entity.AccessPath = "Microsoft.FSharp.Core"
                then
                    Some entity.LogicalName
                else
                    None)

        match name with
        | Some("[]`1" | "array`1") -> Some "Array"
        | Some("list`1" | "List`1") -> Some "List"
        | Some "Set`1" when includeSet -> Some "Set"
        | _ -> None
    | _ -> None

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "GRA-VIRTUALCALL-001" {
                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    let symbol = c.Node.Member
                    let name = symbol.DisplayName

                    if
                        symbol.TryFullName = Some("Microsoft.FSharp.Collections.Seq." + name)
                        && (allCollections.Contains name || arrayAndList.Contains name)
                    then
                        let indexes =
                            symbol.CurriedParameterGroups
                            |> List.mapi (fun index parameters ->
                                match parameters with
                                | [ parameter ] when logicalName parameter.Type = Some "seq`1" -> Some index
                                | _ -> None)
                            |> List.choose id

                        let args = c.Node.Args

                        if not indexes.IsEmpty && args.Length > List.last indexes then
                            let modules =
                                indexes
                                |> List.choose (fun i -> coerceToCollection (allCollections.Contains name) args[i])

                            match List.distinct modules with
                            | [ moduleName ] when modules.Length = indexes.Length ->
                                let replacement, length =
                                    if
                                        moduleName = "Set"
                                        && c.Node.SourceText.StartsWith("Seq.length", StringComparison.Ordinal)
                                    then
                                        "Set.count", 10
                                    elif
                                        moduleName = "Set"
                                        && c.Node.SourceText.StartsWith("Seq.max", StringComparison.Ordinal)
                                    then
                                        "Set.maxElement", 7
                                    elif
                                        moduleName = "Set"
                                        && c.Node.SourceText.StartsWith("Seq.min", StringComparison.Ordinal)
                                    then
                                        "Set.minElement", 7
                                    else
                                        moduleName, 3

                                let span =
                                    { c.Span with
                                        EndLine = c.Span.StartLine
                                        EndColumn = c.Span.StartColumn + length
                                    }

                                Diagnostic.create
                                    c.Span
                                    $"Consider replacing the call of Seq.{name} with a function from the {moduleName} module to avoid the costs of virtual calls."
                                |> Diagnostic.withFix "Use the collection module" [ { Span = span; NewText = replacement } ]
                                |> c.Emit
                            | _ -> ())
            }
        ]
