// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal FSharp.Compiler.RuntimeAsyncAnalysis

open FSharp.Compiler.TcGlobals
open FSharp.Compiler.TypedTree

type RuntimeAsyncAnalyzer =
    new: g: TcGlobals -> RuntimeAsyncAnalyzer

    new: g: TcGlobals * getLambdaBody: (ValRef -> Expr option) -> RuntimeAsyncAnalyzer

    /// A marker or suspension, directly or through the inline and local values the expression references.
    member ContainsRuntimeAsyncCode: expr: Expr -> bool

    /// A suspension in the expression itself, or in the construction of a sequence recipe it contains.
    member ContainsSuspension: expr: Expr -> bool

/// The call must be inlined also with '--optimize-'. Only for values marked 'inline' or 'InlineIfLambda'.
val ShouldForceRuntimeAsyncInlining:
    analyzer: RuntimeAsyncAnalyzer ->
    runtimeAsyncContext: bool ->
    vref: ValRef ->
    inlineBody: Expr option ->
    args: Expr list ->
        bool

val ReduceRuntimeAsyncReturnedClosureApplications: g: TcGlobals -> analyzer: RuntimeAsyncAnalyzer -> expr: Expr -> Expr

val PreserveRuntimeAsyncCallSiteDebugPoint: g: TcGlobals -> m: FSharp.Compiler.Text.range -> expr: Expr -> Expr

val GetRuntimeAsyncNonPreservableUses: g: TcGlobals -> expr: Expr -> Val list

/// The FS3919 error for a value that GetRuntimeAsyncNonPreservableUses returns.
val RuntimeAsyncNonPreservableUseError: v: Val -> exn

/// Sets IsPinning on each pointer from a 'use p = fixed expr' binding and on its aliases. This runs after inlining,
/// so that a binding has the same rules in local code and in code inlined from another assembly.
val MarkRuntimeAsyncPinningVals: implFile: CheckedImplFile -> unit
