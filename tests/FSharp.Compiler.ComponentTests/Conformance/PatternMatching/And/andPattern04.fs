// #Conformance #PatternMatching #PatternMatchingGuards

open System

let x: Result<unit, exn> = Error (NullReferenceException())

match x with
| Error (_: exn & :? NullReferenceException) -> printn "NullRef"
| _ -> ()

match x with
| Error (_: exn & (:? NullReferenceException)) -> printn "NullRef"
| _ -> ()

match x with
| Error ((_: exn) & :? NullReferenceException) -> printn "NullRef"
| _ -> ()

match x with
| Error ((_: exn) & (:? NullReferenceException)) -> printn "NullRef"
| _ -> ()
