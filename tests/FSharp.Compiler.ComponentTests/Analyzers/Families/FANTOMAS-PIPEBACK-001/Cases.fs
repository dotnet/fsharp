module PipeBackCases

let single = id <| 1
let pair = (+) <|| (1, 2)
let triple = (fun a b c -> a + b + c) <||| (1, 2, 3)
let prefix = (<|) id 1
let prefixPair = (<||) (+) (1, 2)
let prefixTriple = (<|||) (fun a b c -> a + b + c) (1, 2, 3)
let compiled = op_PipeLeft id 1
let compiledPair = op_PipeLeft2 (+) (1, 2)
let compiledTriple = op_PipeLeft3 (fun a b c -> a + b + c) (1, 2, 3)
let bare: (int -> int) -> int -> int = (<|)
let named = nameof (<|)
let namedCompiled = nameof op_PipeLeft
let qualified = Microsoft.FSharp.Core.Operators.(<|) id 1
let qualifiedCompiled = Microsoft.FSharp.Core.Operators.op_PipeLeft id 1
let forward = 1 |> id
let text = "<| <|| <||| op_PipeLeft"
// id <| 1
let quoted = <@ id <| 1 @>
let rawQuoted = <@@ (+) <|| (1, 2) @@>

module Shadow =
    let (<|) _ x = x
    let op_PipeLeft2 _ x = x
    let actual = id <| 1
    let compiled = op_PipeLeft2 (+) (1, 2)
    let nameof _ = 1
    let ordinaryNameof = nameof (<|)

#nowarn "FANTOMAS-PIPEBACK-001"
let suppressed = id <| 1
#warnon "FANTOMAS-PIPEBACK-001"

let legacy option = Option.get option
