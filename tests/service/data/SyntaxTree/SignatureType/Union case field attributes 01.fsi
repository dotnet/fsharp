module Module

type U =
    | A of [<X>] a: int * [<Y>] string

exception E of [<X>] a: int
