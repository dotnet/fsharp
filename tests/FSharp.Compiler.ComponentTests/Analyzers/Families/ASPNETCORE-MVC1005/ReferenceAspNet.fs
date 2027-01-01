// The ASP.NET Core members that MVC1005 looks at.
namespace Microsoft.AspNetCore.Mvc

type MvcOptions() =
    member val EnableEndpointRouting = true with get, set

namespace Microsoft.Extensions.DependencyInjection

open System.Runtime.CompilerServices
open Microsoft.AspNetCore.Mvc

type IServiceCollection = interface end
type IMvcBuilder = interface end

[<AbstractClass; Sealed; Extension>]
type MvcServiceCollectionExtensions =
    [<Extension>]
    static member AddMvc(_: IServiceCollection) : IMvcBuilder = Unchecked.defaultof<_>

    [<Extension>]
    static member AddMvc(_: IServiceCollection, setupAction: System.Action<MvcOptions>) : IMvcBuilder =
        setupAction.Invoke(MvcOptions())
        Unchecked.defaultof<_>

namespace Microsoft.AspNetCore.Builder

open System.Runtime.CompilerServices

type IApplicationBuilder = interface end

[<AbstractClass; Sealed; Extension>]
type MvcApplicationBuilderExtensions =
    [<Extension>]
    static member UseMvc(app: IApplicationBuilder) = app

    [<Extension>]
    static member UseMvcWithDefaultRoute(app: IApplicationBuilder) = app
