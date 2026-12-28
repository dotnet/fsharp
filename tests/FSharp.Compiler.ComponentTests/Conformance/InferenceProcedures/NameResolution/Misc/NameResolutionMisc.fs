// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Conformance.InferenceProcedures

open Xunit
open FSharp.Test
open FSharp.Test.Compiler

module NameResolutionMisc =

    // Regression for https://github.com/dotnet/fsharp/issues/20892
    let private globalTypeLibrary =
        CSharp """
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Friend")]
internal class id { public id() {} }
"""
        |> withName "GlobalTypeLibrary"

    [<Fact>]
    let ``Inaccessible global type does not shadow Operators.id`` () =
        FSharp """
module Consumer
let xs = [ Some 1; None; Some 3 ] |> Seq.choose id |> Seq.toList
"""
        |> withReferences [ globalTypeLibrary ]
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Friend assembly can construct an internal global type`` () =
        FSharp """
module Consumer
let private instance : id = id()
"""
        |> withName "Friend"
        |> withReferences [ globalTypeLibrary ]
        |> compile
        |> shouldSucceed

    // SOURCE=E-DuplicateTypes01.fs
    // This test has a hyphenated filename which causes module naming issues
    // The test expects error 37 for duplicate type definition
    [<Fact(Skip = "Hyphenated filename causes module naming issues in test infrastructure")>]
    let ``E_DuplicateTypes01_fs`` () = ()

    // SOURCE=E_ClashingIdentifiersDU01.fs SCFLAGS="--test:ErrorRanges"
    [<Theory; FileInlineData("E_ClashingIdentifiersDU01.fs")>]
    let ``E_ClashingIdentifiersDU01_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> withOptions ["--test:ErrorRanges"]
        |> typecheck
        |> shouldFail
        |> withErrorCode 23
        |> ignore

    // SOURCE=E_ClashingIdentifiersDU02.fs SCFLAGS="--test:ErrorRanges"
    [<Theory; FileInlineData("E_ClashingIdentifiersDU02.fs")>]
    let ``E_ClashingIdentifiersDU02_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> withOptions ["--test:ErrorRanges"]
        |> typecheck
        |> shouldFail
        |> withErrorCode 812
        |> ignore

    // SOURCE=recordlabels.fs
    [<Theory; FileInlineData("recordlabels.fs")>]
    let ``recordlabels_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> typecheck
        |> shouldSucceed

    // SOURCE=RecordInference01.fs
    [<Theory; FileInlineData("RecordInference01.fs")>]
    let ``RecordInference01_fs`` compilation =
        compilation
        |> getCompilation
        |> asExe
        |> typecheck
        |> shouldSucceed

    // SOURCE=NoPartiallyQualifiedPathWarning01.fsx SCFLAGS="--warnaserror+" FSIMODE=EXEC COMPILE_ONLY=1
    // This test uses #load directive in FSI which is complex to migrate - skip
    [<Fact(Skip = "Uses FSI #load directive which is not supported in ComponentTests")>]
    let ``NoPartiallyQualifiedPathWarning01_fsx`` () = ()
