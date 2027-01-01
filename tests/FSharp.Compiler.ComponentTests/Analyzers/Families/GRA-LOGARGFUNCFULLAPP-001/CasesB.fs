module GRA_LOGARGFUNCFULLAPP_001Cases
open Microsoft.Extensions.Logging

module ``Warnings for partially applied 2`` =


        let f a b c = $"here is f with {a + b + c}"

        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, "should show: {0}", 22 |> f 11)

module ``Warnings for partially applied 3`` =



        let f a b c = $"here is f with {a + b + c}"

        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.LogCritical("should show: {0}", f 11)

module ``Warnings for partially applied 4`` =



        let f a b c = $"here is f with {a + b + c}"

        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.LogDebug("should show: {0}", f 11)

module ``Warnings for partially applied 5`` =



        let f a b c = $"here is f with {a + b + c}"

        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.LogError("should show: {0}", f 11 22)

module ``Warnings for partially applied 6`` =



        let f a b c = $"here is f with {a + b + c}"

        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.LogInformation("should show: {0}", f 11 22)

module ``Warnings for partially applied 7`` =



        let f a b c = $"here is f with {a + b + c}"

        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.LogTrace("should show: {0}", f 11 22)

module ``Warnings for partially applied 8`` =



        let f a b c = $"here is f with {a + b + c}"

        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.LogWarning("should show: {0}", f 11 22)

module ``Warnings for partially applied`` =



        let f a b c = $"here is f with {a + b + c}"

        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, "should show: {0}", f 11 22)

module ``negative No warnings for fully applied 2`` =



        let f a b c = $"here is f with {a + b + c}"

        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, "should show: {0}", 1 + 2)

module ``negative No warnings for fully applied 3`` =



        let f a b c = $"here is f with {a + b + c}"

        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, "should show: {0}", (11, 22, 33) |||> f)

module ``negative No warnings for fully applied`` =



        let f a b c = $"here is f with {a + b + c}"

        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, "should show: {0}", f 11 22 33)

module ``negative No warnings for simple values`` =



        let someString = "abc"

        let testlog () =
            use factory = LoggerFactory.Create(fun b -> b.AddConsole() |> ignore)
            let logger: ILogger = factory.CreateLogger("Program")

            logger.Log(LogLevel.Information, "should show: {0} {1}", someString, "bla")
