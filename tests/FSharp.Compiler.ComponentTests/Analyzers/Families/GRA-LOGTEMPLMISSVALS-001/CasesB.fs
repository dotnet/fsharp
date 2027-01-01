module GRA_LOGTEMPLMISSVALS_001Cases
open Microsoft.Extensions.Logging

module ``Warnings for function template`` =


        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")
            let timeWasteString = "time waste"

            logger.LogWarning(id "Foo {Wasted}\n{Result}", timeWasteString)

module ``Warnings for missing in explicit array`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.LogInformation("Foo {one} {two}", [| box 1 |])

module ``Warnings for one missing`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, "xxx {one} yyy {two}", 23)

module ``Warnings for sprintf template`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")
            let timespan = System.TimeSpan()
            let timeWasteString = "time waste"

            logger.LogWarning(sprintf "Foo %dm %ds {Wasted}\n{Result}" (int timespan.TotalMinutes) timespan.Seconds, timeWasteString)

module ``Warnings for sprintf template2`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")
            let timeWasteString = "time waste"

            logger.LogWarning(sprintf "Foo {Wasted}\n{Result}", timeWasteString)

module ``negative No warnings for escaped parens`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, "xxx {{esc1}} {{{{esc2}}}} {{{{{{esc3}}}}}} yyy {two}", 2)

module ``negative No warnings for explicit array`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.LogInformation("Foo {one} {two}", [| box 1; box 2 |])

module ``negative No warnings for function template`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")
            let timespan = System.TimeSpan()
            let timeWasteString = "time waste"
            let result = "result"

            logger.LogWarning(id "Foo {Wasted}\n{Result}", timeWasteString, result)

module ``negative No warnings for interpolated`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, $"xxx {123}")

module ``negative No warnings for none expected`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, "xxx")

module ``negative No warnings for none missing`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, "xxx {one} yyy {two}", 23, 42)

module ``negative No warnings for obj values`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, "xxx {one}", obj())

module ``negative No warnings for sprintf template`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")
            let timespan = System.TimeSpan()
            let timeWasteString = "time waste"
            let result = "result"

            logger.LogWarning(sprintf "Foo %dm %ds {Wasted}\n{Result}" (int timespan.TotalMinutes) timespan.Seconds, timeWasteString, result)

module ``negative No warnings for sprintf template2`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")
            let timespan = System.TimeSpan()
            let timeWasteString = "time waste"
            let result = "result"

            logger.LogWarning(sprintf "Foo {Wasted}\n{Result}", timeWasteString, result)

module ``negative No warnings for unbalanced braces`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.LogDebug("Blah {xxx}} foo {yyy}", 23)

module ``negative No warnings for unusual template names`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, "xxx {o-ne} yyy {t_wo}", 23, 42)

module ``negative No warnings for unusual template names2`` =



        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")
            let someString = "someString"
            let someOtherString = "someOtherString"

            logger.LogDebug("Blah {s_thing:l} foo {s_other_thing:l}", someString, someOtherString)
