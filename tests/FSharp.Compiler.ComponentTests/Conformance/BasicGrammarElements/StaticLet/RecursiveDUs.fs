module rec Test


[<RequireQualifiedAccess>]
type DuA =
    | A1
    | B of DuB
    | C of DuC

    static do printn "DuA init"
    static let allVals =
        printn "DuA allVals access"
        seq {yield DuA.A1.ToString();yield! DuB.AllValues; yield! DuC.AllValues}
    static member AllValues = allVals

[<RequireQualifiedAccess>]
type DuB =
    | B1
    | A of DuA
    | C of DuC

    static do printn "DuB init"
    static let allVals =
        printn "DuB allVals access"
        seq {yield DuB.B1.ToString();yield! DuA.AllValues; yield! DuC.AllValues}
    static member AllValues = allVals

[<RequireQualifiedAccess>]
type DuC =
    | C1
    | A of DuA
    | B of DuB

    static do printn "DuC init"
    static let allVals =
        printn "DuC allVals access"
        seq {yield DuC.C1.ToString();yield! DuA.AllValues; yield! DuB.AllValues}
    static member AllValues = allVals


let all = Seq.concat [ DuA.AllValues; DuB.AllValues; DuC.AllValues] |> Seq.truncate 999 |> List.ofSeq

printfn "total = %i" (all |> List.length)
printfn "uniq = %i" (all |> List.distinct |> List.length)