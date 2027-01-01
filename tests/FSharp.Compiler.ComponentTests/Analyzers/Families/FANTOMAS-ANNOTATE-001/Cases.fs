module FANTOMAS_ANNOTATE_001Cases
open System

module ``a value with no type is reported`` =
    let x = 1

module ``an annotated value is not reported`` =

    let x: int = 1

module ``a missing return type is reported`` =

    let f (a: int) = a

module ``an unannotated parameter is reported`` =

    let f a : int = a

module ``a fully annotated function is not reported`` =

    let f (a: int) : int = a

module ``a unit parameter is not asked to carry a type`` =

    let f () : int = 1

module ``every unannotated parameter is reported`` =

    let f a b : int = a + b

module ``a local binding is reported`` =

    let f (a: int) : int =
        let doubled = a * 2
        doubled

module ``a tuple pattern is passed over`` =

    let a, b = 1, 2

module ``a tuple parameter annotated element by element is not reported`` =

    let f (a: int, b: string) : string = b

module ``a tuple parameter annotated as a whole is not reported`` =

    let f ((a, b): int * string) : string = b

module ``a tuple parameter with one element unannotated is reported`` =

    let f (a: int, b) : int = a

module ``a struct tuple parameter annotated element by element is not reported`` =

    let f (struct (a: int, b: string)) : string = b

module ``a test binding is not reported`` =



    type TestAttribute() =
        inherit Attribute()

    [<Test>]
    let someTest () =
        let x = 1
        ignore x

module ``a binding beside a test is still reported`` =



    type TestAttribute() =
        inherit Attribute()

    [<Test>]
    let someTest () =
        let x = 1
        ignore x

    let helper a : int = a

module ``a member is not reported`` =

    type Holder(value: int) =
        member _.Value = value
