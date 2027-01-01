module IONIDE_012Cases

module ``du without any field values`` =

    type Foo =
        | Bar
        | Barry

module ``negative_ du is already struct`` =

    [<Struct>]
    type Foo =
        | Bar
        | Barry

module ``negative_ du is already struct (full StructAttribute name)`` =

    [<StructAttribute>]
    type Foo =
        | Bar
        | Barry

module ``du with a StructuredFormatDisplay attribute`` =

    [<StructuredFormatDisplay("{DisplayText}")>]
    type Foo =
        | Bar
        | Barry

        member this.DisplayText = ""

module ``du with only primitive field values`` =

    type Foo =
        | Bar of int
        | Barry of float
        | Bear of System.DateTime
        | B4 of string
        | B5 of System.TimeSpan
        | B6 of System.Guid
        | B7 of int16 
        | B8 of int64
        | B9 of uint
        | B10 of uint16
        | B11 of byte
        | B12 of sbyte
        | B13 of float32
        | B14 of decimal
        | B15 of char
        | B16 of bool

module ``negative_ du with tuple fields`` =

    type Foo =
        | Bar of int * int

module ``negative_ du with anonymous type`` =

    type ParsedCell =
        | Code of
            {| lang: string
               source: string
               outputs: string[] option |}
        | Markdown of source: string

module ``fix data for simple type`` =

    type Foo =
        | Bar of int
        | Barry

module ``fix data for indented type `` =

    module N =
        type Foo =
            | Bar of int
            | Barry

module ``fix data for recursive type`` =

    type X = int 

    and Foo =
        | Bar of int
        | Barry

module ``negative_ du field with function type`` =

    [<Struct>]
    type Foo =
        | Bar of (int -> int)
        | Barry

module ``negative_ int array`` =

    type SingleCaseDU = | One of int[]
    type TwoCaseDU = | Empty | Full of int[]

module ``negative_ generic types`` =

    type Validated<'valid, 'invalid> =
        | Valid of 'valid
        | Invalid of 'invalid
