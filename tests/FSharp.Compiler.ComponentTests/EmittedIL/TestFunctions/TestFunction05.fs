// #NoMono #NoMT #CodeGen #EmittedIL


let TestFunction1() =
    printn "Hello";
    printn "World";
    3+4

let TestFunction5() =
    let x =
       let y = TestFunction1()
       printn "Hello";
       y + y
    x + x

