// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
namespace FSharp.Analyzers

open System.Collections.Generic

module private Traversal =
    let visit children enter leave root =
        let pending = Stack<struct ('Node * bool)>()
        pending.Push(struct (root, false))

        while pending.Count > 0 do
            match pending.Pop() with
            | struct (node, true) -> leave node
            | struct (node, false) ->
                if enter node then
                    pending.Push(struct (node, true))

                    for child in List.rev (children node) do
                        pending.Push(struct (child, false))
                else
                    leave node

    let descendants children root =
        seq {
            let pending = Stack<'Node>()

            for child in List.rev (children root) do
                pending.Push child

            while pending.Count > 0 do
                let node = pending.Pop()
                yield node

                for child in List.rev (children node) do
                    pending.Push child
        }

    let ancestors parent node =
        parent node |> Seq.unfold (Option.map (fun node -> node, parent node))

    let tryAs<'T, 'Node when 'T :> IAnalysisNode and 'Node :> IAnalysisNode> (node: 'Node) =
        match node :> IAnalysisNode with
        | :? 'T as node -> Some node
        | _ -> None

[<RequireQualifiedAccess>]
module Syntax =
    let ancestors (node: ISyntaxNode) =
        Traversal.ancestors (fun (node: ISyntaxNode) -> node.Parent) node

    let descendants (node: ISyntaxNode) =
        Traversal.descendants (fun (node: ISyntaxNode) -> node.Children) node

    let visit enter leave (node: ISyntaxNode) =
        Traversal.visit (fun (node: ISyntaxNode) -> node.Children) enter leave node

    let tryParent<'T when 'T :> ISyntaxNode> (node: ISyntaxNode) =
        ancestors node |> Seq.tryPick Traversal.tryAs<'T, _>

    let descendantsOfType<'T when 'T :> ISyntaxNode> (node: ISyntaxNode) =
        descendants node |> Seq.choose Traversal.tryAs<'T, _>

    let containsDirectives (node: ISyntaxNode) =
        let directives: IAnalysisNode seq =
            match tryParent<IParsedImplFileInput> node, tryParent<IParsedSigFileInput> node with
            | Some file, _ -> Seq.append (Seq.cast file.ConditionalDirectives) (Seq.cast file.WarnDirectives)
            | _, Some file -> Seq.append (Seq.cast file.ConditionalDirectives) (Seq.cast file.WarnDirectives)
            | None, None -> Seq.empty

        directives
        |> Seq.exists (fun directive ->
            directive.Span.StartLine > node.Span.StartLine
            && directive.Span.StartLine < node.Span.EndLine)

[<RequireQualifiedAccess>]
module Typed =
    let ancestors (node: IExprNode) =
        Traversal.ancestors (fun (node: IExprNode) -> node.Parent) node

    let descendants (node: IExprNode) =
        Traversal.descendants (fun (node: IExprNode) -> node.Children) node

    let visit enter leave (node: IExprNode) =
        Traversal.visit (fun (node: IExprNode) -> node.Children) enter leave node

    let tryParent<'T when 'T :> IExprNode> (node: IExprNode) =
        ancestors node |> Seq.tryPick Traversal.tryAs<'T, _>

    let descendantsOfType<'T when 'T :> IExprNode> (node: IExprNode) =
        descendants node |> Seq.choose Traversal.tryAs<'T, _>
