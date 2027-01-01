module FANTOMAS_PRIVATE_001Signatures

module ``a private value beside a signature file is reported`` =

    let private x = 1
    let y: int = 2

module ``a private function beside a signature file is reported`` =

    let private f (a: int) : int = a
    let y: int = f 2

module ``a binding that is not private is not reported`` =

    let x: int = 1
    let y: int = x

module ``a private binding in a nested module is reported`` =

    module Inner =
        let private x = 1
        let z: int = x

    let y: int = Inner.z
