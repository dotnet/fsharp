module FL0083Cases

module UnneededRecKeywordShouldNotProduceError =
    let someParam = true
    let rec Foo () =
        if someParam then
            Foo()
        else
            ()

module UnneededRecKeywordShouldProduceError1 =
    let rec Foo someParam =
        ()

module UnneededRecKeywordShouldProduceError2 =
    let rec Foo someParam =
        ()

    let Bar () =
        let Foo () =
            ()

        Foo()
        ()

module MutualRecursion =
    let rec even n = n = 0 || odd (n - 1)
    and odd n = n <> 0 && even (n - 1)

module NonRecursiveBinding =
    let f x = x
