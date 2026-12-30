module FSharp.Compiler.Service.Tests.StackGuardTests

open System.Threading
open Xunit

open FSharp.Compiler.DiagnosticsLogger

[<Fact>]
let ``StackGuard depth counts all guards active on the current thread`` () =
    let outer, inner = StackGuard "outer", StackGuard "inner"
    let jump (f: unit -> string) = inner.RunOnNewStack(f, "", "", 0)
    let nameAfterJump () = jump (fun () -> Thread.CurrentThread.Name)

    Assert.EndsWith("(depth 2)", outer.Guard(fun () -> inner.Guard(fun () -> nameAfterJump ())))
    Assert.EndsWith("(depth 0)", outer.Guard(fun () -> jump nameAfterJump))
