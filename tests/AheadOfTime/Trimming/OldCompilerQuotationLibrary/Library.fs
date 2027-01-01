module OldCompilerQuotationLibrary.Library

[<Struct; DefaultAugmentation(false)>]
type StructNoHelpers =
    | StructNoHelpersA of a: int
    | StructNoHelpersB

[<DefaultAugmentation(false)>]
type NoHelpers =
    | NoHelpersA of int
    | NoHelpersB
