module WOOF_THROWING_DISPOSECases
open System

module ``negative AnonymousObjectSafe`` =


    let makeDisposableSafe () =
        { new IDisposable with
            member _.Dispose () = ()
        }

    let makeDisposableWithTryCatch () =
        { new IDisposable with
            member _.Dispose () =
                try
                    failwith "Error"
                with _ ->
                    ()
        }

    let makeDisposableWithCleanup () =
        let mutable resource = Some 42

        { new IDisposable with
            member _.Dispose () = resource <- None
        }

    let makeDisposableWithPrintfn () =
        { new IDisposable with
            member _.Dispose () = printfn "Disposing..."
        }

module ``negative DisposeBoolCorrect`` =



    type MyDisposableWithCorrectBoolPattern () =
        let mutable disposed = false
        let mutable managedResource = Some 42

        member private this.Dispose (disposing : bool) =
            if not disposed then
                if disposing then
                    // Dispose managed resources safely
                    managedResource <- None
                // Dispose unmanaged resources safely
                disposed <- true

        interface IDisposable with
            member this.Dispose () =
                this.Dispose (true)
                GC.SuppressFinalize (this)

    type MyDisposableWithBoolPatternTryCatch () =
        let mutable disposed = false

        member private this.Dispose (disposing : bool) =
            if not disposed then
                try
                    if disposing then
                        printfn "Disposing managed"
                with _ ->
                    () // Swallow

                disposed <- true

        interface IDisposable with
            member this.Dispose () =
                this.Dispose (true)
                GC.SuppressFinalize (this)

module ``negative EmptyDispose`` =



    type MyEmptyDisposable () =
        interface IDisposable with
            member this.Dispose () = ()

    type MyDisposableWithSimpleCleanup () =
        let mutable disposed = false

        interface IDisposable with
            member this.Dispose () = disposed <- true

    type MyDisposableWithGCSuppressFinalize () =
        let mutable disposed = false

        interface IDisposable with
            member this.Dispose () =
                disposed <- true
                GC.SuppressFinalize (this)

module ``negative NonDispose`` =



    type MyClassWithOtherMethods () =
        member this.SomeMethod () =
            raise (InvalidOperationException "This is fine")

        member this.AnotherMethod () = failwith "Also fine"

        interface IDisposable with
            member this.Dispose () = ()

    type MyClassWithoutDisposable () =
        member this.Dispose () =
            raise (InvalidOperationException "Not implementing IDisposable, so this is fine")

        member this.Cleanup () = failwith "Regular method can throw"

module ``negative SelectiveWithWildcard`` =



    type MyDisposableSelectiveThenWildcard () =
        interface IDisposable with
            member this.Dispose () =
                try
                    failwith "Error"
                with
                | :? InvalidOperationException -> ()
                | _ -> ()

    type MyDisposableBindingCatchAll () =
        interface IDisposable with
            member this.Dispose () =
                try
                    failwith "Error"
                with e ->
                    printfn "Swallowed: %s" e.Message

module ``negative Suppressed`` =



    type MySuppressedDisposable () =
        interface IDisposable with
            member this.Dispose () =
                #nowarn "WOOF-THROWING-DISPOSE"
                raise (InvalidOperationException "Intentionally throwing")
                #warnon "WOOF-THROWING-DISPOSE"

    type MySuppressedDisposableFailwith () =
        interface IDisposable with
            member this.Dispose () =
                #nowarn "WOOF-THROWING-DISPOSE"
                failwith "Intentionally failing"
                #warnon "WOOF-THROWING-DISPOSE"

    type MySuppressedDisposableInvalidOp () =
        interface IDisposable with
            member this.Dispose () =
                #nowarn "WOOF-THROWING-DISPOSE"
                invalidOp "Intentionally invalid"
                #warnon "WOOF-THROWING-DISPOSE"

    type MySuppressedDisposableSameLine () =
        interface IDisposable with
            member this.Dispose () =
                #nowarn "WOOF-THROWING-DISPOSE"
                raise (InvalidOperationException "Intentionally throwing")
                #warnon "WOOF-THROWING-DISPOSE"

module ``negative TryCatch`` =



    type MyDisposableWithTryCatch () =
        let mutable resource = Some 42

        interface IDisposable with
            member this.Dispose () =
                try
                    resource <- None
                with ex ->
                    // Log and swallow
                    printfn "Error disposing: %s" ex.Message

    type MyDisposableWithTryCatchInHelper () =
        let cleanup () =
            try
                // Some cleanup that might throw
                if true then
                    raise (InvalidOperationException "Error")
            with _ ->
                () // Swallow

        interface IDisposable with
            member this.Dispose () = cleanup ()

    type MyDisposableWithNestedTryCatch () =
        interface IDisposable with
            member this.Dispose () =
                try
                    try
                        printfn "Disposing"
                    with _ ->
                        () // Inner catch
                with _ ->
                    () // Outer catch

module ``positive AnonymousObject`` =



    let makeDisposable () =
        { new IDisposable with
            member _.Dispose () = failwith "This will not be caught"
        }

    let makeDisposableWithRaise () =
        { new IDisposable with
            member _.Dispose () =
                raise (InvalidOperationException "Cannot dispose")
        }

    let makeDisposableWithConditional () =
        let mutable disposed = false

        { new IDisposable with
            member _.Dispose () =
                if disposed then
                    failwith "Already disposed"

                disposed <- true
        }

    let makeDisposableWithFailwithf () =
        { new IDisposable with
            member _.Dispose () =
                failwithf "Dispose failed with code %d" 42
        }

    let makeMultiInterface () =
        { new IDisposable with
            member _.Dispose () = raise (NotImplementedException ())
        }

module ``positive DirectRaise`` =



    type MyDisposable () =
        interface IDisposable with
            member this.Dispose () =
                raise (InvalidOperationException "Cannot dispose")

    type MyDisposableWithField () =
        let mutable disposed = false

        interface IDisposable with
            member this.Dispose () =
                if disposed then
                    raise (ObjectDisposedException "Already disposed")

                disposed <- true

    type MyDisposableRaiseWithoutException () =
        interface IDisposable with
            member this.Dispose () = raise (Failure "error")

module ``positive DisposeBool`` =



    type MyDisposableWithBoolPattern () =
        let mutable disposed = false

        member private this.Dispose (disposing : bool) =
            if not disposed then
                if disposing then
                    raise (InvalidOperationException "Cannot dispose managed resources")

                disposed <- true

        interface IDisposable with
            member this.Dispose () =
                this.Dispose (true)
                GC.SuppressFinalize (this)

    type MyDisposableWithBoolPatternUnmanagedThrow () =
        let mutable disposed = false

        member private this.Dispose (disposing : bool) =
            if not disposed then
                if not disposing then
                    raise (InvalidOperationException "Cannot dispose unmanaged resources")

                disposed <- true

        interface IDisposable with
            member this.Dispose () =
                this.Dispose (true)
                GC.SuppressFinalize (this)

module ``positive ExplicitInterface`` =



    type MyExplicitDisposable () =
        interface IDisposable with
            member this.Dispose () =
                raise (NotImplementedException "Dispose not yet implemented")

    type MyExplicitDisposableWithLogic () =
        let mutable resource = Some 42

        interface IDisposable with
            member this.Dispose () =
                match resource with
                | Some _ ->
                    resource <- None
                    failwith "Failed to release resource"
                | None -> ()

module ``positive Failwith`` =



    type MyDisposableFailwith () =
        interface IDisposable with
            member this.Dispose () = failwith "Dispose failed"

    type MyDisposableFailwithf () =
        interface IDisposable with
            member this.Dispose () =
                failwithf "Dispose failed with code %d" 42

    type MyDisposableConditionalFailwith () =
        let mutable canDispose = false

        interface IDisposable with
            member this.Dispose () =
                if not canDispose then
                    failwith "Cannot dispose yet"

module ``positive InvalidOp`` =



    type MyDisposableInvalidOp () =
        interface IDisposable with
            member this.Dispose () =
                invalidOp "Invalid operation during dispose"

    type MyDisposableInvalidArg () =
        interface IDisposable with
            member this.Dispose () =
                invalidArg "param" "Invalid argument during dispose"

    type MyDisposableNullArg () =
        interface IDisposable with
            member this.Dispose () = nullArg "param"

module ``positive Reraise`` =



    type MyDisposableReraise () =
        interface IDisposable with
            member this.Dispose () =
                try
                    failwith "Error"
                with _ ->
                    reraise ()

module ``positive SelectiveCatch`` =



    type MyDisposableSelectiveCatch () =
        interface IDisposable with
            member this.Dispose () =
                try
                    failwith "Error"
                with :? InvalidOperationException ->
                    ()

    type MyDisposableWhenGuard () =
        interface IDisposable with
            member this.Dispose () =
                try
                    failwith "Error"
                with e when e.Message = "specific" ->
                    ()
