module FANTOMAS_PARENS_001Cases

module ``attribute argument parentheses are required`` =
    [<System.Obsolete ("legacy")>]
    let legacy () = ()

module ``parentheses around the body of a binding are reported`` =

    let x: int = (1 + 2)

module ``parentheses that hold an operand together are not reported`` =

    let x: int = (1 + 2) * 3

module ``parentheses around a parameter name are reported`` =

    let f (x) = x

module ``parentheses around an annotated parameter are not reported`` =

    let f (x: int) = x

module ``parentheses around the condition of an if are reported`` =

    let a: bool = true
    let b: int = if (a) then 1 else 2

module ``parentheses around an argument that is itself an application are not reported`` =

    let f (x: int) : int = x
    let y: int = f (f 1)

module ``parentheses around an argument that is a single name are reported`` =

    let f (x: int) : int = x
    let y: int = 1
    let z: int = f (y)

module ``parentheses a unary minus needs are not reported`` =

    let f (x: int) : int = x
    let z: int = -(f 1)

module ``parentheses around a negative literal argument are reported`` =

    let f (x: int) : int = x
    let y: int = f (-1)

module ``parentheses written against a union case are not reported`` =

    let x: int option = Some(1)

module ``parentheses written against a constructor are not reported`` =

    open System.Text

    let sb: StringBuilder = StringBuilder(64)

module ``parentheses written against a type application are not reported`` =

    open System.Collections.Generic

    let d: Dictionary<int, string> = Dictionary<int, string>(HashIdentity.Structural)

module ``parentheses set off from the name they apply to are reported`` =

    let x: int option = Some (1)

module ``parentheses written against a union case pattern are not reported`` =

    let f (x: int option) : int =
        match x with
        | None -> 0
        | Some(y) -> y

module ``parentheses around a body spanning several lines are reported`` =

    let a: bool = true

    let x: int =
        (if a then
            1
         else
            2)

module ``findings are reported in the order the file reads`` =

    let f (x) = x
    let y: int = (1 + 2)
