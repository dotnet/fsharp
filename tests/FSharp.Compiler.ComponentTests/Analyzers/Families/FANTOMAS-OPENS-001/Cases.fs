module FANTOMAS_OPENS_001Cases

module ``an open nothing uses is reported`` =

    open System

    let y: int = 42

module ``an open something uses is not reported`` =

    open System

    let y: int = Int32.MaxValue

module ``only the unused one of two opens is reported`` =

    open System
    open System.Collections.Generic

    let y: int = Dictionary<string, int>().Count

module ``an open used only from a nested module is not reported`` =

    open System.Collections.Generic

    module Inner =
        let y: int = Dictionary<string, int>().Count

module ``the reported range covers the module identifier alone`` =

    open System

    let y: int = 42

module ``an open used only through a union case is not reported`` =

    module A =
        type U =
            | One
            | Two

    open A

    let x = One
