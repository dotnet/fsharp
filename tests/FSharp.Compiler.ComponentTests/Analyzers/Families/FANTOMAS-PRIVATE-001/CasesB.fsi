module FANTOMAS_PRIVATE_001Signatures

module ``a private value beside a signature file is reported`` =

    val y: int

module ``a private function beside a signature file is reported`` =

    val y: int

module ``a binding that is not private is not reported`` =

    val y: int

module ``a private binding in a nested module is reported`` =

    module Inner =
        val z: int

    val y: int
