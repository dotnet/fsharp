// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal FSharp.Compiler.RuntimeAsyncOperandRewrite

open FSharp.Compiler.TcGlobals
open FSharp.Compiler.TypedTree

/// Evaluates a suspending operand before the operation that also takes an earlier byref, byref-like or pinned operand.
/// The address of a local, static, field or array element is taken again after the suspension. Any other such operand
/// becomes a local used after the suspension, which GetRuntimeAsyncNonPreservableUses returns.
val RewriteRuntimeAsyncByrefOperands: g: TcGlobals -> expr: Expr -> Expr
