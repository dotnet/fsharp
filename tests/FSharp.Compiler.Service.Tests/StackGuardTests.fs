module FSharp.Compiler.Service.Tests.StackGuardTests

open System.Threading
open Xunit

open FSharp.Compiler.DiagnosticsLogger

[<Fact>]
let ``StackGuard depth restarts on a new stack and is restored after it`` () =
    let guard = StackGuard "test"
    let jump (f: unit -> string) = guard.RunOnNewStack(f, "", "", 0)
    let nameAfterJump () = jump (fun () -> Thread.CurrentThread.Name)

    guard.EnterGuard()
    guard.EnterGuard()
    Assert.EndsWith("(depth 0)", jump nameAfterJump)
    Assert.Throws<exn>(fun () -> jump (fun () -> failwith "") |> ignore) |> ignore
    Assert.EndsWith("(depth 2)", nameAfterJump ())
