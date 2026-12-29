// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Debugger

open Xunit
open FSharp.Test.Compiler
open System
open System.IO
open System.Reflection.Metadata
open FSharp.Test

module PortablePdbs =

    [<Fact>]
    let ``Valid Portable PDBs are produced by compiler`` () =
        FSharp """namespace UserNamespace
// Below, comments show where do we expect sequence points ranges to be.
open System

module Foo =
    let getcwd () = Environment.CurrentDirectory
// (6,21)-(6,49) -  ^                           ^
    let _getcwd2 () =    ignore
// (8,26)-(8,32) -       ^     ^

namespace UserNamespace2

open System.IO

module Bar =
    let baz _ =    ()
// (16,20)-(16,22) ^ ^
open System.Collections.Generic

module Baz = 
    let aiou _ =   ()
// (21,20)-(21,22) ^ ^
        """
        |> asLibrary
        |> withPortablePdb
        |> compile
        |> shouldSucceed
        |> verifyPdb [
            VerifyImportScopes [
                [
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft.FSharp" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft.FSharp.Collections" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft.FSharp.Control" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft.FSharp.Core" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "System" }
                ]
                [
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft.FSharp" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft.FSharp.Collections" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft.FSharp.Control" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft.FSharp.Core" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "System.IO" }
                ]
                [
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft.FSharp" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft.FSharp.Collections" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft.FSharp.Control" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "Microsoft.FSharp.Core" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "System.Collections.Generic" }
                    { Kind = ImportDefinitionKind.ImportNamespace; Name = "System.IO" }
                ]
            ]
            VerifySequencePoints [
                Line 6, Col 21, Line 6, Col 49
                Line 8, Col 26, Line 8, Col 32
                Line 16, Col 20, Line 16, Col 22
                Line 21, Col 20, Line 21, Col 22
            ]
            VerifyDocuments [ "test.fs" ]
        ]

    [<Fact>]
    let ``Portable PDBs contain signature files`` () =

        let compilation =
            Fsi """
namespace Foo

module M =
   val f: unit -> int
        """
        compilation
        |> withAdditionalSourceFile (FsSource """
namespace Foo

module M =
   let f () = 1
        """)
        |> asLibrary
        |> withPortablePdb
        |> compile
        |> shouldSucceed
        |> verifyPdb [ VerifyDocuments [ "test.fsi"; "test.fs" ] ]

    let private hidden document = document, Line 0xfeefee, Col 0, Line 0xfeefee, Col 0

    [<Fact>]
    let ``Sequence points after a line directive are in the directive's document`` () =
        FSharp """
module Test

let control (x: int) =
    let a = x + 1
    let b = a * 2
    a + b

let mixed (x: int) =
#line 20 "A.fs"
    let a = x + 1
#line 30 "B.fs"
    let b = if a > 0 then a * 2 else a - 1
#line 22 "A.fs"
    let c = b - 3
    c
        """
        |> asLibrary
        |> withNoOptimize
        |> withPortablePdb
        |> compile
        |> shouldSucceed
        |> verifyPdb [
            VerifyMethodSequencePointDocuments("control", [
                "test.fs", Line 5, Col 5, Line 5, Col 18
                "test.fs", Line 6, Col 5, Line 6, Col 18
                "test.fs", Line 7, Col 5, Line 7, Col 10
            ])
            // A hidden point has no source position, so it stays in the document of the point before it.
            VerifyMethodSequencePointDocuments("mixed", [
                "A.fs", Line 20, Col 5, Line 20, Col 18
                "B.fs", Line 30, Col 13, Line 30, Col 26
                "B.fs", Line 30, Col 27, Line 30, Col 32
                hidden "B.fs"
                "B.fs", Line 30, Col 38, Line 30, Col 43
                hidden "B.fs"
                "A.fs", Line 22, Col 5, Line 22, Col 18
                "A.fs", Line 23, Col 5, Line 23, Col 6
            ])
        ]

    [<Fact>]
    let ``Visible sequence points of a module initializer refer to the implementation file`` () =
        // With --realsig-, the compiler's default, the initializer starts with a hidden point in the
        // signature file's document. The point after it must still be in the implementation file.
        Fsi """
module Lib

val getLabel: (int -> string)
        """
        |> withAdditionalSourceFile (FsSource """
module Lib

let private remember (f: int -> string) = fun x -> f x

let getLabel =
    let factory (x: int) =
        if x > 0 then "positive" else "other"

    remember factory
        """)
        |> asLibrary
        |> withNoOptimize
        |> withRealInternalSignatureOff
        |> withPortablePdb
        |> compile
        |> shouldSucceed
        |> verifyPdb [
            VerifyMethodSequencePointDocuments(".cctor", [
                hidden "test.fsi"
                "test.fs", Line 10, Col 5, Line 10, Col 21
            ])
        ]
