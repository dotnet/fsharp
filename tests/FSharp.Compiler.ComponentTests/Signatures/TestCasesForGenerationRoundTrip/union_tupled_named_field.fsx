module M

type DU =
    | Case1 of x : (int * int) * y: int
    | Case2 of x: int * int * y: int
    | Case3 of z: (int * int)
    | Case4 of s: struct (int * int) * t: int

exception E of x: (int * int) * y: int
