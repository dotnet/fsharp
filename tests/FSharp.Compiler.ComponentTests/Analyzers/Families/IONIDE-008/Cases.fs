module IONIDE_008Cases

module ``value equals empty list`` =
    let a = [ 1; 2; 3 ]
    let b = a = []

module ``empty list equals value`` =
    let a = [ 1; 2; 3 ]
    let b = [] = a

module ``named ctor parameter does not trigger`` =

    type X(y:int list) = class end

    let x = X(y = [])
