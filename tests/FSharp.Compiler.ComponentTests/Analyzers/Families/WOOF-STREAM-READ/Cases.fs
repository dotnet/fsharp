module WOOF_STREAM_READCases
open System.IO
open System.Threading.Tasks

module ``negative CheckedRead`` =

    let readWithAssignment (stream : Stream) =
        let buffer = Array.zeroCreate 1024
        let bytesRead = stream.Read (buffer, 0, buffer.Length)

        if bytesRead < buffer.Length then
            printfn "Only read %d bytes" bytesRead

        buffer

    let readWithSpanAssignment (stream : Stream) =
        let buffer = Array.zeroCreate 1024
        let bytesRead = stream.Read (System.Span buffer)
        printfn "Read %d bytes" bytesRead
        buffer

    let readAndReturnCount (stream : Stream) =
        let buffer = Array.zeroCreate 1024
        stream.Read (buffer, 0, buffer.Length)

    let readInCondition (stream : Stream) =
        let buffer = Array.zeroCreate 1024

        if stream.Read (buffer, 0, buffer.Length) > 0 then
            Some buffer
        else
            None

    let readInMatch (stream : Stream) =
        let buffer = Array.zeroCreate 1024

        match stream.Read (buffer, 0, buffer.Length) with
        | 0 -> None
        | bytesRead -> Some (buffer, bytesRead)

    let readInPipeline (stream : Stream) =
        let buffer = Array.zeroCreate 1024

        stream.Read (buffer, 0, buffer.Length)
        |> fun count -> printfn "Read %d bytes" count

module ``negative CheckedReadAsync`` =




    let readWithAssignmentAsync (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            let! bytesRead = stream.ReadAsync (buffer, 0, buffer.Length)

            if bytesRead < buffer.Length then
                printfn "Only read %d bytes" bytesRead

            return buffer
        }

    let readWithMemoryAssignmentAsync (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            let! bytesRead = stream.ReadAsync (System.Memory buffer)
            printfn "Read %d bytes" bytesRead
            return buffer
        }

    let readAsyncAndReturnCount (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            return! stream.ReadAsync (buffer, 0, buffer.Length)
        }

    let readAsyncInCondition (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            let! bytesRead = stream.ReadAsync (buffer, 0, buffer.Length)
            if bytesRead > 0 then return Some buffer else return None
        }

    let readAsyncInMatch (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            let! bytesRead = stream.ReadAsync (buffer, 0, buffer.Length)

            match bytesRead with
            | 0 -> return None
            | count -> return Some (buffer, count)
        }

module ``negative OtherMethods`` =



    let readByte (stream : Stream) =
        // ReadByte returns -1 or the byte value, different semantics
        let b = stream.ReadByte ()
        b

    let readExactly (stream : Stream) =
        // ReadExactly is different from Read - it throws if fewer bytes are available
        let buffer = Array.zeroCreate 1024
        stream.ReadExactly (buffer, 0, buffer.Length)
        buffer

    let write (stream : Stream) =
        // Write methods are not the concern of this analyzer
        let buffer = [| 1uy ; 2uy ; 3uy |]
        stream.Write (buffer, 0, buffer.Length)

    let writeAsync (stream : Stream) =
        task {
            let buffer = [| 1uy ; 2uy ; 3uy |]
            do! stream.WriteAsync (buffer, 0, buffer.Length)
        }

module ``negative Suppressed`` =



    let readSuppressed (stream : Stream) =
        let buffer = Array.zeroCreate 1024
        #nowarn "WOOF-STREAM-READ"
        stream.Read (buffer, 0, buffer.Length) |> ignore
        #warnon "WOOF-STREAM-READ"
        buffer

    let readAsyncSuppressed (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            #nowarn "WOOF-STREAM-READ"
            let! _ = stream.ReadAsync (buffer, 0, buffer.Length)
            #warnon "WOOF-STREAM-READ"
            return buffer
        }

    let readInlineSuppressed (stream : Stream) =
        let buffer = Array.zeroCreate 1024
        #nowarn "WOOF-STREAM-READ"
        stream.Read (buffer, 0, buffer.Length) |> ignore
        #warnon "WOOF-STREAM-READ"
        buffer

module ``positive PipedRead`` =



    let readPiped (stream : Stream) =
        let buffer = Array.zeroCreate 1024
        stream.Read (buffer, 0, buffer.Length) |> ignore
        buffer

    let readMultipleTimes (stream : Stream) =
        let buffer = Array.zeroCreate 1024
        stream.Read (buffer, 0, 512) |> ignore
        stream.Read (buffer, 512, 512) |> ignore
        buffer

module ``positive UncheckedRead`` =



    let readPipedToIgnore (stream : Stream) =
        let buffer = Array.zeroCreate 1024
        stream.Read (buffer, 0, buffer.Length) |> ignore
        buffer

    let readWithSpanPipedToIgnore (stream : Stream) =
        let buffer = Array.zeroCreate 1024
        stream.Read (System.Span buffer) |> ignore
        buffer

    let readAssignedToUnderscore (stream : Stream) =
        let buffer = Array.zeroCreate 1024
        let _ = stream.Read (buffer, 0, buffer.Length)
        buffer

    let readWithIgnoreFunction (stream : Stream) =
        let buffer = Array.zeroCreate 1024
        ignore (stream.Read (buffer, 0, buffer.Length))
        buffer

    let readWithSpanAndIgnoreFunction (stream : Stream) =
        let buffer = Array.zeroCreate 1024
        ignore (stream.Read (System.Span buffer))
        buffer

module ``positive UncheckedReadAsync`` =




    let readAsyncPipedToIgnore (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            stream.ReadAsync (buffer, 0, buffer.Length) |> ignore
            return buffer
        }

    let readAsyncWithMemoryPipedToIgnore (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            stream.ReadAsync (System.Memory buffer) |> ignore
            return buffer
        }

    let readAsyncAssignedToUnderscore (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            let! _ = stream.ReadAsync (buffer, 0, buffer.Length)
            return buffer
        }

    let readAsyncWithMemoryAssignedToUnderscore (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            let! _ = stream.ReadAsync (System.Memory buffer)
            return buffer
        }

    let multipleIgnoredReadAsync (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            let! _ = stream.ReadAsync (buffer, 0, 512)
            let! _ = stream.ReadAsync (buffer, 512, 512)
            return buffer
        }

    let readAsyncWithIgnoreFunction (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            ignore (stream.ReadAsync (buffer, 0, buffer.Length))
            return buffer
        }

    let readAsyncWithMemoryAndIgnoreFunction (stream : Stream) =
        task {
            let buffer = Array.zeroCreate 1024
            ignore (stream.ReadAsync (System.Memory buffer))
            return buffer
        }
