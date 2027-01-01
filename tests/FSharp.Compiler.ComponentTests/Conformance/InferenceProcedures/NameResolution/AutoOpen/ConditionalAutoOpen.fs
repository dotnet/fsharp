// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module Conformance.InferenceProcedures.ConditionalAutoOpen

open Xunit
open FSharp.Test.Compiler

#if NETCOREAPP

let private provider =
    FSharp """
namespace Providers
module Classic = let selected = "Classic"
module Modern = let selected = "Modern"
[<assembly: AutoOpen("Providers.Classic")>]
[<assembly: ConditionalAutoOpen("Providers.Modern", "--define:MODERN")>]
[<assembly: RetractExistingAutoopen("Providers.Classic", "--checked+")>]
do ()
"""
    |> asLibrary
    |> withFSharpCoreShippedNet
    |> withName "Provider"

let private consumer (opens: string) (flags: string) =
    FSharp $"""
module Consumer
{opens}
printf "%%s" selected
"""
    |> withFSharpCoreShippedNet
    |> withReferences [ provider ]
    |> withLangVersionPreview
    |> withOptions (flags.Split ' ' |> Array.filter ((<>) "") |> List.ofArray)

[<Theory>]
[<InlineData("", "Classic")>]
[<InlineData("--define:MODERN", "Modern")>]
[<InlineData("--define:OTHER --define:MODERN", "Modern")>] // any occurrence counts
[<InlineData("--define:modern", "Classic")>] // no case folding
[<InlineData("-d:MODERN", "Classic")>] // no aliases
[<InlineData("--checked+ --define:MODERN", "Modern")>]
[<InlineData("--checked", "Classic")>] // no aliases
[<InlineData("--langversion:11.2 --define:MODERN", "Classic")>] // preview only
let ``assembly auto-opens follow the exact consumer options`` (flags: string, expected: string) =
    consumer "" flags |> compileExeAndRun |> shouldSucceed |> withStdOutContains expected

[<Theory>]
[<InlineData("--define:MODERN")>]
[<InlineData("--checked+")>]
let ``explicit open still reaches the classic module`` (flags: string) =
    consumer "open Providers.Classic" flags |> compileExeAndRun |> shouldSucceed |> withStdOutContains "Classic"

[<Fact>]
let ``retracted auto-open is not in scope`` () =
    consumer "" "--checked+" |> compile |> shouldFail |> withErrorCode 39

[<Fact>]
let ``fsi applies conditional auto-opens on #r`` () =
    let path = (provider |> withName "InteractiveProvider" |> compile |> shouldSucceed).OutputPath.Value
    Fsx $"""
#r @"{path}"
if selected <> "Modern" then failwith selected
"""
    |> withLangVersionPreview
    |> withOptions [ "--define:MODERN" ]
    |> runFsi
    |> shouldSucceed
#endif
