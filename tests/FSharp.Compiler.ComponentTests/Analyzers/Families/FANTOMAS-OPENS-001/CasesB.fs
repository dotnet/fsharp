module FANTOMAS_OPENS_001Signatures

module ``an unused open in a signature file is reported`` =

    let y: int = 42

module ``an open a signature file uses is not reported`` =

    let y: System.Int32 = 42
