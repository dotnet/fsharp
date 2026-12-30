// #NoMono #NoMT #CodeGen #EmittedIL


let TestFunction1() =
    printn "Hello";
    printn "World";
    3+4

let TestFunction3() =
    try
       let x = TestFunction1()
       printn "Hello";
    with _ ->
       printn "World"

