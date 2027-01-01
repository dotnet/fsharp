module XmlDocSignatures

module ``a doc comment beside a signature file is reported`` =

    /// The answer.
    let y: int = 42

module ``an ordinary comment is not reported`` =

    // The answer.
    let y: int = 42

module ``a doc comment on a type is reported`` =

    /// Holds a number.
    type Holder =
        /// The number.
        | Number of int

    let y: Holder = Number 1

module ``a doc comment on a helper the signature does not declare is not reported`` =

    /// Doubles a number.
    let private double (x: int) : int = x * 2

    let y: int = double 21

module ``a doc comment is reported on the declaration the signature carries and not on the helper beside it`` =

    /// Doubles a number.
    let private double (x: int) : int = x * 2

    /// The answer.
    let y: int = double 21

module ``a doc comment on a local binding is not reported`` =

    let y: int =
        /// Half of it.
        let half: int = 21
        half * 2

module ``a doc comment on a type the signature does not declare is not reported`` =

    /// Holds a number.
    type private Holder =
        /// The number.
        | Number of int

    let y: int =
        match Number 1 with
        | Number n -> n

