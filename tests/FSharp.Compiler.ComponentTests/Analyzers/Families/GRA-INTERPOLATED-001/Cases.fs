module GRA_INTERPOLATED_001Cases
open System

module ``Sample`` =


    ignore $"Hey {42}"
    ignore $"{4.} a {obj()} b {TimeSpan.Zero}"

module ``negative FormattableString`` =



    let a (b: FormattableString) = ()
    do 
        a $"foo {42} bar"

module ``negative Sample`` =



    ignore $"Hey %i{42}"
    ignore $"%f{4.} a %A{obj()} b %O{TimeSpan.Zero}"
    ignore $"%0.17f{43.2}"
    ignore $"%b{false}"
