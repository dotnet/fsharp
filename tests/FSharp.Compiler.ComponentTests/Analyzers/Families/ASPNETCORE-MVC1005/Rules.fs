// Copyright (c) .NET Foundation and Contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from dotnet/aspnetcore b5afc478ce8ec1cbd659d37222a6463978380b38, src/Analyzers/Analyzers/src/UseMvcAnalyzer.cs,
// StartupFacts.cs and OptionsFacts.cs. Startup classes only; the original also analyzes the entry point.
module UseMvcAnalyzer

open System.Text.RegularExpressions
open FSharp.Analyzers

let private declaredBy fullName (symbol: IFSharpMemberOrFunctionOrValue) =
    (symbol.DeclaringEntity |> Option.bind _.TryFullName) = Some fullName

let private startupMethods (entity: IFSharpImplementationFileDeclarationEntity) pattern parameters =
    [
        for declaration in entity.Declarations do
            match declaration with
            | :? IFSharpImplementationFileDeclarationMemberOrFunctionOrValue as memberDeclaration when
                Regex.IsMatch(memberDeclaration.Value.CompiledName, pattern, RegexOptions.IgnoreCase)
                && memberDeclaration.Value.Accessibility.IsPublic
                && (memberDeclaration.Value.CurriedParameterGroups
                    |> List.concat
                    |> List.map (fun parameter -> Types.fullName parameter.Type)
                    |> parameters)
                ->
                memberDeclaration.Value.DeclaringEntity, memberDeclaration.Value.CompiledName, memberDeclaration
            | _ -> ()
    ]

let private calls (declaration: IFSharpImplementationFileDeclarationMemberOrFunctionOrValue) =
    Typed.descendantsOfType<IFSharpExprCall> declaration |> Seq.toList

let private endpointRoutingDisabled declarations =
    declarations
    |> List.collect calls
    |> List.tryPick (fun call ->
        match call.Args with
        | [ (:? IFSharpExprConst as value) ] when
            call.Member.CompiledName = "set_EnableEndpointRouting"
            && declaredBy "Microsoft.AspNetCore.Mvc.MvcOptions" call.Member
            ->
            value.Value.TryBoolean
        | _ -> None)
    |> (=) (Some false)

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "MVC1005" {
                onTyped (fun (c: Context<IFSharpImplementationFileDeclarationEntity>) ->
                    let configureMethods =
                        startupMethods c.Node @"^Configure\w*$" (List.contains (Some "Microsoft.AspNetCore.Builder.IApplicationBuilder"))

                    for owner, servicesMethods in
                        startupMethods
                            c.Node
                            @"^Configure\w*Services$"
                            ((=) [ Some "Microsoft.Extensions.DependencyInjection.IServiceCollection" ])
                        |> List.groupBy (fun (owner, _, _) -> owner) do
                        let _, services, _ = servicesMethods.Head

                        if not (endpointRoutingDisabled [ for _, _, declaration in servicesMethods -> declaration ]) then
                            for configureOwner, _, configure in configureMethods do
                                for call in calls configure do
                                    let used = call.Member

                                    if
                                        configureOwner = owner
                                        && declaredBy "Microsoft.AspNetCore.Builder.MvcApplicationBuilderExtensions" used
                                        && (used.CompiledName = "UseMvc" || used.CompiledName = "UseMvcWithDefaultRoute")
                                    then
                                        let name = used.CompiledName

                                        Diagnostic.create
                                            call.Span
                                            $"Using '{name}' to configure MVC is not supported while using Endpoint Routing. To continue using '{name}', please set 'MvcOptions.EnableEndpointRouting = false' inside '{services}'."
                                        |> c.Emit)
            }
        ]
