// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Language

open System.IO
open Xunit
open FSharp.Test.Compiler

module ConstantInterpolatedStringsTests =

    let private preview source = FSharp source |> withLangVersionPreview

    [<Fact>]
    let ``Constant interpolated strings take their run-time text`` () =
        preview """
module Program

[<Literal>]
let Root = "api/v2"

[<Literal>]
let Items = $"{Root}/items"

[<Literal>]
let ItemById = $"{Items}/{{id}}"

[<Literal>]
let CountFormat = $"{Items}: %%d"

[<Literal>]
let Verbatim = $@"\{nameof Root}" + $"{Root}"

[<Literal>]
let Version = 2

[<Literal>]
let Scalars = $"v%d{Version}%c{'-'}{true}|{-1L}|%i{18446744073709551615UL}|%M{-12.3400m}|{1.5}|{-0.25}|{100.0}|{0.0001}|{123456789012345.0}|{0.0}|%s{Root}"

let root, version = Root, Version
let scalarsAtRunTime = $"v%d{version}%c{'-'}{true}|{-1L}|%i{18446744073709551615UL}|%M{-12.3400m}|{1.5}|{-0.25}|{100.0}|{0.0001}|{123456789012345.0}|{0.0}|%s{root}"

type TagAttribute(tags: string[]) =
    inherit System.Attribute()
    member _.Tags = tags
    member val Name = "" with get, set

[<Tag([| $"{Root}/a"; $"{Root}/b" |], Name = $"{Root}!")>]
type Tagged() = class end

let tag = typeof<Tagged>.GetCustomAttributes(typeof<TagAttribute>, false) |> Array.exactlyOne :?> TagAttribute
let quotationIsFolded = match <@ $"{Root}/items" @> with Quotations.Patterns.Value _ -> true | _ -> false

printfn "%s|%s|%s|%s|%s|%s|%b" Items ItemById Verbatim (sprintf CountFormat 3) (String.concat "," tag.Tags) tag.Name quotationIsFolded
printfn "%s|%b" Scalars (Scalars = scalarsAtRunTime)
"""
        |> asExe
        |> compileExeAndRun
        |> shouldSucceed
        |> withStdOutContains @"api/v2/items|api/v2/items/{id}|\Rootapi/v2|api/v2/items: 3|api/v2/a,api/v2/b|api/v2!|false"
        |> withStdOutContains "v2-True|-1|18446744073709551615|-12.3400|1.5|-0.25|100|0.0001|123456789012345|0|api/v2|true"

    [<Fact>]
    let ``An Obsolete message can be a constant interpolated string`` () =
        preview """
module Program

let getItemV2 (id: int) = id

[<System.Obsolete($"Use {nameof getItemV2} instead")>]
let getItem id = getItemV2 id

let item = getItem 1
"""
        |> typecheck
        |> withSingleDiagnostic (Warning 44, Line 9, Col 12, Line 9, Col 19, "This construct is deprecated. Use getItemV2 instead")

    [<Fact>]
    let ``A signature literal can be a constant interpolated string`` () =
        Fsi "module M\n[<Literal>]\nval Root: string = \"api\"\n[<Literal>]\nval Items: string = $\"{Root}/items\""
        |> withAdditionalSourceFile (FsSource "module M\n[<Literal>]\nlet Root = \"api\"\n[<Literal>]\nlet Items = $\"{Root}/items\"")
        |> withLangVersionPreview
        |> asLibrary
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``A type provider static argument can be a constant interpolated string`` () =
        let providerPath = Path.Combine(__SOURCE_DIRECTORY__, "../../fsharp/typeProviders/staticStringValue/provider.fsx")

        let provider =
            Fsx $"""#load @"{providerPath}" """
            |> withName "StaticStringValueProvider"
            |> ignoreWarnings
            |> compile
            |> shouldSucceed

        Fsx $$"""#r @"{{provider.OutputPath.Value}}"

[<Literal>]
let Root = "api/v2"

[<Literal>]
let Items = $"{Root}/items"

type FromConst = Provided.Text<const ($"{Root}/items")>
type FromLiteral = Provided.Text<Items>"""
#if NETCOREAPP
        |> withOptions [ "--usesdkrefs-" ]
#endif
        |> withLangVersionPreview
        |> eval
        |> shouldSucceed

    [<Theory>]
    [<InlineData("{0.1 + 0.2}", 267)>]
    [<InlineData("{-0.0}", 267)>]
    [<InlineData("{0.00001}", 267)>]
    [<InlineData("{1e15}", 267)>]
    [<InlineData("{2.0 ** 2.0}", 267)>]
    [<InlineData("{1.0 ** (0.0 / 0.0)}", 267)>]
    [<InlineData("{1.5f}", 267)>]
    [<InlineData("{Root,10}", 267)>]
    [<InlineData("%x{Version}", 267)>]
    [<InlineData("%b{Flag}", 267)>]
    [<InlineData("%d{Root}", 267)>]
    [<InlineData("%d{(Version :> obj)}", 267)>]
    [<InlineData("%c{('c' :> obj)}", 267)>]
    [<InlineData("%M{(1m :> obj)}", 267)>]
    [<InlineData("%s{Version}", 267)>]
    [<InlineData("%s{(Root :> obj)}", 267)>]
    [<InlineData("{NoValue}", 267)>]
    [<InlineData("{System.DayOfWeek.Monday}", 267)>]
    [<InlineData("{dir}", 267)>]
    [<InlineData("{(Root :> obj)}", 267)>]
    [<InlineData("{(Version :> obj)}", 267)>]
    [<InlineData("{enum<System.DayOfWeek> 1}", 267)>]
    [<InlineData("{dir + dir}{missing}", 39)>]
    let ``A hole must be a non-null constant whose text does not depend on the runtime`` (hole: string, errorCode: int) =
        preview $"""
module Program

[<Literal>]
let Root = "api/v2"
[<Literal>]
let Version = 2
[<Literal>]
let NoValue: string = null
[<Literal>]
let Flag = true
let dir = "data"

[<Literal>]
let Rejected = $"{hole}"
"""
        |> typecheck
        |> shouldFail
        |> withErrorCode errorCode

    [<Fact>]
    let ``A hole that divides by zero is rejected at the hole`` () =
        preview """
module Program

[<Literal>]
let Text = $"{1 / 0}"
"""
        |> typecheck
        |> withDiagnostics
            [ Error 267, Line 5, Col 15, Line 5, Col 20, "This is not a valid constant expression or custom attribute value"
              Error 837, Line 5, Col 12, Line 5, Col 22, "This is not a valid constant expression" ]

    [<Fact>]
    let ``A decimal hole that divides by zero is rejected at the hole`` () =
        preview """
module Program

[<Literal>]
let Text = $"{1m / 0m}"
"""
        |> typecheck
        |> withDiagnostics
            [ Error 267, Line 5, Col 15, Line 5, Col 22, "This is not a valid constant expression or custom attribute value"
              Error 837, Line 5, Col 12, Line 5, Col 24, "This is not a valid constant expression" ]

    [<Fact>]
    let ``A numeric hole can have a unit of measure`` () =
        preview """
module Program

[<Measure>]
type m

[<Literal>]
let Units = $"{5<m>}|{1.5<m>}|{2L<m>}"

printfn "%s|%b" Units (Units = $"{5<m>}|{1.5<m>}|{2L<m>}")
"""
        |> asExe
        |> compileExeAndRun
        |> shouldSucceed
        |> withStdOutContains "5|1.5|2|true"

    [<Fact>]
    let ``Only the first hole that breaks a rule is reported`` () =
        preview """
module Program

[<Literal>]
let Twice = $"{1.5f}{1.5f}"
"""
        |> typecheck
        |> withDiagnostics
            [ Error 267, Line 5, Col 16, Line 5, Col 20, "This is not a valid constant expression or custom attribute value"
              Error 837, Line 5, Col 13, Line 5, Col 28, "This is not a valid constant expression" ]

    [<Theory>]
    [<InlineData("preview")>]
    [<InlineData("11.2")>]
    let ``An interpolated string that is not evaluated is not checked as a constant`` (langVersion: string) =
        FSharp """
module Program

[<Literal>]
let Root = "api/v2"

[<Literal>]
let Unevaluated = false && ($"{1.5f}" = "1.5")

[<Literal>]
let Picked = if true then Root else $"{1.5f}"
"""
        |> withLangVersion langVersion
        |> typecheck
        |> shouldSucceed

    [<Theory>]
    [<InlineData("preview")>]
    [<InlineData("11.2")>]
    let ``A hole that is not evaluated is checked as outside a constant context`` (langVersion: string) =
        FSharp """
module Program

[<Literal>]
let Root = "api/v2"

[<Literal>]
let Unevaluated = false && ($"%d{Root}" = "")

[<System.Obsolete(if true then Root else $"%d{Root}")>]
let unevaluatedInAttribute () = ()

type Wrapper() =
    static member op_Implicit(_: Wrapper) : string = ""

[<System.Obsolete(if true then Root else $"%s{Wrapper()}")>]
let convertedInAttribute () = ()

[<System.Obsolete(if true then Root else $"{id}")>]
let functionValueInAttribute () = ()
"""
        |> withLangVersion langVersion
        |> typecheck
        |> shouldFail
        |> withDiagnostics
            [ Error 1, Line 8, Col 34, Line 8, Col 38, "The type 'string' is not compatible with any of the types byte,int16,int32,int64,sbyte,uint16,uint32,uint64,nativeint,unativeint, arising from the use of a printf-style format string"
              Error 1, Line 10, Col 47, Line 10, Col 51, "The type 'string' is not compatible with any of the types byte,int16,int32,int64,sbyte,uint16,uint32,uint64,nativeint,unativeint, arising from the use of a printf-style format string"
              Error 1, Line 16, Col 47, Line 16, Col 56, "This expression was expected to have type\n    'string'    \nbut here has type\n    'Wrapper'    "
              Warning 3884, Line 19, Col 45, Line 19, Col 47, "This expression is a function value. When used in an interpolated string it will be formatted using its 'ToString' method, which is likely not the intended behavior. Consider applying the function to its arguments." ]

    [<Fact>]
    let ``Before the preview language version a constant interpolated string is still rejected`` () =
        FSharp """
module Program

[<Literal>]
let Root = "api/v2"

[<Literal>]
let Items = $"{Root}/items"
"""
        |> withLangVersion "11.2"
        |> typecheck
        |> shouldFail
        |> withDiagnostics
            [ Error 267, Line 8, Col 13, Line 8, Col 28, "This is not a valid constant expression or custom attribute value"
              Error 837, Line 8, Col 13, Line 8, Col 28, "This is not a valid constant expression" ]
