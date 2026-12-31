module rec Test

type Chicken =
    {Eggs : Egg list}
    static do printn "Chicken init"
    static let firstEggEver =
        printn "creating firstEggEver"
        {Mother = {Eggs = []}}

    static member FirstEgg = firstEggEver

type Egg =
    {Mother : Chicken}
    static do printn "Egg init"

type Omelette =
    {Egg : Egg}
    static do printn "Omelette init"



let o = {Egg = {Mother = {Eggs = [{Mother = {Eggs = [Chicken.FirstEgg]}}]}}}

printfn "%i" (o.Egg.Mother.Eggs |> List.length)


