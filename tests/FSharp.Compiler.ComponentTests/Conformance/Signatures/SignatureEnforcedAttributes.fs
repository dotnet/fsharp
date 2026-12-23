// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

namespace Conformance.Signatures

open Xunit
open FSharp.Test
open FSharp.Test.Compiler

module SignatureEnforcedAttributes =

    let private fsi src = SourceCodeFileKind.Create("Library.fsi", src)
    let private fs  src = SourceCodeFileKind.Create("Library.fs",  src)

    let private compileSigImpl (sigSrc: string) (implSrc: string) =
        fsFromString (fsi sigSrc)
        |> FS
        |> withAdditionalSourceFile (fs implSrc)
        |> asLibrary
        |> withLangVersion10 // FS3888 is a warning pre-11 and an error at 11.0 (ErrorOnMissingSignatureAttribute); pin to the warning behavior
        |> ignoreWarnings
        |> compile

    [<Fact>]
    let ``NoDynamicInvocation in impl but not sig produces warning`` () =
        let sigSrc = """
module M
val inline f: x: int -> int
"""
        let implSrc = """
module M
[<NoDynamicInvocationAttribute>]
let inline f (x: int) = x + 1
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCode 3888
        |> withDiagnosticMessageMatches "NoDynamicInvocation"

    [<Fact>]
    let ``NoDynamicInvocation in both impl and sig compiles clean`` () =
        let sigSrc = """
module M
[<NoDynamicInvocationAttribute>]
val inline f: x: int -> int
"""
        let implSrc = """
module M
[<NoDynamicInvocationAttribute>]
let inline f (x: int) = x + 1
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed

    [<Fact>]
    let ``Regular attribute in impl but not sig does NOT raise enforcement error`` () =
        let sigSrc = """
module M
val f: x: int -> int
"""
        let implSrc = """
module M
[<System.Obsolete("old")>]
let f (x: int) = x + 1
"""
        // Obsolete is NOT in the enforced list - compilation must succeed.
        compileSigImpl sigSrc implSrc
        |> shouldSucceed

    [<Fact>]
    let ``InlineIfLambda in sig but not impl still raises (existing behavior preserved)`` () =
        let sigSrc = """
module M
val run: f: (int -> int) -> int
"""
        let implSrc = """
module M
let run ([<InlineIfLambda>] f: int -> int) = f 42
"""
        // Pre-existing FS3518 path. Must still fire.
        compileSigImpl sigSrc implSrc
        |> shouldFail
        |> withDiagnosticMessageMatches "InlineIfLambda"

    [<Fact>]
    let ``Attribute absent from both impl and sig is fine`` () =
        let sigSrc = """
module M
val f: x: int -> int
"""
        let implSrc = """
module M
let f (x: int) = x + 1
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed

    [<Fact>]
    let ``NoDynamicInvocation on type member in impl but not sig produces warning`` () =
        let sigSrc = """
module M
type T =
    new: unit -> T
    member inline F: x: int -> int
"""
        let implSrc = """
module M
type T() =
    [<NoDynamicInvocationAttribute>]
    member inline _.F(x: int) = x + 1
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCode 3888
        |> withDiagnosticMessageMatches "NoDynamicInvocation"

    [<Fact>]
    let ``RequiresExplicitTypeArguments in impl but not sig produces warning`` () =
        let sigSrc = """
module M
val f: x: int -> int
"""
        let implSrc = """
module M
[<RequiresExplicitTypeArguments>]
let f (x: int) = x + 1
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCode 3888
        |> withDiagnosticMessageMatches "RequiresExplicitTypeArguments"

    [<Fact>]
    let ``Conditional in impl but not sig produces warning`` () =
        let sigSrc = """
module M
type T =
    new: unit -> T
    member F: x: int -> unit
"""
        let implSrc = """
module M
type T() =
    [<System.Diagnostics.Conditional("DEBUG")>]
    member _.F(x: int) = ()
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCode 3888
        |> withDiagnosticMessageMatches "Conditional"

    [<Fact>]
    let ``RequireQualifiedAccess on union in impl but not sig produces warning`` () =
        let sigSrc = """
module M
type U = A | B
"""
        let implSrc = """
module M
[<RequireQualifiedAccess>]
type U = A | B
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCode 3888
        |> withDiagnosticMessageMatches "RequireQualifiedAccess"

    [<Fact>]
    let ``AutoOpen on nested module in impl but not sig does NOT fire FS3888 (intentionally asymmetric)`` () =
        // AutoOpen on an internal module is a legitimate asymmetric idiom: auto-open
        // within the project, opaque for InternalsVisibleTo consumers.
        let sigSrc = """
module M
module Inner =
    val x: int
"""
        let implSrc = """
module M
[<AutoOpen>]
module Inner =
    let x = 42
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCodes []

    [<Fact>]
    let ``CLIMutable on record in impl but not sig produces warning`` () =
        let sigSrc = """
module M
type R = { mutable X: int }
"""
        let implSrc = """
module M
[<CLIMutable>]
type R = { mutable X: int }
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCode 3888
        |> withDiagnosticMessageMatches "CLIMutable"

    [<Fact>]
    let ``AllowNullLiteral on type in impl but not sig produces warning`` () =
        let sigSrc = """
module M
type C =
    new: unit -> C
"""
        let implSrc = """
module M
[<AllowNullLiteral>]
type C() = class end
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCode 3888
        |> withDiagnosticMessageMatches "AllowNullLiteral"

    [<Fact>]
    let ``NoEquality on record in impl but not sig produces warning`` () =
        // The mismatch also triggers FS293 (signature requires IStructuralEquatable
        // but implementation has NoEquality). That's a separate, existing diagnostic.
        // We verify the new warning is included regardless.
        let sigSrc = """
module M
type R = { X: int }
"""
        let implSrc = """
module M
[<NoEquality; NoComparison>]
type R = { X: int }
"""
        compileSigImpl sigSrc implSrc
        |> withDiagnosticMessageMatches "NoEquality"

    [<Fact>]
    let ``Multiple enforced attributes on same val produce multiple warnings`` () =
        let sigSrc = """
module M
val inline f: x: int -> int
"""
        let implSrc = """
module M
[<NoDynamicInvocationAttribute>]
[<RequiresExplicitTypeArguments>]
let inline f (x: int) = x + 1
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withDiagnosticMessageMatches "NoDynamicInvocation"
        |> withDiagnosticMessageMatches "RequiresExplicitTypeArguments"

    [<Fact>]
    let ``Warning is suppressible with nowarn 3888`` () =
        let sigSrc = """
module M
val inline f: x: int -> int
"""
        let implSrc = """
module M
#nowarn "3888"
[<NoDynamicInvocationAttribute>]
let inline f (x: int) = x + 1
"""
        fsFromString (fsi sigSrc)
        |> FS
        |> withAdditionalSourceFile (fs implSrc)
        |> asLibrary
        |> withLangVersion10 // #nowarn suppresses FS3888 only while it is a warning (pre-11); at 11.0 it is an error
        |> compile
        |> shouldSucceed

    // Module-level attribute.

    [<Fact>]
    let ``AutoOpen on top-level module in impl but not sig does NOT fire FS3888 (intentionally asymmetric)`` () =
        let sigSrc = """
module M.Sub
val x: int
"""
        let implSrc = """
[<AutoOpen>]
module M.Sub
let x = 1
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCodes []

    // Diagnostic placement and range.

    [<Fact>]
    let ``Diagnostic squiggle is placed on the offending attribute in the .fs`` () =
        let sigSrc = """
module M
val inline f: x: int -> int
"""
        // Line numbers (1-based) — line 1 is empty, line 2 `module M`, line 3 the attribute.
        let implSrc = """
module M
[<NoDynamicInvocationAttribute>]
let inline f (x: int) = x + 1
"""
        let result = compileSigImpl sigSrc implSrc |> shouldSucceed
        // Verify a single FS3888 diagnostic and that its range targets the
        // attribute on line 3, not the value identifier on line 4.
        let diagnostics =
            match result with
            | CompilationResult.Success r -> r.Diagnostics
            | CompilationResult.Failure r -> r.Diagnostics
        let attribDiag =
            diagnostics
            |> List.filter (fun d -> match d.Error with Warning n -> n = 3888 | _ -> false)
            |> List.exactlyOne
        Assert.Equal(3, attribDiag.Range.StartLine)
        Assert.Equal(3, attribDiag.Range.EndLine)

    [<Fact>]
    let ``Diagnostic on entity attribute targets the attribute in the .fs`` () =
        let sigSrc = """
module M
type U = A | B
"""
        let implSrc = """
module M
[<RequireQualifiedAccess>]
type U = A | B
"""
        let result = compileSigImpl sigSrc implSrc |> shouldSucceed
        let diagnostics =
            match result with
            | CompilationResult.Success r -> r.Diagnostics
            | CompilationResult.Failure r -> r.Diagnostics
        let attribDiag =
            diagnostics
            |> List.filter (fun d -> match d.Error with Warning n -> n = 3888 | _ -> false)
            |> List.exactlyOne
        // Attribute is on line 3 (1-based, after the leading empty line + `module M`).
        Assert.Equal(3, attribDiag.Range.StartLine)

    [<Fact>]
    let ``Under preview langversion FS3888 is an error (feature ErrorOnMissingSignatureAttribute)`` () =
        let sigSrc = """
module M
val inline f: x: int -> int
"""
        let implSrc = """
module M
[<NoDynamicInvocationAttribute>]
let inline f (x: int) = x + 1
"""
        fsFromString (fsi sigSrc)
        |> FS
        |> withAdditionalSourceFile (fs implSrc)
        |> withLangVersionPreview
        |> asLibrary
        |> compile
        |> shouldFail
        |> withErrorCode 3888
        |> withDiagnosticMessageMatches "NoDynamicInvocation"

    [<Fact>]
    let ``Under default langversion FS3888 is a warning (feature off)`` () =
        let sigSrc = """
module M
val inline f: x: int -> int
"""
        let implSrc = """
module M
[<NoDynamicInvocationAttribute>]
let inline f (x: int) = x + 1
"""
        fsFromString (fsi sigSrc)
        |> FS
        |> withAdditionalSourceFile (fs implSrc)
        |> withLangVersion90
        |> asLibrary
        |> ignoreWarnings
        |> compile
        |> shouldSucceed
        |> withWarningCode 3888
        |> withDiagnosticMessageMatches "NoDynamicInvocation"

    // Internal-symbol scope: same .fsi/.fs divergence applies (cross-file + InternalsVisibleTo).

    [<Fact>]
    let ``Internal type with attribute mismatch still fires FS3888`` () =
        let sigSrc = """
module M
type internal C = { X: int }
"""
        let implSrc = """
module M
[<NoEquality; NoComparison>]
type internal C = { X: int }
"""
        compileSigImpl sigSrc implSrc
        |> withDiagnosticMessageMatches "NoEquality"

    [<Fact>]
    let ``Internal val with attribute mismatch still fires FS3888`` () =
        let sigSrc = """
module M
val inline internal f: x: int -> int
"""
        let implSrc = """
module M
[<NoDynamicInvocationAttribute>]
let inline internal f (x: int) = x + 1
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCode 3888
        |> withDiagnosticMessageMatches "NoDynamicInvocation"

    // Expanded attribute set: typecheck-affecting attributes added after the initial PR.

    [<Fact>]
    let ``StructuralEquality/Comparison on impl but not sig is documentary and does NOT fire FS3888`` () =
        // StructuralEquality / StructuralComparison on a record matches the F# default;
        // the attributes are documentary and have no observable consumer effect.
        let sigSrc = """
module M
type R = { X: int }
"""
        let implSrc = """
module M
[<StructuralEquality; StructuralComparison>]
type R = { X: int }
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCodes []

    [<Fact>]
    let ``IsReadOnly mismatch fires FS3888`` () =
        let sigSrc = """
module M
[<Struct>]
type R = { X: int }
"""
        let implSrc = """
module M
[<System.Runtime.CompilerServices.IsReadOnly>]
[<Struct>]
type R = { X: int }
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCode 3888
        |> withDiagnosticMessageMatches "IsReadOnly"

    [<Fact>]
    let ``Struct attribute mismatch fires FS3888`` () =
        // Sig as class, impl as struct: boxing/byref semantics flip.
        let sigSrc = """
module M
type R = { X: int }
"""
        let implSrc = """
module M
[<Struct>]
type R = { X: int }
"""
        compileSigImpl sigSrc implSrc
        |> withDiagnosticMessageMatches "Struct"

    [<Fact>]
    let ``RequireQualifiedAccess on nested module: impl-only fires FS3888`` () =
        let sigSrc = """
module M
module Inner =
    val x: int
"""
        let implSrc = """
module M
[<RequireQualifiedAccess>]
module Inner =
    let x = 42
"""
        compileSigImpl sigSrc implSrc
        |> shouldSucceed
        |> withWarningCode 3888
        |> withDiagnosticMessageMatches "RequireQualifiedAccess"

    [<Fact>]
    let ``OptimizeClosureIfNotInlined in sig but not impl raises`` () =
        let sigSrc = """
module M
val inline run: [<InlineIfLambda; OptimizeClosureIfNotInlined>] f: (int -> int -> int) -> x: int -> int
"""
        let implSrc = """
module M
let inline run ([<InlineIfLambda>] f: int -> int -> int) (x: int) = f x x
"""
        fsFromString (fsi sigSrc)
        |> FS
        |> withAdditionalSourceFile (fs implSrc)
        |> asLibrary
        |> withLangVersionPreview
        |> compile
        |> shouldFail
        |> withErrorCode 3917

    [<Literal>]
    let private structSig = """
module Lib
open System.Runtime.CompilerServices
[<Struct>]
type S =
    val X: int
    [<Extension>]
    static member PlusOne: a: int -> int
"""

    [<Literal>]
    let private structImpl = """
module Lib
open System.Runtime.CompilerServices
[<Struct>]
type S =
    val X: int
    [<Extension>]
    static member PlusOne(a: int) : int = a + 1
"""

    [<Literal>]
    let private classSig = """
module Lib
open System.Runtime.CompilerServices
[<Class>]
type C =
    new: unit -> C
    [<Extension>]
    static member PlusOne: a: int -> int
"""

    [<Literal>]
    let private classImpl = """
module Lib
open System.Runtime.CompilerServices
type C() =
    [<Extension>]
    static member PlusOne(a: int) : int = a + 1
"""

    // https://github.com/dotnet/fsharp/issues/21053
    // expectedCode = 0 means no diagnostics; otherwise exactly one diagnostic with that code whose message contains fragment.
    [<Theory>]
    [<InlineData("struct", structSig, structImpl, "10.0", false, 0, "")>]
    [<InlineData("struct", structSig, structImpl, "preview", false, 0, "")>]
    [<InlineData("class", classSig, classImpl, "preview", false, 0, "")>]
    [<InlineData("top-level module", "module Lib\nopen System.Runtime.CompilerServices\n[<Extension>]\nval PlusOne: a: int -> int", "module Lib\nopen System.Runtime.CompilerServices\n[<Extension>]\nlet PlusOne (a: int) = a + 1", "preview", false, 0, "")>]
    [<InlineData("nested module", "module Lib\nopen System.Runtime.CompilerServices\nmodule Ext =\n    [<Extension>]\n    val PlusOne: a: int -> int", "module Lib\nopen System.Runtime.CompilerServices\nmodule Ext =\n    [<Extension>]\n    let PlusOne (a: int) = a + 1", "preview", false, 0, "")>]
    [<InlineData("rec module", "module rec Lib\nopen System.Runtime.CompilerServices\nmodule Ext =\n    [<Extension>]\n    val PlusOne: a: int -> int", "module rec Lib\nopen System.Runtime.CompilerServices\nmodule Ext =\n    [<Extension>]\n    let PlusOne (a: int) = a + 1", "preview", false, 0, "")>]
    [<InlineData("rec group", "module Lib\nopen System.Runtime.CompilerServices\n[<System.Diagnostics.DebuggerTypeProxy(typeof<B>)>]\ntype A =\n    new: unit -> A\nand [<Struct>] B =\n    val X: int\n    [<Extension>]\n    static member PlusOne: a: int -> int", "module Lib\nopen System.Runtime.CompilerServices\n[<System.Diagnostics.DebuggerTypeProxy(typeof<B>)>]\ntype A() = class end\nand [<Struct>] B =\n    val X: int\n    [<Extension>]\n    static member PlusOne(a: int) : int = a + 1", "preview", false, 0, "")>]
    [<InlineData("struct consumer", structSig, structImpl, "preview", true, 0, "")>]
    [<InlineData("class consumer", classSig, classImpl, "preview", true, 0, "")>]
    [<InlineData("explicit on impl, inferred in sig", classSig, "module Lib\nopen System.Runtime.CompilerServices\n[<Extension>]\ntype C() =\n    [<Extension>]\n    static member PlusOne(a: int) : int = a + 1", "preview", false, 0, "")>]
    [<InlineData("member-only mismatch", "module Lib\n[<Struct>]\ntype S =\n    val X: int\n    static member PlusOne: a: int -> int", structImpl, "preview", false, 3888, "on 'PlusOne'")>]
    [<InlineData("user-written on class", "module Lib\n[<Sealed; AbstractClass>]\ntype C =\n    static member M: unit -> int", "module Lib\nopen System.Runtime.CompilerServices\n[<Extension; Sealed; AbstractClass>]\ntype C =\n    static member M() = 1", "preview", false, 3888, "on 'C'")>]
    [<InlineData("user-written on struct sig", "module Lib\nopen System.Runtime.CompilerServices\n[<Struct; Extension>]\ntype S =\n    val X: int\n    [<Extension>]\n    static member PlusOne: a: int -> int", structImpl, "preview", false, 842, "")>]
    let ``Issue_21053_ExtensionMemberSigImpl`` (_case: string, sigSrc: string, implSrc: string, langVersion: string, consume: bool, expectedCode: int, fragment: string) =
        let cUnit =
            fsFromString (fsi sigSrc)
            |> FS
            |> withAdditionalSourceFile (fs implSrc)
            |> withLangVersion langVersion
            |> asLibrary

        if consume then
            FSharp "module Program\nopen Lib\n[<EntryPoint>]\nlet main _ = if (41).PlusOne() = 42 then 0 else 1"
            |> withLangVersion langVersion
            |> withReferences [ cUnit |> withName "Lib" ]
            |> asExe
            |> compileExeAndRun
            |> shouldSucceed
            |> ignore
        else
            let result = cUnit |> compile
            let diagnostics =
                match result with
                | CompilationResult.Success r
                | CompilationResult.Failure r -> r.Diagnostics
            match expectedCode, diagnostics with
            | 0, [] -> ()
            | code, [ d ] when (d.Error = Error code || d.Error = Warning code) && d.Message.Contains fragment -> ()
            | _ -> failwith $"Unexpected diagnostics: %A{diagnostics}"
