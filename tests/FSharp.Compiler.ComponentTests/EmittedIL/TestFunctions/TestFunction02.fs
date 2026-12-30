// #NoMono #NoMT #CodeGen #EmittedIL


let TestFunction1() =
    printn "Hello";
    printn "World";
    3+4

let TestFunction2() =
    let x = TestFunction1()
    printn "Hello";
    printn "World"

