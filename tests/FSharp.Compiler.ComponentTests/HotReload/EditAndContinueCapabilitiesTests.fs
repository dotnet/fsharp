// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module HotReload.EditAndContinueCapabilitiesTests

open Xunit

open FSharp.Compiler.EditAndContinue

[<Theory>]
[<InlineData("", "Baseline")>]
[<InlineData("GenericUpdateMethod", "Baseline GenericUpdateMethod")>]
[<InlineData("AddDefinitionToExistingType", "Baseline AddMethodToExistingType AddStaticFieldToExistingType AddInstanceFieldToExistingType")>]
[<InlineData("baseline UnknownCapability", "Baseline")>]
let ``Runtime capability names parse to a set that always holds Baseline`` (advertised: string) (expected: string) =
    let names = advertised.Split([| ' ' |], System.StringSplitOptions.RemoveEmptyEntries)
    Assert.Equal(expected, string (EditAndContinueCapabilities.Parse names))
