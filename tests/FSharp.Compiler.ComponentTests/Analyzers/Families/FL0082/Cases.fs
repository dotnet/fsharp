namespace global

module PlainCases =
    let _moduleValue = 1
    let _moduleFunction value = value
    let moduleUses () = _moduleValue + _moduleFunction 1

    let locals (_parameter: int) =
        let _value = _parameter + 1
        let _localFunction value = value + _value
        let _unused = 0
        let __ = 2
        let ``_ escaped`` = 3
        let normal = _value + __
        let _tuple, normalValue = 4, 5
        let mutable _mutable = 0
        _mutable <- _value
        _localFunction _mutable + _tuple + normalValue + normal + ``_ escaped``

    let names () =
        let _named = 1
        nameof _named

    let escapedUnderscore () =
        let ``_`` = 1
        ``_``

    let shadow () =
        let _shadow = 0
        let inner _shadow = _shadow + 1
        inner 2

    let generated values = values |> List.map (function _ -> 1)

    type Customer(firstName: string) =
        member _._FirstName = firstName
        member this.Use() = this._FirstName

    let suppressed () =
        let _suppressed = 1
        // fsharplint:disable UsedUnderscorePrefixedElements
        #nowarn "FL0082"
        _suppressed
        #warnon "FL0082"
        // fsharplint:enable UsedUnderscorePrefixedElements

module _PrefixCases =
    let value = 1
    let functionValue value = value
    let useValues () = value + functionValue 1
