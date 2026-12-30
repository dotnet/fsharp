// #NoMono #NoMT #CodeGen #EmittedIL


let TestFunction1() =
    printn "Hello";
    printn "World";
    3+4

let TestFunction6() =
    let f() =
       let y = TestFunction1()
       printn "Hello";
       y + y
    f() + f()

