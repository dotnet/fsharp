// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module internal FSharp.Compiler.PatternMatchCompilation

open FSharp.Compiler
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.InfoReader
open FSharp.Compiler.Syntax.PrettyNaming
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.Text
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeOps

/// What should the decision tree contain for any incomplete match?
type ActionOnFailure =
    | ThrowIncompleteMatchException
    | IgnoreWithWarning
    | Throw
    | Rethrow
    | FailFilter

/// Represents the typechecked, elaborated form of a pattern, prior to pattern-match compilation.
[<NoEquality; NoComparison>]
type Pattern =
    | TPat_const of Const * range
    | TPat_wild of range
    | TPat_as of Pattern * PatternValBinding * range
    | TPat_disjs of Pattern list * range
    | TPat_conjs of Pattern list * range
    | TPat_query of
        (Expr * TType list * ActivePatternReturnKind * (ValRef * TypeInst) option * int * ActivePatternInfo) *
        Pattern *
        range
    | TPat_unioncase of UnionCaseRef * TypeInst * Pattern list * range
    | TPat_exnconstr of TyconRef * Pattern list * range
    | TPat_tuple of TupInfo * Pattern list * TType list * range
    | TPat_array of Pattern list * TType * range
    | TPat_recd of TyconRef * TypeInst * Pattern list * range
    | TPat_null of range
    | TPat_isinst of TType * TType * Pattern option * range
    | TPat_error of range

    member Range: range

and PatternValBinding = PatternValBinding of Val * GeneralizedType

and MatchClause = MatchClause of Pattern * Expr option * DecisionTreeTarget * range

val ilFieldToTastConst: ILFieldInit -> Const

/// Rethrow an exception from a position that is not a real .NET exception handler, such as the handler
/// function a computation expression builder is given to simulate one. The IL 'rethrow' instruction is not
/// valid there, so the exception is rethrown through ExceptionDispatchInfo, which preserves its stack trace.
val mkThrowUsingEDICapture:
    infoReader: InfoReader ->
    tcVal: (ValRef -> ValUseFlag -> TTypes -> range -> Expr * TType) ->
    m: range ->
    resultTy: TType ->
    exnExpr: Expr ->
        Expr

/// Compile a pattern into a decision tree and a set of targets.
val internal CompilePattern:
    TcGlobals ->
    DisplayEnv ->
    Import.ImportMap ->
    (ValRef -> ValUseFlag -> TTypes -> range -> Expr * TType) ->
    InfoReader ->
    // counter numbering the 'activePatternResult' locals of the file being checked
    int ref ->
    // range of the expression we are matching on
    range ->
    // range to report "incomplete match" on
    range ->
    // warn on unused?
    bool ->
    ActionOnFailure ->
    Val * Typars * Expr option ->
        // input type-checked syntax of pattern matching
        MatchClause list ->
        // input type
        TType ->
        // result type
        TType ->
            DecisionTree * DecisionTreeTarget list * Bindings

/// Exception raised when a pattern match is incomplete.
/// Fields: isComputationExpression * (counterExample * isShownAsFieldPattern) option * range
exception internal MatchIncomplete of bool * (RichText * bool) option * range

/// Wrapper that adds a for-loop hint to an existing MatchIncomplete diagnostic.
exception internal MatchIncompleteForLoopHint of exn

exception internal RuleNeverMatched of range

exception internal EnumMatchIncomplete of bool * (RichText * bool) option * range
