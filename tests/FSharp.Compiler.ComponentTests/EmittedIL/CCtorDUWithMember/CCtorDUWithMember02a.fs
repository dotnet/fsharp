// #NoMono #NoMT #CodeGen #EmittedIL #Unions
module CCtorDUWithMember02a
printn "hello1"

module M =
    printn "hello2"
    let mutable x = ("1".Length)

let y = (printn "hello3"; M.x)
