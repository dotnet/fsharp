module IONIDE_002Signatures

module ``array in val sig should produce diagnostic`` =

    val a: b: int[] -> unit
    val b: int[]

module ``alt array in val sig should produce diagnostic`` =

    val a: b: array<int> -> unit
    val b: array<int>

module ``option in val sig should produce diagnostic`` =

    val a: b: option<int> -> unit
    val b: option<int>

module ``value option in val sig should produce diagnostic`` =

    val a: b: voption<int> -> unit
    val b: voption<int>

module ``reference cell in val sig should produce diagnostic`` =

    val a: b: ref<int> -> unit
    val b: ref<int>

module ``alt reference cell in val sig should produce diagnostic`` =

    val a: b: Ref<int> -> unit
    val b: Ref<int>

module ``postfix generics should not trigger diagnostic in sig file`` =

    val a: name: int array -> unit
    val b: name: int list -> unit
    val c: name: int seq -> unit
    val d: name: int option -> unit
    val e: name: int voption -> unit
    val f: name: int ref -> unit
