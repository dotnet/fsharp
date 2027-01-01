namespace EventHorizon

module Hole =
    [<CompiledName("hole")>]
    let inline hole<'a> = failwith<'a> "TODO_IMPLEMENT"

namespace CandidateUniverse

type Input = Input of int
type Output = Output of int
type Other = Other of int

type HiddenAttribute() =
    inherit System.Attribute()
    member val IsHidden = false with get, set

module Api =
    let convert (Input value) = Output value
    let another (_: Input) = Output 2
    let wrong (_: Other) = Output 3
    [<Hidden(IsHidden = true)>]
    let hidden (_: Input) = Output 4
    let constrained<'T when 'T: comparison> (_: 'T) = Output 5

module private Internal =
    let notPublic (_: Input) = Output 6

type Overloads =
    static member Convert(_: int) = ""
    static member Convert(_: Input) = Output 7
