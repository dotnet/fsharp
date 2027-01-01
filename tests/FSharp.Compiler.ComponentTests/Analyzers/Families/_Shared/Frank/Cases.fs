namespace Microsoft.AspNetCore.Http

type HttpContext() = class end
type HttpMethods =
    static member Post = "POST"

namespace Frank.Builder

open Microsoft.AspNetCore.Http
open System.Threading.Tasks

type Handler = HttpContext -> Task<unit>

type NegotiateBuilder() =
    member _.Yield(_: unit) = ()
    member _.Run(_: unit): Handler = fun _ -> Task.FromResult()
    [<CustomOperation("accepts")>]
    member _.Accepts(_: unit, _: string, _: Handler) = ()

type ResourceBuilder() =
    member _.Yield(_: unit) = ()
    member _.Run(_: unit) = ()
    [<CustomOperation("get")>]
    member _.Get(_: unit, _: Handler) = ()
    [<CustomOperation("post")>]
    member _.Post(_: unit, _: Handler) = ()
    [<CustomOperation("put")>]
    member _.Put(_: unit, _: Handler) = ()
    [<CustomOperation("delete")>]
    member _.Delete(_: unit, _: Handler) = ()
    [<CustomOperation("patch")>]
    member _.Patch(_: unit, _: Handler) = ()
    [<CustomOperation("head")>]
    member _.Head(_: unit, _: Handler) = ()
    [<CustomOperation("options")>]
    member _.Options(_: unit, _: Handler) = ()
    [<CustomOperation("connect")>]
    member _.Connect(_: unit, _: Handler) = ()
    [<CustomOperation("trace")>]
    member _.Trace(_: unit, _: Handler) = ()
    [<CustomOperation("datastar")>]
    member _.Datastar(_: unit, _: Handler) = ()
    [<CustomOperation("datastar")>]
    member _.Datastar(_: unit, _: string, _: Handler) = ()
    [<CustomOperation("rel")>]
    member _.Rel(_: unit, _: string) = ()
    [<CustomOperation("hrefVar")>]
    member _.HrefVar(_: unit, _: string, _: string) = ()

[<AutoOpen>]
module Builders =
    let resource (_: string) = ResourceBuilder()
    let negotiate = NegotiateBuilder()

namespace Frank.Datastar
type Marker = class end

namespace Frank.JsonHome
type Marker = class end
