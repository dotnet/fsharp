module Diagnostics.InlineArray

open Xunit
open FSharp.Test.Compiler

// [<InlineArray(N)>] structs: generated structural members enumerate declared fields only, so the
// elements the runtime replicates are invisible to them. .NET refuses such types outright
// (ValueType.Equals throws NotSupportedException), so the compiler reports FS3926. That code compiles
// in released language versions, so it is a warning there and an error with --langversion:preview.

let inlineArrayStructuralMessage =
    "Struct types with the 'InlineArray' attribute cannot use generated structural equality, hashing or comparison: only the declared field would be compared, so values that differ in the elements the attribute replicates would compare equal and hash the same. Add 'NoEquality' and 'NoComparison', or implement 'CustomEquality' with 'NoComparison' or 'CustomComparison'."

[<Fact>]
let ``Structural members on an InlineArray struct are a warning`` () =
    FSharp """
module M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4)>]
type Buf4 =
    val mutable Element0: int
"""
    |> ignoreWarnings
    |> compile
    |> shouldSucceed
    |> withWarningCode 3926

[<Fact>]
let ``Structural members on an InlineArray struct are an error with preview`` () =
    FSharp """
module M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4)>]
type Buf4 =
    val mutable Element0: int
"""
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withErrorCode 3926

[<Fact>]
let ``NoEquality and NoComparison on an InlineArray struct compiles`` () =
    FSharp """
module M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4); NoEquality; NoComparison>]
type Buf4 =
    val mutable Element0: int
"""
    |> compile
    |> shouldSucceed

[<Fact>]
let ``NoEquality and NoComparison on an InlineArray struct compiles with preview`` () =
    FSharp """
module M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4); NoEquality; NoComparison>]
type Buf4 =
    val mutable Element0: int
"""
    |> withLangVersionPreview
    |> compile
    |> shouldSucceed

[<Fact>]
let ``CustomEquality and NoComparison on an InlineArray struct compiles`` () =
    FSharp """
module M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4); CustomEquality; NoComparison>]
type Buf4 =
    val mutable Element0: int
    override this.Equals(o: obj) = true
    override this.GetHashCode() = 0
"""
    |> compile
    |> shouldSucceed

// Equality is still generated here, so the diagnostic must still fire: the suppression is per relation.
[<Fact>]
let ``NoComparison alone still generates equality and is a warning`` () =
    FSharp """
module M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4); NoComparison>]
type Buf4 =
    val mutable Element0: int
"""
    |> ignoreWarnings
    |> compile
    |> shouldSucceed
    |> withWarningCode 3926

// A field type without equality means F# generates no members, so there is nothing to diagnose.
[<Fact>]
let ``A field type without equality generates nothing and compiles`` () =
    FSharp """
module M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4); NoEquality; NoComparison>]
type Row4 =
    val mutable Element0: float32

[<Struct; InlineArray(4)>]
type Buf4 =
    val mutable Element0: int -> int
"""
    |> withNoWarn 1178
    |> compile
    |> shouldSucceed

// Byref-like structs never get generated members, so no diagnostic and no impossible advice.
[<Fact>]
let ``A byref-like InlineArray struct compiles`` () =
    FSharp """
module M

open System.Runtime.CompilerServices

[<Struct; IsByRefLike; InlineArray(4)>]
type SpanBuf4 =
    val mutable Element0: int
"""
    |> compile
    |> shouldSucceed

// The .fsi and the .fs each declare the struct, so the check runs in both passes and reports in
// both files: the attribute has to be fixed in both. The other augmentation checks report the same
// way (an [<NoEquality>] without [<NoComparison>] gives FS0378 in each file), so this pins two.
[<Fact>]
let ``A signature-file InlineArray struct reports in both files`` () =
    Fsi """
module M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4)>]
type Buf4 =
    val mutable Element0: int
"""
    |> withAdditionalSourceFile (
        FsSource """
// implementation
module M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4)>]
type Buf4 =
    val mutable Element0: int
"""
    )
    |> ignoreWarnings
    |> compile
    |> shouldSucceed
    |> withDiagnostics
        [
            (Warning 3926, Line 7, Col 6, Line 7, Col 10, inlineArrayStructuralMessage)
            (Warning 3926, Line 8, Col 6, Line 8, Col 10, inlineArrayStructuralMessage)
        ]

// A struct record reaches the generated members through the record path, not the val path.
[<Fact>]
let ``A struct record with the attribute is a warning`` () =
    FSharp """
module M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4)>]
type RecBuf4 = { mutable Element0: int }
"""
    |> ignoreWarnings
    |> compile
    |> shouldSucceed
    |> withWarningCode 3926

[<Fact>]
let ``A struct declared with one field per element is unaffected`` () =
    FSharp """
module M

[<Struct>]
type Four =
    val mutable E0: int
    val mutable E1: int
    val mutable E2: int
    val mutable E3: int
"""
    |> compile
    |> shouldSucceed
