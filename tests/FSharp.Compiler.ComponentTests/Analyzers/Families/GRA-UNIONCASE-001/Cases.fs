module GRA_UNIONCASE_001Cases

module ``Option`` =

    type MyU =
        | Case1
        | None
        | Case3

module ``Recursive`` =

    type MyU1 =
        | Case1
        | None
        | Case3

    and MyU2 =
        | Case1
        | Some
        | Case3

module ``negative ReqFullyQualified`` =

    [<RequireQualifiedAccess>]
    type MyU =
        | Case1
        | None
        | Case3

module ``negative ReqFullyQualified2`` =

    [<FSharp.Core.RequireQualifiedAccess>]
    type MyU = | Choice7Of7
