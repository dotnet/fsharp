// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace ErrorMessages

open Xunit
open FSharp.Test.Compiler

module ParserRecoveryHintsTests =

    let private forDoExpected = "Missing 'do' in 'for' expression. Expected 'for <pat> in <expr> do <expr>'."

    let private nullBeforeBar = "Nullable reference types are written '<type> | null', not 'null | <type>'."

    let private nullnessUnavailable =
        "Feature 'nullness checking' is not available in F# 8.0. Please use language version 9.0 or greater."

    let private nullBarBinding = "module M\nlet notAValue: null | string = \"hi\""

    let private nullBarParameter = "module M\nlet getLength (x:  null | string) = x.Length"

    let private nullOrPatterns = """module M
let f (s: string) =
    match s with
    | null | "" -> 0
    | _ -> 1
let g (o: obj) =
    match o with
    | null | :? string -> 0
    | _ -> 1"""

    let private cases =
        dict [
            "2799 for in query without do",
            ("""module M
let x =
    query {
        for i in [|1;2;3|]
        where (i<2)
        select i
    }""",
             [ Error 3123, Line 4, Col 9, Line 4, Col 12, forDoExpected ])

            "2799 for in block without do",
            ("""module M
let f () =
    for i in [|1|]
    printfn "%d" i""",
             [ Error 3123, Line 3, Col 5, Line 3, Col 8, forDoExpected ])

            "12516 member access on integer literal",
            ("""module M
open System.Runtime.CompilerServices
[<Extension>]
type StringExtensions =
    [<Extension>]
    static member A(x: int) = 0
let intExtension = 1.A()
let s = 1.ToString()
let t = 1.Foo'()
let u = 1._foo()""",
             [ Error 3926, Line 7, Col 20, Line 7, Col 23,
               "'1.A' is read as the numeric literal '1.' followed by 'A'. To access a member of an integer literal, put it in parentheses: '(1).A'."
               Error 3926, Line 8, Col 9, Line 8, Col 19,
               "'1.ToString' is read as the numeric literal '1.' followed by 'ToString'. To access a member of an integer literal, put it in parentheses: '(1).ToString'."
               Error 3926, Line 9, Col 9, Line 9, Col 15,
               "'1.Foo'' is read as the numeric literal '1.' followed by 'Foo''. To access a member of an integer literal, put it in parentheses: '(1).Foo''."
               Error 3926, Line 10, Col 9, Line 10, Col 15,
               "'1._foo' is read as the numeric literal '1.' followed by '_foo'. To access a member of an integer literal, put it in parentheses: '(1)._foo'." ])

            "16367 union without equals",
            ("""module M
type TrackIndexOrHardwareTrackIndex
| HardwareTrack of int
| VirtualTrack of string
let after = 1""",
             [ Error 10, Line 3, Col 1, Line 3, Col 2, "Unexpected symbol '|' in type definition. Expected '=' or other token." ])

            "16367 union without equals on one line",
            ("module M\ntype X | A | B\nlet after = 1",
             [ Error 10, Line 2, Col 8, Line 2, Col 9, "Unexpected symbol '|' in type definition. Expected '=' or other token." ])

            "17408 null bar type in binding",
            (nullBarBinding, [ Error 3927, Line 2, Col 16, Line 2, Col 29, nullBeforeBar ])

            "17408 null bar type in parameter",
            (nullBarParameter, [ Error 3927, Line 2, Col 20, Line 2, Col 33, nullBeforeBar ])
        ]

    let caseNames: obj array seq = cases.Keys |> Seq.map (fun name -> [| box name |])

    [<Theory>]
    [<MemberData(nameof caseNames)>]
    let ``Malformed syntax gets a targeted diagnostic and recovers`` (name: string) =
        let source, expected = cases[name]

        FSharp source
        |> withOptions [ "--checknulls+"; "--langversion:preview" ]
        |> typecheck
        |> shouldFail
        |> withDiagnostics expected

    let private controlCases =
        dict [
            "17408 null bar type in binding, langversion 8",
            (nullBarBinding, [ "--langversion:8.0" ], [ Error 3350, Line 2, Col 16, Line 2, Col 29, nullnessUnavailable ])

            "17408 null bar type in parameter, langversion 8",
            (nullBarParameter, [ "--langversion:8.0" ], [ Error 3350, Line 2, Col 20, Line 2, Col 33, nullnessUnavailable ])

            "17408 null or-patterns, nullness on",
            (nullOrPatterns, [ "--checknulls+"; "--langversion:preview" ],
             [ Warning 3261, Line 4, Col 7, Line 4, Col 11, "Nullness warning: The type 'string' does not support 'null'."
               Warning 3261, Line 8, Col 7, Line 8, Col 11, "Nullness warning: The type 'obj' does not support 'null'." ])

            "17408 null or-patterns, langversion 8",
            (nullOrPatterns, [ "--langversion:8.0" ], [])

            "16367 identifier after type name is not taken as a union case",
            ("module M\ntype T x\nlet after = 1", [],
             [ Error 10, Line 2, Col 8, Line 2, Col 9, "Unexpected identifier in type definition. Expected '=' or other token."
               Error 10, Line 3, Col 1, Line 3, Col 14, "Incomplete structured construct at or before this point in implementation file" ])
        ]

    let controlCaseNames: obj array seq = controlCases.Keys |> Seq.map (fun name -> [| box name |])

    [<Theory>]
    [<MemberData(nameof controlCaseNames)>]
    let ``Valid syntax and older language versions get the expected diagnostics`` (name: string) =
        let source, options, expected = controlCases[name]

        FSharp source
        |> withOptions options
        |> typecheck
        |> withDiagnostics expected
