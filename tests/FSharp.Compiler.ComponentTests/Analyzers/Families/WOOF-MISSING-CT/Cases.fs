module WOOF_MISSING_CTCases
open System.Collections.Generic
open System.Threading
open System.Threading.Tasks
open System.Net.Http

module ``negative DifferentOverload`` =

    // Overloads whose CancellationToken variant takes structurally different parameters
    // (or returns a different type) are not the "same method plus a token".
    type Service () =
        // Array element types differ: int[] vs string[]
        member _.FetchAsync (_ids : int[]) : Task<int> = Task.FromResult 0

        member _.FetchAsync (_names : string[], _ct : CancellationToken) : Task<int> = Task.FromResult 0

        // Generic arguments differ: List<int> vs List<string>
        member _.ProcessAsync (_items : List<int>) : Task = Task.FromResult 0 :> Task

        member _.ProcessAsync (_items : List<string>, _ct : CancellationToken) : Task = Task.FromResult 0 :> Task

        // Return types differ: Task<int> vs Task<string>
        member _.LoadAsync () : Task<int> = Task.FromResult 0

        member _.LoadAsync (_ct : CancellationToken) : Task<string> = Task.FromResult ""

    let consume (service : Service) =
        task {
            let! _ = service.FetchAsync [| 1 ; 2 |]
            do! service.ProcessAsync (List<int> ())
            let! _ = service.LoadAsync ()
            return ()
        }

module ``negative GenericPositionMismatch`` =




    // The overload's type parameters appear in swapped positions. Under explicit type
    // arguments this is not a drop-in replacement, so the analyzer's binder-position
    // mapping deliberately treats these as different signatures.
    type SwappedService () =
        member _.PairAsync<'A, 'B> (_x : 'A, _y : 'B) : Task = Task.FromResult 0 :> Task

        member _.PairAsync<'C, 'D> (_x : 'D, _y : 'C, _ct : CancellationToken) : Task = Task.FromResult 0 :> Task

    let consumeSwapped (service : SwappedService) =
        task {
            do! service.PairAsync (1, "a")
            return ()
        }

module ``negative NoOverload`` =



    // Custom type with Task-returning method but no CancellationToken overload
    type MyService () =
        member _.DoWorkAsync () : Task<int> = Task.FromResult (42)

    let useCustomService () =
        let service = MyService ()
        service.DoWorkAsync ()

module ``negative NonTaskMethods`` =

    open System

    let syncMethod () =
        let str = "hello"
        str.ToUpper ()

    let returnsInt () =
        let result = 42
        result + 1

module ``negative WithToken`` =





    let delayWithToken (ct : CancellationToken) = Task.Delay (1000, ct)

    let fetchWithToken (ct : CancellationToken) =
        let client = new HttpClient ()
        client.GetAsync ("https://example.com", ct)

module ``positive ArrayOverload`` =





    // Overloads with structurally identical parameters (including array element types
    // and generic arguments) plus a CancellationToken must still be suggested.
    type ArrayService () =
        member _.FetchAsync (_ids : int[]) : Task<int> = Task.FromResult 0

        member _.FetchAsync (_ids : int[], _ct : CancellationToken) : Task<int> = Task.FromResult 0

        member _.ProcessAsync (_items : List<int>) : Task = Task.FromResult 0 :> Task

        member _.ProcessAsync (_items : List<int>, _ct : CancellationToken) : Task = Task.FromResult 0 :> Task

    let consumeArrays (service : ArrayService) =
        task {
            let! _ = service.FetchAsync [| 1 ; 2 |]
            do! service.ProcessAsync (List<int> ())
            return ()
        }

module ``positive GenericOverload`` =




    // The CancellationToken overload names its type parameter differently; binder names are
    // not part of the method's type, so it is still a drop-in replacement.
    type GenericService () =
        member _.RunAsync<'T> (x : 'T) : Task<'T> = Task.FromResult x

        member _.RunAsync<'U> (x : 'U, _ct : CancellationToken) : Task<'U> = Task.FromResult x

    let consumeGeneric (service : GenericService) =
        task {
            let! _ = service.RunAsync 5
            return ()
        }

module ``positive HttpClient`` =



    let fetchWithoutToken () =
        let client = new HttpClient ()
        client.GetAsync ("https://example.com")

module ``positive MultipleCalls`` =




    let multipleAsyncCalls () =
        task {
            let! _ = Task.Delay (100)
            let client = new HttpClient ()
            let! response = client.GetAsync ("https://example.com")
            return response
        }

module ``positive StreamRead`` =

    open System.IO

    let readStreamWithoutToken (stream : Stream) =
        let buffer = Array.zeroCreate<byte> 1024
        stream.ReadAsync (buffer, 0, buffer.Length)

module ``positive TaskDelay`` =



    let delayWithoutToken () = Task.Delay (1000)
