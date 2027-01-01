module XmlDocSignatures

module ``a doc comment beside a signature file is reported`` =

    /// The answer.
    val y: int

module ``an ordinary comment is not reported`` =

    val y: int

module ``a doc comment on a type is reported`` =

    /// Holds a number.
    type Holder =
        /// The number.
        | Number of int

    val y: Holder

module ``a doc comment on a helper the signature does not declare is not reported`` =

    val y: int

module ``a doc comment is reported on the declaration the signature carries and not on the helper beside it`` =

    val y: int

module ``a doc comment on a local binding is not reported`` =

    val y: int

module ``a doc comment on a type the signature does not declare is not reported`` =

    val y: int

