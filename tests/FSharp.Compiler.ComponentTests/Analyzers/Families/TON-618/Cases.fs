module EventHorizonCases

open EventHorizon.Hole

type Galaxy = { Stars: int list }
type Star = { Mass: int }

module ``upstream sample over corpus types`` =
    let collapse (galaxy: Galaxy) = { Mass = List.sum galaxy.Stars }
    let otherCollapse = fun (galaxy: Galaxy) -> { Mass = List.length galaxy.Stars }
    let inline brightest (galaxy: Galaxy) = { Mass = List.max galaxy.Stars }

    let main argv =
        let result =
            { Stars = [1 .. 10] }
            |> hole
            |> fun star -> star.Mass
        printfn "RESULT: %d" result
        0

module ``unused referenced assembly members are replacement candidates`` =
    let needed: CandidateUniverse.Input -> CandidateUniverse.Output = hole

module ``unrelated parameter shapes are rejected`` =
    let needed: CandidateUniverse.Other -> System.IO.FileStream = hole

module ``ordinary generic values are not holes`` =
    let present: CandidateUniverse.Input -> CandidateUniverse.Output = CandidateUniverse.Api.convert
    let identity value = value
