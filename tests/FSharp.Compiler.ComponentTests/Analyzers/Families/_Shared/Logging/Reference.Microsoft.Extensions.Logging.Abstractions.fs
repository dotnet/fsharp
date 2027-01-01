// Stubs of Microsoft.Extensions.Logging.Abstractions for target frameworks whose shared framework lacks it (.NET 11 has it).
namespace Microsoft.Extensions.Logging

open System
open System.Runtime.CompilerServices

type LogLevel =
    | Information = 2

type ILogger = interface end

[<AbstractClass; Sealed; Extension>]
type LoggerExtensions =
    [<Extension>]
    static member Log(_: ILogger, _: LogLevel, _: string, [<ParamArray>] args: obj array) = ()
    [<Extension>]
    static member LogCritical(_: ILogger, _: string, [<ParamArray>] args: obj array) = ()
    [<Extension>]
    static member LogDebug(_: ILogger, _: string, [<ParamArray>] args: obj array) = ()
    [<Extension>]
    static member LogError(_: ILogger, _: string, [<ParamArray>] args: obj array) = ()
    [<Extension>]
    static member LogInformation(_: ILogger, _: string, [<ParamArray>] args: obj array) = ()
    [<Extension>]
    static member LogTrace(_: ILogger, _: string, [<ParamArray>] args: obj array) = ()
    [<Extension>]
    static member LogWarning(_: ILogger, _: string, [<ParamArray>] args: obj array) = ()