module IONIDE_001Cases

module ``single record field`` =

    type R = { A: int }
    let a = { A = 1 }
    let updated = { a with A = 2 }

module ``multiple record field`` =

    type R = { A: int; B:int; C:int }
    let a = { A = 1; B = 2; C = 3 }
    let updated = { a with A = 2; B = 4; C = 5 }

module ``multiple record field, neg`` =

    type R = { A: int; B:int; C:int }
    let a = { A = 1; B = 2; C = 3 }
    let updated = { a with A = 2; B = 4 }
