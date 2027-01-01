module FSharp.Compiler.ComponentTests.Signatures.ImpliedSignatureHashTests

open Xunit
open FSharp.Test
open FSharp.Test.Compiler



[<Theory>]

[<InlineDataAttribute("PrivateModuleAdded",
(*BEFORE*)"""module MyTest
type MyRecord = {X:string}"""
(*AFTER*),"""module MyTest
type MyRecord = {X:string}
module private PrivateInnerModule = 
    let private add a b = a + b""")>]

[<InlineData("Adding a private let binding",
(*BEFORE*)"""module Foo
let a b = b - 1
"""
(*AFTER*),"""module Foo
let a b = b - 1
let private c = 'd'   """)>]

[<InlineDataAttribute("NestedPrivateModuleAdded",
(*BEFORE*)"""module MyTest
type MyRecord = {X:string}
module InnerModule = 
    let xxx = 42"""
(*AFTER*),"""module MyTest
type MyRecord = {X:string}
module InnerModule = 
    let xxx = 42
    module private PrivateInnerMostModule = 
        let add a b = a + b""")>]

[<InlineDataAttribute("EmptyNonPrivateChildModule",
(*BEFORE*)"""module MyTest
type MyRecord = {X:string}"""
(*AFTER*),"""module MyTest
type MyRecord = {X:string}
module  PublicInnerModule = 
    let private add a b = a + b""")>]

[<InlineDataAttribute("TyparTypingStyle",
(*BEFORE*)"""module MyTest
type MyRecord = {X:int seq}"""
(*AFTER*),"""module MyTest
open System
type MyRecord = {X:seq<int> }""")>]

[<InlineDataAttribute("OpenSystemAdded",
(*BEFORE*)"""module MyTest
type MyRecord = {X:System.IDisposable}"""
(*AFTER*),"""module MyTest
open System
type MyRecord = {X:IDisposable}""")>]

[<InlineDataAttribute("RecModuleWithDoNothing",
(*BEFORE*)"""module rec Foobar"""
(*AFTER*),"""module rec Foobar
do () """)>]


[<InlineDataAttribute("DoActionAddedToRecModule",
(*BEFORE*)"""module MyTest
type MyRecord = {X:string}"""
(*AFTER*),"""module MyTest
type MyRecord = {X:string}
do printfn "Hello" """)>]

[<InlineDataAttribute("NothingChanged",
(*BEFORE*)"""module MyTest
type MyRecord = {X:string}"""
(*AFTER*),"""module MyTest
type MyRecord = {X:string}""")>]

[<InlineDataAttribute("ClassKeywordAdded",
(*BEFORE*)"""module Core_access    
type MyClassPropertyGetters =     
    class
        member      x.AnyKindOfProperty= 12   
    end"""
(*AFTER*),"""module Core_access    
type MyClassPropertyGetters =     
    member      x.AnyKindOfProperty= 12   """)>]

[<InlineDataAttribute("TypeAliasUsed",
(*BEFORE*)"""module MyTest
type MyRecord = {X:string}"""
(*AFTER*),"""module MyTest
type MyRecord = {X:System.String}""")>]

[<InlineDataAttribute("CustomTypeAliasUsed",
(*BEFORE*)"""module MyTest
type MyString = string
type MyRecord = {X:string}"""
(*AFTER*),"""module MyTest
type MyString = string
type MyRecord = {X:MyString}""")>]


[<InlineDataAttribute("PrivateBindingAdded",
(*BEFORE*)"""module MyTest
type MyRecord = {X:string}"""
(*AFTER*),"""module MyTest
type MyRecord = {X:string}
let private getValue() = 42""")>]

[<InlineDataAttribute("FunctionAnnotated",
(*BEFORE*)"""module MyTest
type MyRecord = {X:string}
let processRecord myRec = myRec.X"""
(*AFTER*),"""module MyTest
type MyRecord = {X:string}
let processRecord (myRec:MyRecord) = myRec.X""")>]

[<InlineDataAttribute("EnumReordered",
(*BEFORE*)"""module MyTest
type MyEnum = 
    | A = 0
    | B = 1"""
(*AFTER*),"""module MyTest
type MyEnum = 
    | B = 1
    | A = 0""")>]

[<InlineDataAttribute("QuotationExpressionChanged",
(*BEFORE*)"""module MyTest
let foo () = <@ 2 + 2 @>"""
(*AFTER*),"""module MyTest
let foo () = <@ 2 + 3 @>""")>]

[<InlineDataAttribute("ValueOfBinding",
(*BEFORE*)"""module MyTest
let myVal = 42"""
(*AFTER*),"""module MyTest
let myVal = -1""")>]

[<InlineDataAttribute("SRTP_Reordered",
(*BEFORE*)"""module MyTest
let inline mySRTPFunc<'a when 'a:(static member Zero: unit -> int) and 'a:(static member One: unit -> int)> () = 'a.Zero() + 'a.One()"""
(*AFTER*),"""module MyTest
let inline mySRTPFunc<'a when 'a:(static member One: unit -> int) and 'a:(static member Zero: unit -> int)> () = 'a.Zero() + 'a.One()""")>]

[<InlineDataAttribute("ReturnTypeReplacedWithObjectExpression",
(*BEFORE*)"""module MyTest
let domeSomething() : System.IDisposable = failwith "TODO" """
(*AFTER*),"""module MyTest
let domeSomething() = { new System.IDisposable with member x.Dispose() = () }  """)>]

[<InlineDataAttribute("PrivateFieldRenamed",
(*BEFORE*)"""module StructPrivateField =
    [<Struct>]
    [<NoComparison;NoEquality>]
    type C =
        [<DefaultValue>]
        val mutable private goo : byte []        
        member this.P with set(x) = this.goo <- x """
(*AFTER*),"""module StructPrivateField =
    [<Struct>]
    [<NoComparison;NoEquality>]
    type C =
        [<DefaultValue>]
        val mutable private boo : byte []        
        member this.P with set(x) = this.boo <- x  """)>]

[<InlineDataAttribute("PrivateRecordRepresentationFieldsReordered",
(*BEFORE*)"""module MyTest
type R = private { A: int; B: int }"""
(*AFTER*),"""module MyTest
type R = private { B: int; A: int }""")>]

[<InlineDataAttribute("AttributesReordered",
(*BEFORE*)"""module MyTest
[<System.Obsolete; System.CLSCompliant(true)>]
let f () = 1"""
(*AFTER*),"""module MyTest
[<System.CLSCompliant(true); System.Obsolete>]
let f () = 1""")>]

let ``Hash should be stable for`` (change:string,codeBefore:string,codeAfter:string) =
    let hashBefore = Fs codeBefore |> getImpliedSignatureHash
    let hashAfter = Fs codeAfter |> getImpliedSignatureHash


    Assert.True((hashBefore = hashAfter), userMessage = change.ToString())




[<InlineDataAttribute("ChildModuleAdded",
(*BEFORE*)"""module MyTest
type MyRecord = {X:string}"""
(*AFTER*),"""module MyTest
type MyRecord = {X:string}
module  PrivateInnerModule = 
    let add a b = a + b""")>]

[<InlineDataAttribute("FunctionSpecialized",
(*BEFORE*)"""module MyTest
let inline add a b = a + b"""
(*AFTER*),"""module MyTest
let inline add (a:int) (b:int) = a + b""")>]

[<InlineDataAttribute("FsharpPrefixedNamespace",
(*BEFORE*)"""module FSharp.MyLib.MyModule
let add a b = a + b """
(*AFTER*),"""module MyLib.MyModule
let add a b = a + b""")>]

[<InlineDataAttribute("StringTurnedLiteral",
(*BEFORE*)"""module MyTest
let A = "A" """
(*AFTER*),"""module MyTest
[<Literal>]
let A = "A" """)>]

[<InlineDataAttribute("NoComparisonAdded",
(*BEFORE*)"""module MyTest
type MyRecord = {X:string} """
(*AFTER*),"""module MyTest
[<NoComparison>]
type MyRecord = {X:string} """)>]

[<InlineDataAttribute("CurryChangedToTuple",
(*BEFORE*)"""module MyTest
let inline add a b = a + b"""
(*AFTER*),"""module MyTest
let inline add (a,b) = a + b""")>]

[<InlineDataAttribute("SRTP_Condition_Added",
(*BEFORE*)"""module MyTest
let inline mySRTPFunc<'a when 'a:(static member Zero: unit -> int)> () = 'a.Zero() + 'a.Zero()"""
(*AFTER*),"""module MyTest
let inline mySRTPFunc<'a when 'a:(static member One: unit -> int) and 'a:(static member Zero: unit -> int)> () = 'a.Zero() + 'a.One()""")>]

[<InlineDataAttribute("SRTP_Member_Renamed",
(*BEFORE*)"""module MyTest
let inline mySRTPFunc<'a when 'a:(static member Zero: unit -> int)> () = 'a.Zero() + 'a.Zero()"""
(*AFTER*),"""module MyTest
let inline mySRTPFunc<'a when 'a:(static member One: unit -> int)> () = 'a.One() + 'a.One()""")>]

[<InlineDataAttribute("SRTP_Type_Changed",
(*BEFORE*)"""module MyTest
let inline mySRTPFunc<'a when 'a:(static member Zero: unit -> int)> () = 'a.Zero() + 'a.Zero()"""
(*AFTER*),"""module MyTest
let inline mySRTPFunc<'a when 'a:(static member Zero: unit -> byte)> () = 'a.Zero() + 'a.Zero()""")>]

[<InlineDataAttribute("QuotationTypeChanged",
(*BEFORE*)"""module MyTest
let foo () = <@ 2 @>"""
(*AFTER*),"""module MyTest
let foo () = <@ false @>""")>]

[<InlineDataAttribute("UnionReordered",
(*BEFORE*)"""module MyTest
type MyDU = 
    | A 
    | B """
(*AFTER*),"""module MyTest
type MyDU = 
    | B 
    | A """)>]

[<InlineDataAttribute("UnionTurnedStruct",
(*BEFORE*)"""module MyTest
type MyDU = 
    | A 
    | B """
(*AFTER*),"""module MyTest
[<Struct>]
type MyDU = 
    | A 
    | B """)>]

[<InlineDataAttribute("OrderOfGenericFuncTypars",
(*BEFORE*)"""module MyTest
let f<'a, 'b> 
    (x: 'b)
    (y: 'a)
    = printfn "%A %A" x y  """
(*AFTER*),"""module MyTest
let f<'b, 'a> 
    (x: 'b)
    (y: 'a)
    = printfn "%A %A" x y  """)>]

[<InlineDataAttribute("AttributeOfFuncArg",
(*BEFORE*)"""module Foo

type BAttribute() =
    inherit System.Attribute()

let a (c: int) : int = 0  """
(*AFTER*),"""module Foo

type BAttribute() =
    inherit System.Attribute()

let a ([<B>] c: int) : int = 0  """)>]

[<InlineDataAttribute("UnitsOfMeasureChanged",
(*BEFORE*)"""module MyTest
[<Measure>] type kg
[<Measure>] type m
type MyRecord = { Mass: int<kg> }"""
(*AFTER*),"""module MyTest
[<Measure>] type kg
[<Measure>] type m
type MyRecord = { Mass: int<m> }""")>]

[<InlineDataAttribute("RecordFieldsReordered",
(*BEFORE*)"""module MyTest
type P = { A: int; B: int }"""
(*AFTER*),"""module MyTest
type P = { B: int; A: int }""")>]

[<InlineDataAttribute("StructRecordFieldsReordered",
(*BEFORE*)"""module MyTest
[<Struct>]
type P = { A: int; B: int }"""
(*AFTER*),"""module MyTest
[<Struct>]
type P = { B: int; A: int }""")>]

[<InlineDataAttribute("ExceptionFieldsReordered",
(*BEFORE*)"""module MyTest
exception E of A: int * B: int"""
(*AFTER*),"""module MyTest
exception E of B: int * A: int""")>]

[<InlineDataAttribute("AttributePositionalArgChanged",
(*BEFORE*)"""module MyTest
[<System.Obsolete("m", false)>]
let f () = 42"""
(*AFTER*),"""module MyTest
[<System.Obsolete("m", true)>]
let f () = 42""")>]

[<InlineDataAttribute("AttributeNamedArgChanged",
(*BEFORE*)"""module MyTest
[<System.Diagnostics.DebuggerDisplay("x", Name = "a")>]
type T() = class end"""
(*AFTER*),"""module MyTest
[<System.Diagnostics.DebuggerDisplay("x", Name = "b")>]
type T() = class end""")>]

[<InlineDataAttribute("CompiledNameOfFunctionChanged",
(*BEFORE*)"""module MyTest
[<CompiledName("A")>]
let f (x: int) = x"""
(*AFTER*),"""module MyTest
[<CompiledName("B")>]
let f (x: int) = x""")>]

[<InlineDataAttribute("CompiledNameOfMethodChanged",
(*BEFORE*)"""module MyTest
type T() =
    [<CompiledName("A")>]
    member _.M(x: int) = x"""
(*AFTER*),"""module MyTest
type T() =
    [<CompiledName("B")>]
    member _.M(x: int) = x""")>]

[<InlineDataAttribute("DefaultParameterValueChanged",
(*BEFORE*)"""module MyTest
open System.Runtime.InteropServices
type T() =
    member _.M([<Optional; DefaultParameterValue(1)>] x: int) = x"""
(*AFTER*),"""module MyTest
open System.Runtime.InteropServices
type T() =
    member _.M([<Optional; DefaultParameterValue(2)>] x: int) = x""")>]

[<InlineDataAttribute("AttributeArrayArgChanged",
(*BEFORE*)"""module MyTest
type AAttribute(xs: int[]) = inherit System.Attribute()
[<A([| 1 |])>]
let f () = 1"""
(*AFTER*),"""module MyTest
type AAttribute(xs: int[]) = inherit System.Attribute()
[<A([| 2 |])>]
let f () = 1""")>]

[<InlineDataAttribute("AttributeTypeofArgChanged",
(*BEFORE*)"""module MyTest
type AAttribute(t: System.Type) = inherit System.Attribute()
[<A(typeof<int>)>]
let f () = 1"""
(*AFTER*),"""module MyTest
type AAttribute(t: System.Type) = inherit System.Attribute()
[<A(typeof<string>)>]
let f () = 1""")>]

[<InlineDataAttribute("AttributeTypeofPrivateAbbreviationChanged",
(*BEFORE*)"""module MyTest
type private A = int
type MyAttr(t: System.Type) = inherit System.Attribute()
[<MyAttr(typeof<A>)>]
let f (x: int) = x"""
(*AFTER*),"""module MyTest
type private A = string
type MyAttr(t: System.Type) = inherit System.Attribute()
[<MyAttr(typeof<A>)>]
let f (x: int) = x""")>]

[<InlineDataAttribute("AttributeEnumArgChanged",
(*BEFORE*)"""module MyTest
[<System.AttributeUsage(System.AttributeTargets.Class)>]
type AAttribute() = inherit System.Attribute()"""
(*AFTER*),"""module MyTest
[<System.AttributeUsage(System.AttributeTargets.Method)>]
type AAttribute() = inherit System.Attribute()""")>]

[<InlineDataAttribute("SameAttributeAppliedTwice",
(*BEFORE*)"""module MyTest
[<System.AttributeUsage(System.AttributeTargets.All, AllowMultiple = true)>]
type AAttribute() = inherit System.Attribute()
let f () = 1"""
(*AFTER*),"""module MyTest
[<System.AttributeUsage(System.AttributeTargets.All, AllowMultiple = true)>]
type AAttribute() = inherit System.Attribute()
[<A; A>]
let f () = 1""")>]

[<InlineDataAttribute("ReturnAttributeAdded",
(*BEFORE*)"""module MyTest
type AAttribute() = inherit System.Attribute()
let f () : int = 1"""
(*AFTER*),"""module MyTest
type AAttribute() = inherit System.Attribute()
let f () : [<return: A>] int = 1""")>]

[<InlineDataAttribute("MemberReturnAttributeAdded",
(*BEFORE*)"""module MyTest
type AAttribute() = inherit System.Attribute()
type T() =
    member _.M() : int = 1"""
(*AFTER*),"""module MyTest
type AAttribute() = inherit System.Attribute()
type T() =
    member _.M() : [<return: A>] int = 1""")>]

[<InlineDataAttribute("AttributeMovedFromFunctionToReturn",
(*BEFORE*)"""module MyTest
type AAttribute() = inherit System.Attribute()
[<A>]
let f () : int = 1"""
(*AFTER*),"""module MyTest
type AAttribute() = inherit System.Attribute()
let f () : [<return: A>] int = 1""")>]

[<InlineDataAttribute("AttributeMovedFromMemberToReturn",
(*BEFORE*)"""module MyTest
type AAttribute() = inherit System.Attribute()
type T() =
    [<A>]
    member _.M() : int = 1"""
(*AFTER*),"""module MyTest
type AAttribute() = inherit System.Attribute()
type T() =
    member _.M() : [<return: A>] int = 1""")>]

[<InlineDataAttribute("RecordFieldAttributeArgChanged",
(*BEFORE*)"""module MyTest
type AAttribute(s: string) = inherit System.Attribute()
type R = { [<A("x")>] X: int }"""
(*AFTER*),"""module MyTest
type AAttribute(s: string) = inherit System.Attribute()
type R = { [<A("y")>] X: int }""")>]

[<InlineDataAttribute("UnionCaseAttributeArgChanged",
(*BEFORE*)"""module MyTest
type AAttribute(s: string) = inherit System.Attribute()
type U = | [<A("x")>] C"""
(*AFTER*),"""module MyTest
type AAttribute(s: string) = inherit System.Attribute()
type U = | [<A("y")>] C""")>]

[<InlineDataAttribute("EnumMemberAttributeAdded",
(*BEFORE*)"""module MyTest
type E =
    | One = 1"""
(*AFTER*),"""module MyTest
type E =
    | [<System.Obsolete>] One = 1""")>]

[<InlineDataAttribute("EnumValueChanged",
(*BEFORE*)"""module MyTest
type E =
    | One = 1"""
(*AFTER*),"""module MyTest
type E =
    | One = 2""")>]

[<InlineDataAttribute("EnumValuesSwapped",
(*BEFORE*)"""module MyTest
type E =
    | A = 1
    | B = 2"""
(*AFTER*),"""module MyTest
type E =
    | A = 2
    | B = 1""")>]

[<InlineDataAttribute("EnumUnderlyingTypeChanged",
(*BEFORE*)"""module MyTest
type E =
    | A = 1"""
(*AFTER*),"""module MyTest
type E =
    | A = 1uy""")>]

[<InlineDataAttribute("Int64LiteralChanged",
(*BEFORE*)"""module MyTest
[<Literal>]
let L = 0L"""
(*AFTER*),"""module MyTest
[<Literal>]
let L = 4294967297L""")>]

[<InlineDataAttribute("Int64LiteralNegated",
(*BEFORE*)"""module MyTest
[<Literal>]
let L = 0L"""
(*AFTER*),"""module MyTest
[<Literal>]
let L = -1L""")>]

[<InlineDataAttribute("UInt64LiteralChanged",
(*BEFORE*)"""module MyTest
[<Literal>]
let L = 0UL"""
(*AFTER*),"""module MyTest
[<Literal>]
let L = 4294967297UL""")>]

[<InlineDataAttribute("DoubleLiteralNegativeZero",
(*BEFORE*)"""module MyTest
[<Literal>]
let L = 0.0"""
(*AFTER*),"""module MyTest
[<Literal>]
let L = -0.0""")>]

[<InlineDataAttribute("DecimalLiteralScaleChanged",
(*BEFORE*)"""module MyTest
[<Literal>]
let L = 1.0M"""
(*AFTER*),"""module MyTest
[<Literal>]
let L = 1.00M""")>]

[<InlineDataAttribute("DelegateParameterNamesSwapped",
(*BEFORE*)"""module MyTest
type D = delegate of a: int * b: int -> int"""
(*AFTER*),"""module MyTest
type D = delegate of b: int * a: int -> int""")>]

[<InlineDataAttribute("MarkerInterfaceAddedToRecord",
(*BEFORE*)"""module MyTest
type IM = interface end
type R = { X: int }"""
(*AFTER*),"""module MyTest
type IM = interface end
type R =
    { X: int }
    interface IM""")>]

[<InlineDataAttribute("MarkerInterfaceAddedToUnion",
(*BEFORE*)"""module MyTest
type IM = interface end
type U = | C"""
(*AFTER*),"""module MyTest
type IM = interface end
type U =
    | C
    interface IM""")>]

[<InlineDataAttribute("RecordInterfaceSwapped",
(*BEFORE*)"""module MyTest
type I1 = abstract M: unit -> int
type I2 = abstract M: unit -> int
type R =
    { X: int }
    interface I1 with
        member _.M() = 1"""
(*AFTER*),"""module MyTest
type I1 = abstract M: unit -> int
type I2 = abstract M: unit -> int
type R =
    { X: int }
    interface I2 with
        member _.M() = 1""")>]

[<InlineDataAttribute("AutoOpenAddedToModule",
(*BEFORE*)"""module MyTest
module M =
    let x = 1"""
(*AFTER*),"""module MyTest
[<AutoOpen>]
module M =
    let x = 1""")>]

[<InlineDataAttribute("RequireQualifiedAccessAddedToModule",
(*BEFORE*)"""module MyTest
module M =
    let x = 1"""
(*AFTER*),"""module MyTest
[<RequireQualifiedAccess>]
module M =
    let x = 1""")>]

[<InlineDataAttribute("ObsoleteAddedToModule",
(*BEFORE*)"""module MyTest
module M =
    let x = 1"""
(*AFTER*),"""module MyTest
[<System.Obsolete>]
module M =
    let x = 1""")>]

[<InlineDataAttribute("TwoInt64LiteralsChangedToMinValue",
(*BEFORE*)"""module MyTest
[<Literal>]
let A = 0L
[<Literal>]
let B = 0L"""
(*AFTER*),"""module MyTest
[<Literal>]
let A = -9223372036854775808L
[<Literal>]
let B = -9223372036854775808L""")>]

[<InlineDataAttribute("AttributeNamedArgChangedFromPropertyToField",
(*BEFORE*)"""module MyTest
type private AAttribute() =
    inherit System.Attribute()
    member val Value = 0 with get, set
[<A(Value = 1)>]
let f () = 1"""
(*AFTER*),"""module MyTest
type private AAttribute() =
    inherit System.Attribute()
    [<DefaultValue>] val mutable Value: int
[<A(Value = 1)>]
let f () = 1""")>]

[<InlineDataAttribute("AttributeNamedArgDeclaredTypeChanged",
(*BEFORE*)"""module MyTest
type private AAttribute() =
    inherit System.Attribute()
    member val Value = 0 with get, set
[<A(Value = 1)>]
let f () = 1"""
(*AFTER*),"""module MyTest
type private AAttribute() =
    inherit System.Attribute()
    member val Value: obj = null with get, set
[<A(Value = 1)>]
let f () = 1""")>]

//TODO add a lot more negative tests - in which cases should hash in fact change

[<Theory>]
let ``Hash should change when`` (change:string,codeBefore:string,codeAfter:string) =
    let hashBefore = Fs codeBefore |> getImpliedSignatureHash
    let hashAfter = Fs codeAfter |> getImpliedSignatureHash


    Assert.False((hashBefore = hashAfter), userMessage = change.ToString())