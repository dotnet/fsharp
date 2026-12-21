// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

namespace FSharp.Compiler.EditAndContinue

open System.Collections.Immutable

// Keep the runtime capability names in sync with Roslyn's EditAndContinueCapabilities.
[<RequireQualifiedAccess>]
type internal EditAndContinueCapability =
    | Baseline
    | AddMethodToExistingType
    | AddStaticFieldToExistingType
    | AddInstanceFieldToExistingType
    | NewTypeDefinition
    // Applies to rows in the CustomAttribute table.
    | ChangeCustomAttributes
    // Covers Param table changes such as parameter renames.
    | UpdateParameters
    // The method or its declaring type can be generic.
    | GenericAddMethodToExistingType
    | GenericUpdateMethod
    | GenericAddFieldToExistingType
    // Permits new MethodImpl rows.
    | AddExplicitInterfaceImplementation
    | AddFieldRva

    member this.Name =
        match this with
        | EditAndContinueCapability.Baseline -> "Baseline"
        | EditAndContinueCapability.AddMethodToExistingType -> "AddMethodToExistingType"
        | EditAndContinueCapability.AddStaticFieldToExistingType -> "AddStaticFieldToExistingType"
        | EditAndContinueCapability.AddInstanceFieldToExistingType -> "AddInstanceFieldToExistingType"
        | EditAndContinueCapability.NewTypeDefinition -> "NewTypeDefinition"
        | EditAndContinueCapability.ChangeCustomAttributes -> "ChangeCustomAttributes"
        | EditAndContinueCapability.UpdateParameters -> "UpdateParameters"
        | EditAndContinueCapability.GenericAddMethodToExistingType -> "GenericAddMethodToExistingType"
        | EditAndContinueCapability.GenericUpdateMethod -> "GenericUpdateMethod"
        | EditAndContinueCapability.GenericAddFieldToExistingType -> "GenericAddFieldToExistingType"
        | EditAndContinueCapability.AddExplicitInterfaceImplementation -> "AddExplicitInterfaceImplementation"
        | EditAndContinueCapability.AddFieldRva -> "AddFieldRva"

[<Sealed>]
type internal EditAndContinueCapabilities private (capabilities: ImmutableHashSet<EditAndContinueCapability>) =

    static let baselineOnly =
        EditAndContinueCapabilities(ImmutableHashSet.Create EditAndContinueCapability.Baseline)

    static let allCases =
        [|
            EditAndContinueCapability.Baseline
            EditAndContinueCapability.AddMethodToExistingType
            EditAndContinueCapability.AddStaticFieldToExistingType
            EditAndContinueCapability.AddInstanceFieldToExistingType
            EditAndContinueCapability.NewTypeDefinition
            EditAndContinueCapability.ChangeCustomAttributes
            EditAndContinueCapability.UpdateParameters
            EditAndContinueCapability.GenericAddMethodToExistingType
            EditAndContinueCapability.GenericUpdateMethod
            EditAndContinueCapability.GenericAddFieldToExistingType
            EditAndContinueCapability.AddExplicitInterfaceImplementation
            EditAndContinueCapability.AddFieldRva
        |]

    static let all = EditAndContinueCapabilities(ImmutableHashSet.CreateRange allCases)

    static let capabilitiesByName =
        allCases |> Seq.map (fun capability -> capability.Name, capability) |> Map.ofSeq

    static let allNames = all.CapabilityNames |> Seq.toList

    member _.Supports(capability: EditAndContinueCapability) = capabilities.Contains capability

    member _.IsBaselineOnly =
        capabilities.Count = 1
        && capabilities.Contains EditAndContinueCapability.Baseline

    member _.CapabilityNames =
        capabilities |> Seq.sort |> Seq.map _.Name |> ImmutableArray.CreateRange

    override this.ToString() = String.concat " " this.CapabilityNames

    override _.Equals(other: obj) =
        match other with
        | :? EditAndContinueCapabilities as other -> capabilities.SetEquals other.Capabilities
        | _ -> false

    override _.GetHashCode() =
        capabilities |> Seq.fold (fun acc capability -> acc ^^^ hash capability) 0

    member private _.Capabilities = capabilities

    static member BaselineOnly = baselineOnly

    static member All = all

    static member AllNames: string list = allNames

    // Names are case-sensitive. The parser ignores unknown names for compatibility with newer runtimes.
    static member Parse(capabilityNames: string seq) =
        let parsed =
            (ImmutableHashSet<EditAndContinueCapability>.Empty, capabilityNames)
            ||> Seq.fold (fun acc name ->
                match name with
                // Roslyn also accepts this aggregate name.
                | "AddDefinitionToExistingType" ->
                    acc
                    |> fun capabilities -> capabilities.Add EditAndContinueCapability.AddMethodToExistingType
                    |> fun capabilities -> capabilities.Add EditAndContinueCapability.AddStaticFieldToExistingType
                    |> fun capabilities -> capabilities.Add EditAndContinueCapability.AddInstanceFieldToExistingType
                | _ ->
                    match Map.tryFind name capabilitiesByName with
                    | Some capability -> acc.Add capability
                    | None -> acc)

        if parsed.IsEmpty then
            baselineOnly
        else
            EditAndContinueCapabilities(parsed.Add EditAndContinueCapability.Baseline)
