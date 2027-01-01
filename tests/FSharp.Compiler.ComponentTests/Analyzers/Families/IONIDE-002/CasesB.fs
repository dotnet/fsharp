module IONIDE_002Signatures

module ``array in val sig should produce diagnostic`` =

    let a (b: int array) = ()
    let b: int array = Unchecked.defaultof<_>

module ``alt array in val sig should produce diagnostic`` =

    let a (b: int array) = ()
    let b: int array = Unchecked.defaultof<_>

module ``option in val sig should produce diagnostic`` =

    let a (b: int option) = ()
    let b: int option = Unchecked.defaultof<_>

module ``value option in val sig should produce diagnostic`` =

    let a (b: int voption) = ()
    let b: int voption = Unchecked.defaultof<_>

module ``reference cell in val sig should produce diagnostic`` =

    let a (b: int ref) = ()
    let b: int ref = Unchecked.defaultof<_>

module ``alt reference cell in val sig should produce diagnostic`` =

    let a (b: int ref) = ()
    let b: int ref = Unchecked.defaultof<_>

module ``postfix generics should not trigger diagnostic in sig file`` =

    let a (name: int array) = ()
    let b (name: int list) = ()
    let c (name: int seq) = ()
    let d (name: int option) = ()
    let e (name: int voption) = ()
    let f (name: int ref) = ()
