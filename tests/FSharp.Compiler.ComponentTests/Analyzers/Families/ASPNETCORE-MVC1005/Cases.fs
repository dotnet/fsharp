module Cases

open Microsoft.AspNetCore.Builder
open Microsoft.Extensions.DependencyInjection

type Startup() =
    member _.ConfigureServices(services: IServiceCollection) = services.AddMvc() |> ignore
    member _.Configure(app: IApplicationBuilder) = app.UseMvc() |> ignore

type DevelopmentStartup() =
    member _.ConfigureDevelopmentServices(services: IServiceCollection) = services.AddMvc() |> ignore
    member _.ConfigureDevelopment(app: IApplicationBuilder) = app |> MvcApplicationBuilderExtensions.UseMvcWithDefaultRoute |> ignore

type StartupWithoutEndpointRouting() =
    member _.ConfigureServices(services: IServiceCollection) =
        services.AddMvc(fun options -> options.EnableEndpointRouting <- false) |> ignore

    member _.Configure(app: IApplicationBuilder) = app.UseMvc() |> ignore

type StartupThatEnablesEndpointRoutingFirst() =
    member _.ConfigureServices(services: IServiceCollection) =
        services.AddMvc(fun options ->
            options.EnableEndpointRouting <- true
            options.EnableEndpointRouting <- false)
        |> ignore

    member _.Configure(app: IApplicationBuilder) = app.UseMvc() |> ignore

type StartupWithoutServices() =
    member _.Configure(app: IApplicationBuilder) = app.UseMvc() |> ignore

type NotAStartup() =
    member _.ConfigureServices(services: IServiceCollection) = services.AddMvc() |> ignore
    member private _.Configure(app: IApplicationBuilder) = app.UseMvc() |> ignore
    member _.Run(app: IApplicationBuilder) = app.UseMvc() |> ignore

type LowercaseStartup() =
    member _.configureServices(services: IServiceCollection) = services.AddMvc() |> ignore
    member _.configure(app: IApplicationBuilder) = app.UseMvc() |> ignore

type StartupWithUnusableServicesMethod() =
    member _.ConfigureServices(services: IServiceCollection) = services.AddMvc() |> ignore

    member _.ConfigureUnusedServices(services: IServiceCollection, _: int) =
        services.AddMvc(fun options -> options.EnableEndpointRouting <- false) |> ignore

    member _.Configure(app: IApplicationBuilder) = app.UseMvc() |> ignore
