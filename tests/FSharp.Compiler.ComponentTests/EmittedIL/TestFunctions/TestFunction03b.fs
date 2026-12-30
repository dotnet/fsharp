// #NoMono #NoMT #CodeGen #EmittedIL


let TestFunction1() =
    printn "Hello";
    printn "World";
    3+4

let TestFunction3b() =
    try
       let x = TestFunction1()
       failwith "hello"
    with Failure _ ->
       printn "World"

