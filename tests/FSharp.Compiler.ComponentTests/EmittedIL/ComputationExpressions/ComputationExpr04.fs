// #NoMono #NoMT #CodeGen #EmittedIL #ComputationExpressions
module Program
open Library

let res4 =
    eventually {
        try
            let x = (printn "hello"; "hello".Length)
            failwith "fail"
            return x
        with _ ->
            let x = (printn "hello"; "hello".Length)
            return x
    }
res4 |> Eventually.force
