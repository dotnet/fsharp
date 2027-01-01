module QuotationLibrary.Library

let twice (x: int) = x * 2

let pair (x: 'T) = (x, x)

type LibRecord = { Value: int }

type CustomException() =
    inherit System.Exception()