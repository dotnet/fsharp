module WOOF_TCS_ASYNCCases
open System.Threading.Tasks
open System

module ``negative ConstantCondition`` =

    let createTcsConstTrueCondition () =
        let tcs =
            TaskCompletionSource<int> (
                if true then
                    TaskCreationOptions.RunContinuationsAsynchronously
                else
                    TaskCreationOptions.None
            )

        tcs.SetResult 42
        tcs.Task

    let createTcsConstFalseCondition () =
        let tcs =
            TaskCompletionSource<int> (
                if false then
                    TaskCreationOptions.None
                else
                    TaskCreationOptions.RunContinuationsAsynchronously
            )

        tcs.SetResult 42
        tcs.Task

module ``negative EnclosingPathCondition`` =



    // Inside the else branch of `if b`, `b` is known to be false, so the inner
    // `if b then None else RunContinuationsAsynchronously` always yields the flag. The enclosing path
    // condition must be propagated, otherwise the inner branch looks locally feasible and warns.
    let createTcs (b : bool) =
        if b then
            let tcs =
                TaskCompletionSource<int> (TaskCreationOptions.RunContinuationsAsynchronously)

            tcs.SetResult 1
            tcs.Task
        else
            let tcs =
                TaskCompletionSource<int> (
                    if b then
                        TaskCreationOptions.None
                    else
                        TaskCreationOptions.RunContinuationsAsynchronously
                )

            tcs.SetResult 2
            tcs.Task

module ``negative FlagViaExpression`` =



    let createTcsFlagOrOpaqueVariable (extra : TaskCreationOptions) =
        let tcs =
            TaskCompletionSource<int> (extra ||| TaskCreationOptions.RunContinuationsAsynchronously)

        tcs.SetResult 42
        tcs.Task

    let createTcsFlagInBothBranches (cond : bool) =
        let tcs =
            TaskCompletionSource<int> (
                if cond then
                    TaskCreationOptions.RunContinuationsAsynchronously
                else
                    TaskCreationOptions.RunContinuationsAsynchronously
                    ||| TaskCreationOptions.DenyChildAttach
            )

        tcs.SetResult 42
        tcs.Task

module ``negative LetBoundConstantGuard`` =



    // `b` is a local immutable bound to a constant, so the else branch is unreachable and the flag is
    // always set. Treating the binding as a free variable would report a spurious warning.
    let createTcs () =
        let b = true

        let tcs =
            TaskCompletionSource<int> (
                if b then
                    TaskCreationOptions.RunContinuationsAsynchronously
                else
                    TaskCreationOptions.None
            )

        tcs.SetResult 42
        tcs.Task

module ``negative MatchGuard`` =



    // The `when value` guard makes `value` true in this target, so the options always carry the flag.
    // The guard lives in the compiled DecisionTree, separate from the target, so `value` must not be
    // analysed as a free variable there.
    let createTcs (x : bool option) =
        match x with
        | Some value when value ->
            TaskCompletionSource<int> (
                if value then
                    TaskCreationOptions.RunContinuationsAsynchronously
                else
                    TaskCreationOptions.None
            )
        | _ -> TaskCompletionSource<int> TaskCreationOptions.RunContinuationsAsynchronously

module ``negative MutableGuard`` =



    // A mutable read's value is unknown, not "both outcomes reachable": we must not enumerate it as a
    // free variable, or this always-true guard yields a spurious warning.
    let createTcs () =
        let mutable b = true

        let tcs =
            TaskCompletionSource<int> (
                if b then
                    TaskCreationOptions.RunContinuationsAsynchronously
                else
                    TaskCreationOptions.None
            )

        tcs.SetResult 42
        tcs.Task

module ``negative NonTaskCompletionSource`` =




    let createRegularTask () = Task.Run (fun () -> 42)

    let createTaskFromResult () = Task.FromResult "hello"

    let createTaskCompletedTask () = Task.CompletedTask

    type MyTaskCompletionSource<'T> () =
        member _.SetResult (_value : 'T) = ()
        member _.Task = Task.FromResult Unchecked.defaultof<'T>

    let createCustomTcs () =
        let tcs = MyTaskCompletionSource<int> ()
        tcs.SetResult 42
        tcs.Task

module ``negative OpaqueCoupledGuard`` =




    // The site is reachable only when `b` is true: the opaque disjunct `not (ReferenceEquals (x, x))` is
    // always false. So the options always carry the flag. Treating the opaque atom as independently
    // satisfiable would wrongly admit the `b = false` branch and warn.
    let createTcs (b : bool) (x : obj) =
        if b || not (Object.ReferenceEquals (x, x)) then
            let tcs =
                TaskCompletionSource<int> (
                    if b then
                        TaskCreationOptions.RunContinuationsAsynchronously
                    else
                        TaskCreationOptions.None
                )

            tcs.SetResult 42
            tcs.Task
        else
            Task.FromResult 0

module ``negative OpaqueDependsOnFree`` =



    // `id b` is opaque to the analyzer but equals `b`, so at runtime the options always carry the flag.
    // Modelling the opaque guard as independent of `b` would admit impossible `(id b, b)` combinations
    // and warn; a free-dependent opaque guard must yield no definite conclusion.
    let createTcs (b : bool) =
        let tcs =
            TaskCompletionSource<int> (
                if id b then
                    (if b then
                         TaskCreationOptions.RunContinuationsAsynchronously
                     else
                         TaskCreationOptions.None)
                else
                    (if b then
                         TaskCreationOptions.None
                     else
                         TaskCreationOptions.RunContinuationsAsynchronously)
            )

        tcs.SetResult 42
        tcs.Task

module ``negative OpaqueGuard`` =




    // The guard is opaque (not a genuine boolean variable), so we cannot show the else branch is
    // reachable. Enumerating both outcomes would turn this uncertainty into a spurious warning.
    let createTcsOpaqueGuard (x : obj) =
        let tcs =
            TaskCompletionSource<int> (
                if Object.ReferenceEquals (x, x) then
                    TaskCreationOptions.RunContinuationsAsynchronously
                else
                    TaskCreationOptions.None
            )

        tcs.SetResult 42
        tcs.Task

module ``negative Quotation`` =



    // A quotation only builds a code-as-data `Expr`; it does not construct a TaskCompletionSource, so
    // the constructor syntax inside it must not be flagged.
    let quoted () = <@ TaskCompletionSource<int> () @>

module ``negative UnreachableFlagless`` =



    let createTcsTautologicalCondition (b : bool) =
        let tcs =
            TaskCompletionSource<int> (
                if b || not b then
                    TaskCreationOptions.RunContinuationsAsynchronously
                else
                    TaskCreationOptions.None
            )

        tcs.SetResult 42
        tcs.Task

    let createTcsCorrelatedNesting (b : bool) =
        let tcs =
            TaskCompletionSource<int> (
                if b then TaskCreationOptions.RunContinuationsAsynchronously
                else if b then TaskCreationOptions.None
                else TaskCreationOptions.RunContinuationsAsynchronously
            )

        tcs.SetResult 42
        tcs.Task

module ``negative UserDefinedOperator`` =



    let (|||) (_a : int) (_b : int) =
        TaskCreationOptions.RunContinuationsAsynchronously

    let createTcsUserDefinedOr () =
        let tcs = TaskCompletionSource<int> (0 ||| 0)
        tcs.SetResult 42
        tcs.Task

module ``negative WhileGuard`` =



    // Inside the loop body the guard `b` is necessarily true, so the options always carry the flag.
    let createTcs (b : bool) =
        while b do
            let tcs =
                TaskCompletionSource<int> (
                    if b then
                        TaskCreationOptions.RunContinuationsAsynchronously
                    else
                        TaskCreationOptions.None
                )

            tcs.SetResult 42

        Task.FromResult 0

module ``negative WithRunContinuationsAsynchronously`` =



    let createTcsCorrect () =
        let tcs =
            TaskCompletionSource<int> (TaskCreationOptions.RunContinuationsAsynchronously)

        tcs.SetResult 42
        tcs.Task

    let createTcsWithStateAndOptions () =
        let tcs =
            TaskCompletionSource<string> ("state", TaskCreationOptions.RunContinuationsAsynchronously)

        tcs.SetResult "hello"
        tcs.Task

    let createTcsWithVar () =
        // we don't attempt to look into the contents of variables
        let options = TaskCreationOptions.None

        let tcs = TaskCompletionSource<int> options
        tcs.SetResult 1
        tcs.Task

module ``positive DeepLetChain`` =



    // Each alias reads its predecessor twice, so the guard formula is a DAG that is linear to build
    // but would take 2^40 to traverse if walked as a tree. Memoized construction *and* traversal
    // keep this instant; the flag is still conditional on `p`, so this is a genuine warning.
    let createTcs (p : bool) =
        let b0 = p
        let b1 = b0 && b0
        let b2 = b1 && b1
        let b3 = b2 && b2
        let b4 = b3 && b3
        let b5 = b4 && b4
        let b6 = b5 && b5
        let b7 = b6 && b6
        let b8 = b7 && b7
        let b9 = b8 && b8
        let b10 = b9 && b9
        let b11 = b10 && b10
        let b12 = b11 && b11
        let b13 = b12 && b12
        let b14 = b13 && b13
        let b15 = b14 && b14
        let b16 = b15 && b15
        let b17 = b16 && b16
        let b18 = b17 && b17
        let b19 = b18 && b18
        let b20 = b19 && b19
        let b21 = b20 && b20
        let b22 = b21 && b21
        let b23 = b22 && b22
        let b24 = b23 && b23
        let b25 = b24 && b24
        let b26 = b25 && b25
        let b27 = b26 && b26
        let b28 = b27 && b27
        let b29 = b28 && b28
        let b30 = b29 && b29
        let b31 = b30 && b30
        let b32 = b31 && b31
        let b33 = b32 && b32
        let b34 = b33 && b33
        let b35 = b34 && b34
        let b36 = b35 && b35
        let b37 = b36 && b36
        let b38 = b37 && b37
        let b39 = b38 && b38
        let b40 = b39 && b39

        let tcs =
            TaskCompletionSource<int> (
                if b40 then
                    TaskCreationOptions.RunContinuationsAsynchronously
                else
                    TaskCreationOptions.None
            )

        tcs.SetResult 42
        tcs.Task

module ``positive DeeplyNestedConstant`` =



    // The options are the compile-time constant `None`, so the eleven enclosing guards are irrelevant to
    // the flag. The violation is definite and must still be reported even though the guards exceed the
    // atom cap.
    let createTcs
        (a : bool)
        (b : bool)
        (c : bool)
        (d : bool)
        (e : bool)
        (f : bool)
        (g : bool)
        (h : bool)
        (i : bool)
        (j : bool)
        (k : bool)
        =
        if a && b && c && d && e && f && g && h && i && j && k then
            let tcs = TaskCompletionSource<int> TaskCreationOptions.None
            tcs.SetResult 42
            tcs.Task
        else
            Task.FromResult 0

module ``positive DefaultOptions`` =



    // `Unchecked.defaultof<TaskCreationOptions>` is the zero value: it lacks the flag, a definite violation.
    let createTcs () =
        let tcs = TaskCompletionSource<int> (Unchecked.defaultof<TaskCreationOptions>)
        tcs.SetResult 42
        tcs.Task

module ``positive EnclosingStillWarns`` =



    // Propagating the enclosing path condition (`b` is true here) must not suppress a genuine warning
    // driven by an *independent* free variable: `c` can still be false, so the flag is genuinely absent
    // on a reachable path.
    let createTcs (b : bool) (c : bool) =
        if b then
            let tcs =
                TaskCompletionSource<int> (
                    if c then
                        TaskCreationOptions.RunContinuationsAsynchronously
                    else
                        TaskCreationOptions.None
                )

            tcs.SetResult 1
            tcs.Task
        else
            Task.FromResult 0

module ``positive InfeasibleBranch`` =



    let createTcsContradictoryCondition (b : bool) =
        let tcs =
            TaskCompletionSource<int> (
                if b && not b then
                    TaskCreationOptions.RunContinuationsAsynchronously
                else
                    TaskCreationOptions.None
            )

        tcs.SetResult 42
        tcs.Task

module ``positive LetBoundFalseGuard`` =



    // `b` is always false, so the options are always `None`: a genuine, definite violation. Tracking the
    // binding must not lose this warning.
    let createTcs () =
        let b = false

        let tcs =
            TaskCompletionSource<int> (
                if b then
                    TaskCreationOptions.RunContinuationsAsynchronously
                else
                    TaskCreationOptions.None
            )

        tcs.SetResult 42
        tcs.Task

module ``positive NoOptions`` =



    let createTcsNoArgs () =
        let tcs = TaskCompletionSource<int> ()
        tcs.SetResult 42
        tcs.Task

    let createTcsWithState () =
        let tcs = TaskCompletionSource<string> "state"
        tcs.SetResult "hello"
        tcs.Task

    let createTcsMultiple () =
        let tcs1 = TaskCompletionSource<int> ()
        let tcs2 = TaskCompletionSource<string> ()
        tcs1.SetResult 1
        tcs2.SetResult "world"
        (tcs1.Task, tcs2.Task)

module ``positive PotentiallyAbsent`` =



    let createTcsXorCancelsFlag (cond : bool) =
        let tcs =
            TaskCompletionSource<int> (
                (if cond then
                     TaskCreationOptions.RunContinuationsAsynchronously
                 else
                     TaskCreationOptions.None)
                ^^^ TaskCreationOptions.RunContinuationsAsynchronously
            )

        tcs.SetResult 42
        tcs.Task

    let createTcsBranchWithoutFlag (cond : bool) =
        let tcs =
            TaskCompletionSource<int> (
                if cond then
                    TaskCreationOptions.RunContinuationsAsynchronously
                else
                    TaskCreationOptions.None
            )

        tcs.SetResult 42
        tcs.Task

module ``positive Suppressed`` =



    let createTcsSuppressed () =
        #nowarn "WOOF-TCS-ASYNC"
        let tcs = TaskCompletionSource<int> ()
        #warnon "WOOF-TCS-ASYNC"
        tcs.SetResult 42
        tcs.Task

    let createTcsNotSuppressed () =
        let tcs = TaskCompletionSource<int> ()
        tcs.SetResult 99
        tcs.Task

module ``positive TextualMentionOnly`` =



    let createTcsWithCommentMention () =
        let tcs =
            TaskCompletionSource<int> (
                TaskCreationOptions.DenyChildAttach // TODO: switch to RunContinuationsAsynchronously
                ||| TaskCreationOptions.PreferFairness
            )

        tcs.SetResult 42
        tcs.Task

    let createTcsWithDeadBranch () =
        let tcs =
            TaskCompletionSource<int> (
                if false then
                    TaskCreationOptions.RunContinuationsAsynchronously
                else
                    TaskCreationOptions.None
            )

        tcs.SetResult 42
        tcs.Task

    let createTcsWithBitwiseAnd () =
        let tcs =
            TaskCompletionSource<int> (
                TaskCreationOptions.RunContinuationsAsynchronously
                &&& TaskCreationOptions.DenyChildAttach
            )

        tcs.SetResult 42
        tcs.Task

module ``positive WrongOptions`` =



    let createTcsWithNone () =
        let tcs = TaskCompletionSource<int> TaskCreationOptions.None
        tcs.SetResult 42
        tcs.Task

    let createTcsWithDenyChildAttach () =
        let tcs = TaskCompletionSource<string> TaskCreationOptions.DenyChildAttach
        tcs.SetResult "hello"
        tcs.Task

    let createTcsWithMultipleWrongOptions () =
        let tcs =
            TaskCompletionSource<int> (TaskCreationOptions.DenyChildAttach ||| TaskCreationOptions.PreferFairness)

        tcs.SetResult 1
        tcs.Task
