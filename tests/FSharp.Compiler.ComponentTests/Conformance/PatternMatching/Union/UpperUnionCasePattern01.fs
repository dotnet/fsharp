let a =
    match 1 with
    | US -> "US"
    | UK -> "UK"
    | U -> "U"

let b =
    match 2 with
    | Us -> "Us"
    | Uk -> "Uk"
    | U -> "u"

let c =
    match 1 with
    | USA -> "USA"
    | CAN -> "CAN"

let d =
    match 2 with
    | Usa -> "Usa"

try ()
with
| Exn -> ()

try ()
with
| Ex -> ()

type CustomerId = CustomerId of string

let customerId = CustomerId("123")

match customerId with
| CustomerId BBB -> ()

match 42 with | UpperCase -> ()

match 42 with UpperCase -> ()

type Record = { Name: string; Age: int }

match { Name = "Alice"; Age = 30 } with
| { Name = Al } -> printn "Alice"
| { Name = Bob } -> printn "Bob"
| { Name = P } -> printn "Pepe"

match { Name = "Alice"; Age = 30 } with
| { Name = Al } as Foo -> printn "Alice"
| { Name = Al } as Fo -> printn "Alice"
| { Name = Al } as F -> printn "Alice"

match customerId with
| CustomerId BBB as Foo -> ()
| CustomerId Aaa as Fo -> ()
| CustomerId CCC as F -> ()