# Runtime-async sample builders

The `async2` sample uses the compiler's [runtime-async intrinsics](../../../../docs/runtime-async.md). It is a test fixture, not a FSharp.Core API.

## `async2` ([Async2Builder.fs](Async2Builder.fs))

Produces cold, cancellable `Async2<'T>` computations. The cancellation token is threaded through the computation, checked between steps, and passed to cold sources such as `Async<'T>` and other `async2` computations. `and!` starts the right source before awaiting the left.
