module Module

type U =
    | A of [<X>] a: int * [<Y; Z(1)>] string
    | B of
        /// Doc
        [<X>]
        [<property: Y>]
        b: int *
        c: int
