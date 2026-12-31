// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
namespace FSharp.Analyzers

/// Navigation through the owning edges of a syntax view.
[<RequireQualifiedAccess>]
module Syntax =
    /// The parents of the node, nearest first. The node itself is not included.
    val ancestors: node: ISyntaxNode -> ISyntaxNode seq

    /// The nodes below the node, depth-first in source order. The node itself is not included.
    val descendants: node: ISyntaxNode -> ISyntaxNode seq

    /// Walks the node and its descendants depth-first. When enter returns false, the walk skips the children of that node.
    val visit: enter: (ISyntaxNode -> bool) -> leave: (ISyntaxNode -> unit) -> node: ISyntaxNode -> unit

    /// The nearest ancestor of type 'T.
    val tryParent<'T when 'T :> ISyntaxNode> : node: ISyntaxNode -> 'T option

    /// The descendants of type 'T, in the order of descendants.
    val descendantsOfType<'T when 'T :> ISyntaxNode> : node: ISyntaxNode -> 'T seq

    /// Whether a conditional or warning directive line lies inside the node's span.
    /// A fix that replaces the whole span would remove that directive.
    val containsDirectives: node: ISyntaxNode -> bool

/// Navigation through checked expression, declaration and file nodes. Compiler witnesses are excluded.
[<RequireQualifiedAccess>]
module Typed =
    /// The parents of the node, nearest first. The node itself is not included.
    val ancestors: node: IExprNode -> IExprNode seq

    /// The nodes below the node, depth-first in child order. The node itself is not included.
    val descendants: node: IExprNode -> IExprNode seq

    /// Walks the node and its descendants depth-first. When enter returns false, the walk skips the children of that node.
    val visit: enter: (IExprNode -> bool) -> leave: (IExprNode -> unit) -> node: IExprNode -> unit

    /// The nearest ancestor of type 'T.
    val tryParent<'T when 'T :> IExprNode> : node: IExprNode -> 'T option

    /// The descendants of type 'T, in the order of descendants.
    val descendantsOfType<'T when 'T :> IExprNode> : node: IExprNode -> 'T seq
