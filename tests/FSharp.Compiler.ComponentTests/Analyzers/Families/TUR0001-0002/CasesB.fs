module ToolUpCases

open ToolUp.Platform

module ``an unclassified API record raises TUR0001 for every method`` =
    type MyApi = {
        GetThings: unit -> Async<int>
        SaveThing: string -> Async<unit>
    }

module ``a fully-classified API record is clean`` =

    type MyApi = {
        [<RequiresRole "Admin">]
        PromoteUser: string -> Async<unit>
        [<AllowAnonymous>]
        GetVersion: unit -> Async<string>
    }

module ``a mixed record flags only the naked method`` =
    type MyApi = {
        [<TenantScoped>]
        Guarded: unit -> Async<int>
        Naked: string -> Async<int>
    }

module ``a plain data record is ignored (not an API contract)`` =
    type Thing = {
        Id: int
        Name: string
    }

module ``PII input and no audit raises TUR0002 when opted in`` =
    type GrantInput = {
        [<PiiSafe>]
        SubjectUserId: string
        Justification: string
    }
    type MyApi = {
        [<RequiresRole "Admin">]
        Grant: GrantInput -> Async<unit>
    }

module ``PII input WITH audit is clean even when opted in`` =
    type GrantInput = {
        [<PiiSafe>]
        SubjectUserId: string
    }
    type MyApi = {
        [<RequiresRole "Admin">]
        [<Audit "PermissionGranted">]
        Grant: GrantInput -> Async<unit>
    }

module ``an all-function record marked NotRemotingApi is not an API contract`` =
    type NotRemotingApiAttribute() =
        inherit System.Attribute()

    [<NotRemotingApi>]
    type Callbacks = {
        OnSaved: string -> unit
        OnClosed: unit -> Async<unit>
    }

module ``an all-function record marked NotRemotingApi is not an API contract qualified`` =
    [<Contracts.Markers.NotRemotingApiAttribute>]
    type Callbacks = {
        OnSaved: string -> unit
    }

module ``another attribute on an all-function record does not exclude it`` =
    [<RequireQualifiedAccess>]
    type MyApi = {
        GetThings: unit -> Async<int>
    }
