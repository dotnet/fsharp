module FL0092Cases

module ``Should produce error for shadowed variable`` =

    let foo = 0

    module Foo =
        let foo = 1

module ``Should produce error for shadowed variable, inside function`` =

    let bar () =
        let foo = 0
        let foo = 1
        foo

module ``Should produce error for shadowed variable (function argument)`` =

    let foo = 0
    let bar foo = foo + 1

module ``Should produce error for shadowed variable (function argument, inside function)`` =

    let baz () =
        let foo = 0
        let bar foo = foo + 1
        ()

module ``Should produce error for shadowed variable (function argument, nested)`` =

    let baz foo =
        let bar foo = foo + 1
        ()

module ``Should produce error for shadowed variable (function argument, tuple)`` =

    let foo = 0
    let bar (foo, baz) = foo + baz

module ``Should produce error for shadowed variable (lambda function argument)`` =

    let foo = 0
    (fun foo -> foo + 1) 0 |> ignore

module ``Should produce error for shadowed variable inside lambda function`` =

    (fun foo ->
        let foo = foo + 1
        foo) 0 |> ignore

module ``Should produce error for shadowed variable (match pattern)`` =

    let foo = 0
    match 1 with
    | foo -> foo

module ``Should produce error for shadowed variable (as match pattern)`` =

    let foo = 0
    match (1, 2) with
    | (x, y) as foo -> foo

module ``Should produce error for shadowed variable inside match pattern`` =

    match 1 with
    | foo -> 
        let foo = foo + 1
        foo

module ``Should produce error for shadowed variable inside type definition`` =

    type Foo(foo) =
        let foo = foo + 1
        
        member this.Bar = foo

module ``Should produce error for shadowed variable inside member definition`` =

    type Foo() =
        member this.Bar(foo) = 
            let foo = foo + 1
            foo

module ``Should not produce error when variable with same name exists in another module`` =

    module Foo =
        let foo = 0
    let foo = 1

module ``Should not produce error when parameter with same name exists in another function`` =

    let foo target =
        target

    let bar target =
        target + 1

module ``Should not produce error in lambda function when parameter with same name exists in another function`` =

    let foo lines =
        let bar line = 
            line

        lines
        |> List.map (fun line -> line)

module ``Should not produce error when variable name starts with underscore`` =

    let _foo = 0

    module Foo =
        let _foo = 1

module ``Should not produce error for bindings in match patterns that are not shadowing`` =

    type Expression = Wildcard
    type Pattern = Variable of string
    type Hint = HintExpr of Expression | HintPat of Pattern
    type SyntaxHintNode = Wildcard | Variable
    type Node = HintNode of Hint * int * Node list | EndOfHint of unit
    let node = EndOfHint()
    let getKey (_: Hint) = SyntaxHintNode.Wildcard

    match node with
    | HintNode(expr, depth, rest) ->
        match (getKey expr, expr) with
        | (SyntaxHintNode.Wildcard as key), HintExpr(Expression.Wildcard)
        | (SyntaxHintNode.Variable as key), HintPat(Pattern.Variable(_)) -> Some(key, expr, depth, rest)
        | _ -> None
    | EndOfHint(_) -> None

module ``Should not produce error for vars used as args to active patterns`` =

    type Ident = { idText: string }
    type Expression = Identifier of Ident list * int
    module ExpressionUtilities =
        let (|Identifier|_|) (Identifier(names, position)) = Some(names, position)
    let expressions: Expression list = []

    let private (|RaiseWithTooManyArgs|_|) identifier maxArgs = function
        | ExpressionUtilities.Identifier([ ident ], _)::arguments 
            when List.length arguments > maxArgs && ident.idText = identifier ->
            Some()
        | _ -> None

    let checkRaiseWithTooManyArgs (raiseType:string) (count:int) =
        match expressions with
        | RaiseWithTooManyArgs raiseType count -> Array.empty
        | _ -> Array.empty

