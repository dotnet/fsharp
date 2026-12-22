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

    /// A suspension outside every marker body and recipe, directly or through the inline and local values
    /// the expression references.
    member ContainsExposedSuspension: expr: Expr -> bool

[<RequireQualifiedAccess; Struct>]
type RuntimeAsyncInlining =
    /// Inlined also with '--optimize-', because its suspensions are legal only in the caller.
    | Forced
    /// Not inlined, because the result would decide whether a suspension is legal.
    | Prevented
    | Ordinary

val DecideRuntimeAsyncInlining:
    g: TcGlobals ->
    analyzer: RuntimeAsyncAnalyzer ->
    runtimeAsyncContext: bool ->
    callee: Expr ->
    inlineBody: Expr option ->
    args: Expr list ->
        RuntimeAsyncInlining

val ReduceRuntimeAsyncReturnedClosureApplications: g: TcGlobals -> analyzer: RuntimeAsyncAnalyzer -> expr: Expr -> Expr

val PreserveRuntimeAsyncCallSiteDebugPoint: g: TcGlobals -> m: FSharp.Compiler.Text.range -> expr: Expr -> Expr

val GetRuntimeAsyncNonPreservableUses: g: TcGlobals -> expr: Expr -> Val list

val RestoreRuntimeAsyncPinning: expr: Expr -> unit
