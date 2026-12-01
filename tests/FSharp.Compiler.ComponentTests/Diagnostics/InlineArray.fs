module Diagnostics.InlineArray

open Xunit
open FSharp.Test.Compiler

// [<InlineArray(N)>] structs: generated structural members enumerate declared fields only, so the
// elements the runtime replicates are invisible to them. .NET refuses such types outright
// (ValueType.Equals throws NotSupportedException), so the compiler reports FS3926. That code compiles
// in released language versions, so it is a warning there and an error with --langversion:preview.

let inlineArrayStructuralMessage =
    "Struct types with the 'InlineArray' attribute cannot use generated structural equality, hashing or comparison: only the declared field would be compared, so values that differ in the elements the attribute replicates would compare equal and hash the same. Add 'NoEquality' and 'NoComparison', or implement 'CustomEquality' with 'NoComparison' or 'CustomComparison'."

// net472 has no System.Runtime.CompilerServices.InlineArrayAttribute. The compiler recognises the
// attribute by full name, so a local copy exercises the same check on that framework.
let inlineArrayAttribute = """
namespace System.Runtime.CompilerServices

[<System.AttributeUsage(System.AttributeTargets.Struct)>]
type InlineArrayAttribute(length: int) =
    inherit System.Attribute()
"""

let buf4 = inlineArrayAttribute + """
namespace M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4)>]
type Buf4 =
    val mutable Element0: int
"""

[<Fact>]
let ``Structural members on an InlineArray struct are a warning`` () =
    FSharp buf4
    |> ignoreWarnings
    |> compile
    |> shouldSucceed
    |> withSingleDiagnostic (Warning 3926, Line 13, Col 6, Line 13, Col 10, inlineArrayStructuralMessage)

[<Fact>]
let ``Structural members on an InlineArray struct are an error with preview`` () =
    FSharp buf4
    |> withLangVersionPreview
    |> compile
    |> shouldFail
    |> withSingleDiagnostic (Error 3926, Line 13, Col 6, Line 13, Col 10, inlineArrayStructuralMessage)

[<Fact>]
let ``The preview error can be turned back into a warning`` () =
    FSharp buf4
    |> withLangVersionPreview
    |> withOptions ["--disableLanguageFeature:ErrorOnInlineArrayGeneratedMembers"]
    |> ignoreWarnings
    |> compile
    |> shouldSucceed
    |> withSingleDiagnostic (Warning 3926, Line 13, Col 6, Line 13, Col 10, inlineArrayStructuralMessage)

// Warnings are suppressible, so a user who does not care about the members can silence the diagnostic.
[<Fact>]
let ``--nowarn:3926 suppresses the warning`` () =
    FSharp buf4
    |> withNoWarn 3926
    |> compile
    |> shouldSucceed

[<Fact>]
let ``--warnaserror:3926 turns the warning into an error`` () =
    FSharp buf4
    |> withOptions ["--warnaserror:3926"]
    |> compile
    |> shouldFail
    |> withSingleDiagnostic (Error 3926, Line 13, Col 6, Line 13, Col 10, inlineArrayStructuralMessage)

[<Fact>]
let ``NoEquality and NoComparison on an InlineArray struct compiles`` () =
    FSharp (
        inlineArrayAttribute
        + """
namespace M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4); NoEquality; NoComparison>]
type Buf4 =
    val mutable Element0: int
"""
    )
    |> compile
    |> shouldSucceed

[<Fact>]
let ``NoEquality and NoComparison on an InlineArray struct compiles with preview`` () =
    FSharp (
        inlineArrayAttribute
        + """
namespace M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4); NoEquality; NoComparison>]
type Buf4 =
    val mutable Element0: int
"""
    )
    |> withLangVersionPreview
    |> compile
    |> shouldSucceed

[<Fact>]
let ``CustomEquality and NoComparison on an InlineArray struct compiles`` () =
    FSharp (
        inlineArrayAttribute
        + """
namespace M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4); CustomEquality; NoComparison>]
type Buf4 =
    val mutable Element0: int
    override this.Equals(o: obj) = true
    override this.GetHashCode() = 0
"""
    )
    |> compile
    |> shouldSucceed

// Equality is still generated here, so the diagnostic must still fire: the suppression is per relation.
[<Fact>]
let ``NoComparison alone still generates equality and is a warning`` () =
    FSharp (
        inlineArrayAttribute
        + """
namespace M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4); NoComparison>]
type Buf4 =
    val mutable Element0: int
"""
    )
    |> ignoreWarnings
    |> compile
    |> shouldSucceed
    |> withSingleDiagnostic (Warning 3926, Line 13, Col 6, Line 13, Col 10, inlineArrayStructuralMessage)

// A field type without equality means F# generates no members, so there is nothing to diagnose.
[<Fact>]
let ``A field type without equality generates nothing and compiles`` () =
    FSharp (
        inlineArrayAttribute
        + """
namespace M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4); NoEquality; NoComparison>]
type Row4 =
    val mutable Element0: float32

[<Struct; InlineArray(4)>]
type Buf4 =
    val mutable Element0: int -> int
"""
    )
    |> withNoWarn 1178
    |> compile
    |> shouldSucceed

// Byref-like structs never get generated members, so no diagnostic and no impossible advice.
[<Fact>]
let ``A byref-like InlineArray struct compiles`` () =
    FSharp (
        inlineArrayAttribute
        + """
namespace M

open System.Runtime.CompilerServices

[<Struct; IsByRefLike; InlineArray(4)>]
type SpanBuf4 =
    val mutable Element0: int
"""
    )
    |> compile
    |> shouldSucceed

// The .fsi and the .fs each declare the struct, so the check runs in both passes and reports in
// both files: the attribute has to be fixed in both. The other augmentation checks report the same
// way (an [<NoEquality>] without [<NoComparison>] gives FS0378 in each file), so this pins two.
// The polyfill lives in the signature, so it is written in signature syntax there and in
// implementation syntax in the .fs. The .fs keeps its struct on a distinct line because the harness
// deduplicates identical ranges across files.
[<Fact>]
let ``A signature-file InlineArray struct reports in both files`` () =
    Fsi """namespace System.Runtime.CompilerServices

[<System.AttributeUsage(System.AttributeTargets.Struct)>]
type InlineArrayAttribute =
    inherit System.Attribute
    new: length: int -> InlineArrayAttribute

namespace M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4)>]
type Buf4 =
    val mutable Element0: int
"""
    |> withAdditionalSourceFile (
        FsSource """// implementation

namespace System.Runtime.CompilerServices

[<System.AttributeUsage(System.AttributeTargets.Struct)>]
type InlineArrayAttribute(length: int) =
    inherit System.Attribute()

namespace M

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
            (Warning 3926, Line 13, Col 6, Line 13, Col 10, inlineArrayStructuralMessage)
            (Warning 3926, Line 14, Col 6, Line 14, Col 10, inlineArrayStructuralMessage)
        ]

// A struct record reaches the generated members through the record path, not the val path.
[<Fact>]
let ``A struct record with the attribute is a warning`` () =
    FSharp (
        inlineArrayAttribute
        + """
namespace M

open System.Runtime.CompilerServices

[<Struct; InlineArray(4)>]
type RecBuf4 = { mutable Element0: int }
"""
    )
    |> ignoreWarnings
    |> compile
    |> shouldSucceed
    |> withSingleDiagnostic (Warning 3926, Line 13, Col 6, Line 13, Col 13, inlineArrayStructuralMessage)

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
