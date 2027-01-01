module IONIDE_002Cases

module ``array should produce diagnostic`` =

    let a (b: int[]) = ()
    let b: int[] = Array.empty

module ``alt array should produce diagnostic`` =

    let a (b: array<int>) = ()
    let b: array<int> = Array.empty

module ``option should produce diagnostic`` =

    let a (b: option<int>) = ()
    let b: option<int> = None

module ``value option should produce diagnostic`` =

    let a (b: voption<int>) = ()
    let b: voption<int> = ValueNone

module ``reference cell should produce diagnostic`` =

    let a (b: ref<int>) = ()
    let b: ref<int> = ref 0

module ``alt reference cell should produce diagnostic`` =

    let a (b: Ref<int>) = ()
    let b: Ref<int> = ref 0

module ``nested generics should produce diagnostic`` =

    let a: array<list<int>> = Array.empty

module ``postfix generics should not trigger diagnostic`` =

    let a (name: int array) = ()
    let b (name: int list) = ()
    let c (name: int seq) = ()
    let d (name: int option) = ()
    let e (name: int voption) = ()
    let f (name: int ref) = ()
