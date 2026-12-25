module FSharp.Compiler.Service.Tests.ImplicitLoadsTests

open System
open System.Threading
open System.Threading.Tasks

open Xunit

open FSharp.Compiler.CompilerImports

let private timeout = TimeSpan.FromSeconds 30.

/// (#20966) Each load owns its name before either asks for the other's; waiting on both would deadlock.
[<Fact>]
let ``Implicit loads that request each other's names across flows do not deadlock`` () =
    let loads = ImplicitLoads()
    use bothOwned = new Barrier(2)

    let flow name other =
        Task.Run(fun () ->
            loads.LoadOnce(
                name,
                fun () ->
                    if not (bothOwned.SignalAndWait timeout) then
                        failwith "the other load did not start"

                    loads.LoadOnce(other, ignore)
            ))

    let flows = [| flow "A" "B"; flow "B" "A" |]
    Assert.True(Task.WaitAll(flows, timeout), "the implicit loads deadlocked")

/// (#20966) A layered diamond has 2^32 paths from its top; each name must be explored once.
[<Fact>]
let ``Implicit load cycle check visits shared dependencies once`` () =
    let dependencies =
        ResizeArray
            [ for layer in 0..31 do
                  for dependent in [ "a"; "b" ] do
                      for dependency in [ "a"; "b" ] -> struct ($"{dependent}{layer}", $"{dependency}{layer + 1}") ]

    let check target =
        let task = Task.Run(fun () -> ImplicitLoads.DependsOn(dependencies, target, "a0"))

        if not (task.Wait timeout) then
            // Modifying the list stops every enumeration of it, so a runaway traversal ends instead of outliving the test.
            dependencies.Clear()
            task.ContinueWith(ignore<Task<bool>>).Wait timeout |> ignore
            Assert.Fail "the cycle check did not finish"

        task.Result

    Assert.False(check "absent")
    Assert.True(check "b32")
