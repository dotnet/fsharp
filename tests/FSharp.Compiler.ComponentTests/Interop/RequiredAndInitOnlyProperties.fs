// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.
namespace Interop

open Xunit
open FSharp.Test.Compiler
open FSharp.Test
open System

module ``Required and init-only properties`` =

    let csharpRecord =
        CSharp """
    namespace RequiredAndInitOnlyProperties
    {
        public record Recd();

    }""" |> withCSharpLanguageVersion CSharpLanguageVersion.Preview |> withName "csLib"

    let csharpBaseClass =
        CSharp """
    namespace RequiredAndInitOnlyProperties
    {
        public sealed class RAIO
        {
            public int GetSet { get; set; }
            public int GetInit { get; init; }
            public RAIO GetThis() => this;
        }

    }""" |> withCSharpLanguageVersion CSharpLanguageVersion.Preview |> withName "csLib"

    let csharpRBaseClass =
        CSharp """
    namespace RequiredAndInitOnlyProperties
    {
        public sealed class RAIO
        {
            public required int GetSet { get; set; }
            public required int GetInit { get; init; }
        }

    }""" |> withCSharpLanguageVersion CSharpLanguageVersion.Preview |> withName "csLib"


    [<FactForNETCOREAPP>]
    let ``F# can init both set and init-only`` () =

        let csharpLib = csharpBaseClass

        let fsharpSource =
            """
open System
open RequiredAndInitOnlyProperties

[<EntryPoint>]
let main _ =

    let raio = RAIO(GetSet = 1, GetInit = 2)

    if raio.GetSet <> 1 then
        failwith $"Unexpected result %d{raio.GetSet}"
    0
"""
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compileAndRun
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``F# can change set property`` () =

        let csharpLib = csharpBaseClass

        let fsharpSource =
            """
open System
open RequiredAndInitOnlyProperties

[<EntryPoint>]
let main _ =

    let raio = RAIO(GetSet = 1, GetInit = 2)

    if raio.GetSet <> 1 then
        failwith $"Unexpected result %d{raio.GetSet}"

    raio.GetSet <- 0

    if raio.GetSet <> 0 then
        failwith $"Unexpected result %d{raio.GetSet}"
    0
"""
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compileAndRun
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``F# can change set property via calling an explicit setter`` () =

        let csharpLib = csharpBaseClass

        let fsharpSource =
            """
open System
open RequiredAndInitOnlyProperties

[<EntryPoint>]
let main _ =

    let raio = RAIO(GetSet = 1, GetInit = 2)

    if raio.GetSet <> 1 then
        failwith $"Unexpected result %d{raio.GetSet}"

    raio.set_GetSet(0)

    if raio.GetSet <> 0 then
        failwith $"Unexpected result %d{raio.GetSet}"
    0
"""
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compileAndRun
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``F# can get property via calling an explicit getter`` () =

        let csharpLib = csharpBaseClass

        let fsharpSource =
            """
open System
open RequiredAndInitOnlyProperties

[<EntryPoint>]
let main _ =

    let raio = RAIO(GetSet = 1, GetInit = 2)

    if raio.get_GetSet() <> 1 then
        failwith $"Unexpected result %d{raio.GetSet}"
    0
"""
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compileAndRun
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``F# cannot change init-only property`` () =

        let csharpLib = csharpBaseClass

        let fsharpSource =
            """
open System
open RequiredAndInitOnlyProperties

[<EntryPoint>]
let main _ =

    let raio = RAIO(GetSet = 1, GetInit = 2)
    raio.GetInit <- 0

    0
"""
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compile
        |> shouldFail
        |> withDiagnostics [
            Error 810, Line 9, Col 10, Line 9, Col 17, "Init-only property 'GetInit' cannot be set outside the initialization code. See https://aka.ms/fsharp-assigning-values-to-properties-at-initialization"
        ]

    [<FactForNETCOREAPP>]
    let ``F# cannot change init-only property via calling an explicit setter`` () =

        let csharpLib = csharpBaseClass

        let fsharpSource =
            """
open System
open RequiredAndInitOnlyProperties

[<EntryPoint>]
let main _ =

    let raio = RAIO(GetSet = 1, GetInit = 2)
    raio.set_GetInit(0)

    0
"""
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compile
        |> shouldFail
        |> withDiagnostics [
            Error 810, Line 9, Col 10, Line 9, Col 21, "Cannot call 'set_GetInit' - a setter for init-only property, please use object initialization instead. See https://aka.ms/fsharp-assigning-values-to-properties-at-initialization"
        ]

    [<FactForNETCOREAPP>]
    let ``F# cannot change init-only property via calling an initializer on instance`` () =

        let csharpLib = csharpBaseClass

        let fsharpSource =
            """
open System
open RequiredAndInitOnlyProperties

[<EntryPoint>]
let main _ =

    let raio = RAIO()
    raio.GetThis(GetSet=2, GetInit = 42) |> ignore
    0
"""
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compile
        |> shouldFail
        |> withDiagnostics [
            Error 810, Line 9, Col 38, Line 9, Col 40, "Init-only property 'GetInit' cannot be set outside the initialization code. See https://aka.ms/fsharp-assigning-values-to-properties-at-initialization"
        ]

    [<FactForNETCOREAPP>]
    let ``F# can change init-only property via SRTP`` () =

        let csharpLib = csharpBaseClass

        let fsharpSource =
            """
open System
open RequiredAndInitOnlyProperties

let inline setGetInit<'T when 'T : (member set_GetInit: int -> unit)> (a: 'T) (x: int) = a.set_GetInit(x)

[<EntryPoint>]
let main _ =
    let raio = RAIO()
    setGetInit raio 111
    0
"""
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compile
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``F# can call special-named methods via SRTP`` () =

        let csharpLib = csharpRecord

        let fsharpSource =
            """
open System
open RequiredAndInitOnlyProperties

let inline clone<'T when 'T : (member ``<Clone>$``: unit -> 'T)> (a: 'T) = a.``<Clone>$``()

[<EntryPoint>]
let main _ =
    let recd = Recd()
    let _ = clone recd
    0
"""
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compile
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``F# should produce compile-time error when required properties are not specified in the initializer`` () =

        let csharpLib = csharpRBaseClass

        let fsharpSource =
            """
open System
open RequiredAndInitOnlyProperties

[<EntryPoint>]
let main _ =

    let raio = RAIO()

    0
"""
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compile
        |> shouldFail
        |> withDiagnostics [
            Error 3545, Line 8, Col 16, Line 8, Col 22, "The following required properties have to be initialized:" + Environment.NewLine + "   property RAIO.GetSet: int with get, set" + Environment.NewLine + "   property RAIO.GetInit: int with get, set"
        ]

    [<FactForNETCOREAPP>]
    let ``F# should produce compile-time error when some required properties are not specified in the initializer`` () =

        let csharpLib = csharpRBaseClass

        let fsharpSource =
            """
open System
open RequiredAndInitOnlyProperties

[<EntryPoint>]
let main _ =

    let raio = RAIO(GetSet=1)

    0
"""
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compile
        |> shouldFail
        |> withDiagnostics [
            Error 3545, Line 8, Col 16, Line 8, Col 30, "The following required properties have to be initialized:" + Environment.NewLine + "   property RAIO.GetInit: int with get, set"
        ]

    [<FactForNETCOREAPP>]
    let ``F# should not produce compile-time error when all required properties are specified in the initializer`` () =

        let csharpLib = csharpRBaseClass

        let fsharpSource =
            """
open System
open RequiredAndInitOnlyProperties

[<EntryPoint>]
let main _ =

    let raio = RAIO(GetSet=1, GetInit=2)

    if raio.GetSet <> 1 then
        failwith "Unexpected value"

    if raio.GetInit <> 2 then
        failwith "Unexpected value"
    0
"""
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compileAndRun
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``F# should only be able to explicitly call constructors which set SetsRequiredMembersAttribute`` () =

        let csharpLib =
            CSharp """        
        namespace RequiredAndInitOnlyProperties
        {
            using System.Runtime.CompilerServices;
            using System.Diagnostics.CodeAnalysis;

            public sealed class RAIO
            {
                public required int GetSet { get; set; }
                public required int GetInit { get; init; }
                [SetsRequiredMembers]
                public RAIO(int foo) {} // Should be legal to call any constructor which does have "SetsRequiredMembersAttribute"
                public RAIO(int foo, int bar) {} // Should be illegal to call any constructor which does not have "SetsRequiredMembersAttribute"
            }

        }""" |> withCSharpLanguageVersion CSharpLanguageVersion.Preview |> withName "csLib"

        let fsharpSource =
            """
    open System
    open RequiredAndInitOnlyProperties

    [<EntryPoint>]
    let main _ =
        let _raio = RAIO(1)
        0
    """
        FSharp fsharpSource
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compileAndRun
        |> shouldSucceed
        |> ignore

        let fsharpSource2 =
            """
    open System
    open RequiredAndInitOnlyProperties

    [<EntryPoint>]
    let main _ =
        let _raio = RAIO(1,2)
        0
    """
        FSharp fsharpSource2
        |> asExe
        |> withLangVersion80
        |> withReferences [csharpLib]
        |> compile
        |> shouldFail
        |> withSingleDiagnostic (Error 3545, Line 7, Col 21, Line 7, Col 30, "The following required properties have to be initialized:" + Environment.NewLine + "   property RAIO.GetSet: int with get, set" + Environment.NewLine + "   property RAIO.GetInit: int with get, set")

    [<FactForNETCOREAPP>]
    let ``F# should produce a warning if RequiredMemberAttribute is specified`` () =
        let fsharpSource =
            """
namespace FooBarBaz
open System
open System.Runtime.CompilerServices
type RAIOFS() =
    [<RequiredMember>]
    member val GetSet = 0 with get, set
"""
        FSharp fsharpSource
        |> asLibrary
        |> withLangVersion80
        |> compile
        |> shouldFail
        |> withSingleDiagnostic (Warning 202, Line 6, Col 7, Line 6, Col 21, "This attribute is currently unsupported by the F# compiler. Applying it will not achieve its intended effect.")

    let csharpInitQuotationLib =
        CSharp """
    using System;
    using System.Linq.Expressions;
    namespace InitQ
    {
        public sealed class WithInit { public int K { get; init; } }
        public sealed class WithSet { public int K { get; set; } }
        public sealed class WithReq { public required int K { get; init; } }
        public sealed class G<T> { public T V { get; init; } }
        public static class Q
        {
            public static R Run<T, R>(Expression<Func<T, R>> e, T arg) => e.Compile()(arg);
            public static int ByIn(in int x) => x;
        }
    }""" |> withCSharpLanguageVersion CSharpLanguageVersion.Preview |> withName "csLib"

    let initQuotationSource (body: string) =
        $"""
open System.Linq
open FSharp.Linq.RuntimeHelpers
open InitQ

[<EntryPoint>]
let main _ =
    {body}
    0
"""

    [<TheoryForNETCOREAPP>]
    [<InlineData("if not ((sprintf \"%A\" <@ fun (s: WithSet) -> WithInit(K = s.K) @>).Contains \"PropertySet\") then failwith \"no PropertySet\"")>]
    [<InlineData("if Q.Run((fun (s: WithSet) -> WithInit(K = s.K)), WithSet(K = 7)).K <> 7 then failwith \"expression\"")>]
    [<InlineData("let f = LeafExpressionConverter.EvaluateQuotation <@ fun (s: WithSet) -> WithInit(K = s.K) @> :?> (WithSet -> WithInit) in if (f (WithSet(K = 5))).K <> 5 then failwith \"eval\"")>]
    [<InlineData("if (LeafExpressionConverter.EvaluateQuotation <@ WithReq(K = 1) @> :?> WithReq).K <> 1 then failwith \"required\"")>]
    [<InlineData("if (LeafExpressionConverter.EvaluateQuotation <@ G<int>(V = 3) @> :?> G<int>).V <> 3 then failwith \"generic\"")>]
    [<InlineData("if (query { for x in [1; 2].AsQueryable() do select (WithInit(K = x)) } |> Seq.map _.K |> Seq.toList) <> [1; 2] then failwith \"query\"")>]
    [<InlineData("let f = LeafExpressionConverter.EvaluateQuotation <@ fun (s: WithSet) -> WithSet(K = s.K) @> :?> (WithSet -> WithSet) in if (f (WithSet(K = 4))).K <> 4 then failwith \"set\"")>]
    let ``Issue 21127 - init-only setters can be quoted`` (body: string) =
        FSharp (initQuotationSource body)
        |> asExe
        |> withReferences [csharpInitQuotationLib]
        |> compileAndRun
        |> shouldSucceed

    [<TheoryForNETCOREAPP>]
    [<InlineData("<@ let x = 1 in Q.ByIn(&x) @> |> ignore", 462)>]
    [<InlineData("<@ fun (w: WithInit) -> w.K <- 1 @> |> ignore", 810)>]
    let ``Quotations still reject byrefs under modifiers and init-only sets after construction`` (body: string, errorCode: int) =
        FSharp (initQuotationSource body)
        |> asExe
        |> withReferences [csharpInitQuotationLib]
        |> compile
        |> shouldFail
        |> withErrorCode errorCode
