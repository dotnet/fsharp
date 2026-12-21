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

    /// The value can reach itself through known lambda bodies. The body of the enclosing function is not known
    /// while it is being optimized, so a top-level value that reaches that function is also recursive.
    /// A local value is not, because its suspensions are legal only when it is inlined.
    member IsRecursive: enclosingFunction: Val option * vref: ValRef -> bool

val ShouldForceRuntimeAsyncInline:
    analyzer: RuntimeAsyncAnalyzer -> runtimeAsyncContext: bool -> vref: ValRef -> inlineBody: Expr option -> bool

val ShouldForceRuntimeAsyncApplication:
    analyzer: RuntimeAsyncAnalyzer ->
    runtimeAsyncContext: bool ->
    enclosingFunction: Val option ->
    vref: ValRef ->
    inlineBody: Expr option ->
    args: Expr list ->
        bool

val ReduceRuntimeAsyncReturnedClosureApplications: g: TcGlobals -> analyzer: RuntimeAsyncAnalyzer -> expr: Expr -> Expr

val PreserveRuntimeAsyncCallSiteDebugPoint: g: TcGlobals -> m: FSharp.Compiler.Text.range -> expr: Expr -> Expr

val GetRuntimeAsyncNonPreservableUses: g: TcGlobals -> expr: Expr -> Val list

val RestoreRuntimeAsyncPinning: expr: Expr -> unit
