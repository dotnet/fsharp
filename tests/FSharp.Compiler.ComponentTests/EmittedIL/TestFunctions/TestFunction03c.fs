// #NoMono #NoMT #CodeGen #EmittedIL


let TestFunction1() =
    printn "Hello";
    printn "World";
    3+4

let TestFunction3c() =
    try
       let x = TestFunction1()
       failwith "hello"
    with Failure msg when msg = "hello" ->
       printn "World"

