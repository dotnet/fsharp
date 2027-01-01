// Stubs of the logger factory and console logging, which the cases use to get an ILogger.
namespace Microsoft.Extensions.Logging

open System

type LoggingBuilder() =
    member this.AddConsole() = this

type LoggerFactory() =
    static member Create(configure: Action<LoggingBuilder>) =
        configure.Invoke(LoggingBuilder())
        new LoggerFactory()
    member _.CreateLogger(_: string) : ILogger = Unchecked.defaultof<ILogger>
    interface IDisposable with
        member _.Dispose() = ()