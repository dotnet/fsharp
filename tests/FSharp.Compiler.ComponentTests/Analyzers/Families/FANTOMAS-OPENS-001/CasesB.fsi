module FANTOMAS_OPENS_001Signatures

module ``an unused open in a signature file is reported`` =

    open System

    val y: int

module ``an open a signature file uses is not reported`` =

    open System

    val y: Int32
