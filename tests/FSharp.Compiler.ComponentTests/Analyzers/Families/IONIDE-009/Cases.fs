module IONIDE_009Cases

module FSharp =
    module Compiler =
        module Syntax =
            type SynModuleDecl = Open of obj * obj
open FSharp.Compiler.Syntax

module ``partial active pattern with argument`` =
    let (|IsEvent|_|) (a:int) = if a % 2 = 0 then Some () else None

module ``partial active pattern without argument`` =

    let (|IsOneOrTwo|_|) = function | 1 -> Some() | 2 -> Some() | _ -> None

module ``partial active pattern that return function`` =

    let inline (|Delimited|_|) (str: 'a list) : 'a list -> ('a list * 'a list * int * int) option = fun _ -> None

module ``negative_ optimized partial active pattern`` =

    [<return: Struct>]
    let (|IsEvent|_|) (a:int) = if a % 2 = 0 then ValueSome () else ValueNone

module ``fix data from match clauses`` =

    let (|IsEvent|_|) (a:int) =
        let x y = ()
        match a with
        | even when even % 2 = 0 -> Some()
        | _ -> None

module ``fix data from match lambda`` =

    let (|IsOneOrTwo|_|) = function
        | 1 -> Some ()
        | 2 -> Some ()
        | 3 -> None
        | _ -> None

module ``fix data from binding with return type`` =

    let (|IsEvent|_|) (a:int) : unit option =
        let x y = ()
        match a with
        | even when even % 2 = 0 -> Some()
        | _ -> None

module ``fix data from binding with return type _ if then else`` =

    let (|EndsWithDualListApp|_|) _ : unit option =
        if not false then
            None
        else
            let mutable otherArgs = null

            let rec visit (args: int list) =
                match args with
                | [] -> None
                | _ -> None

            visit []

module ``fix data from recursive binding`` =



    let rec (|OpenL|_|) =
        function
        | SynModuleDecl.Open(target, range) :: OpenL(xs, ys) -> Some((target, range) :: xs, ys)
        | SynModuleDecl.Open(target, range) :: ys -> Some([ target, range ], ys)
        | _ -> None

module ``fix data for indented binding`` =

    module Foo =



        let rec (|OpenL|_|) =
            function
            | SynModuleDecl.Open(target, range) :: OpenL(xs, ys) -> Some((target, range) :: xs, ys)
            | SynModuleDecl.Open(target, range) :: ys -> Some([ target, range ], ys)
            | _ -> None
