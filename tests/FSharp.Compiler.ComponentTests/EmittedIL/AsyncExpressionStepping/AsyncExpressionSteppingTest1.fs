// #NoMono #NoMT #CodeGen #EmittedIL #Async
module AsyncExpressionSteppingTest1      // Regression test for FSHARP1.0:4058
module AsyncExpressionSteppingTest1 =

    let f1 () =
        async { printn "hello"
                printn "stuck in the middle"
                printn "goodbye"}

    let _ = f1() |> Async.RunSynchronously

