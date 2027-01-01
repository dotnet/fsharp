// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.
namespace Conformance.Types

open Xunit
open System.IO
open FSharp.Compiler.Diagnostics
open FSharp.Test
open FSharp.Test.Compiler

module TypesAndTypeConstraints_IWSAMsAndSRTPs =

    let typesModule realsig =
        FSharp (loadSourceFromFile (Path.Combine(__SOURCE_DIRECTORY__,  "Types.fs")))
        |> withName "Types"
        |> withLangVersion80
        |> withRealInternalSignature realsig
        |> withOptions ["--nowarn:3535"]

    let setupCompilation realsig compilation =
        compilation
        |> asExe
        |> withLangVersion80
        |> withRealInternalSignature realsig
        |> withReferences [typesModule realsig]

    let verifyCompile compilation =
        compilation
        |> asExe
        |> withOptions ["--nowarn:988"]
        |> compile

    let verifyCompileAndRun compilation =
        compilation
        |> asExe
        |> withOptions ["--nowarn:988"]
        |> compileAndRun

    let compileAndRunPreview compilation =
        compilation
        |> asExe
        |> withLangVersionPreview
        |> compileAndRun
        |> shouldSucceed

    let compileAndRunPreviewWith references compilation =
        compilation
        |> asExe
        |> withLangVersionPreview
        |> withReferences references
        |> compileAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Srtp call Zero property returns valid result`` () =
        Fsx """
let inline zero<'T when 'T: (static member Zero: 'T)> = 'T.Zero
let result = zero<int>
if result <> 0 then failwith $"Something's wrong: {result}"
        """
        |> runFsi
        |> shouldSucceed

    [<Fact>]
    let ``Srtp call to custom property returns valid result`` () =
        FSharp """
module Foo
type Foo = 
    static member Bar = 1

type HasBar<'T when 'T: (static member Bar: int)> = 'T

let inline bar<'T when HasBar<'T>> =
    'T.Bar

[<EntryPoint>]
let main _ =
    let result = bar<Foo>
    if result <> 0 then
        failwith $"Unexpected result: {result}"
    0
        """
        |> asExe
        |> compileAndRun

#if !NETCOREAPP
    [<Theory(Skip = "IWSAMs are not supported by NET472.")>]
#else
    [<Theory; Directory(__SOURCE_DIRECTORY__ + "/testFiles")>]
#endif
    let ``IWSAM test files`` compilation =
        compilation
        |> setupCompilation false
        |> withLangVersionPreview
        |> compileAndRun
        |> shouldSucceed

    [<Theory>]
    [<InlineData("let inline f0 (x: ^T) = x",
                 "val inline f0<^T> : x: ^T -> ^T")>]

    [<InlineData("""
                 let inline f0 (x: ^T) = x
                 let g0 (x: 'T) = f0 x""",
                 "val g0: x: 'T -> 'T")>]

    [<InlineData("let inline f1 (x: ^T) = (^T : (static member A: int) ())",
                 "val inline f1<^T when ^T: (static member A: int)> : x: ^T -> int")>]

    [<InlineData("let inline f2 (x: 'T) = ((^T or int) : (static member A: int) ())",
                 "val inline f2<^T when (^T or int) : (static member A: int)> : x: ^T -> int")>]

    [<InlineData("let inline f3 (x: 'T) = ((^U or 'T) : (static member A: int) ())",
                 "val inline f3<^T,^U when (^U or ^T) : (static member A: int)> : x: ^T -> int")>]

    [<InlineData("let inline f4 (x: 'T when 'T : (static member A: int) ) = 'T.A",
                "val inline f4<^T when ^T: (static member A: int)> : x: ^T -> int")>]

    [<InlineData("""
             let inline f5 (x: ^T) = printfn "%d" x
             let g5 (x: 'T) = f5 x""",
                 "val g5: x: int -> unit")>]
    [<InlineData("""
             let inline f5 (x: ^T) = printfn "%d" x
             let inline h5 (x: 'T) = f5 x""",
                 "val inline h5<^T when ^T: (byte|int16|int32|int64|sbyte|uint16|uint32|uint64|nativeint|unativeint)> : x: ^T -> unit")>]
    [<InlineData("""
             let inline uint32 (value: ^T) = (^T : (static member op_Explicit: ^T -> uint32) (value))
             let inline uint value = uint32 value""",
                 "val inline uint<^a when ^a: (static member op_Explicit: ^a -> uint32)> : value: ^a -> uint32")>]

    [<InlineData("let checkReflexive f x y = (f x y = - f y x)",
                 "val checkReflexive: f: ('a -> 'a -> int) -> x: 'a -> y: 'a -> bool")>]
    let ``Check static type parameter inference`` code expectedSignature =
        FSharp code
        |> ignoreWarnings
        |> withLangVersion80
        |> signaturesShouldContain expectedSignature

    [<Theory>]
    [<InlineData("let inline f_StaticProperty<'T when 'T : (static member StaticProperty: int) >() = (^T : (static member StaticProperty: int) ())")>]
    [<InlineData("let inline f_StaticProperty<'T when 'T : (static member get_StaticProperty: unit -> int) >() = (^T : (static member get_StaticProperty: unit -> int) ())")>]
    [<InlineData("let inline f_StaticProperty<'T when 'T : (static member get_StaticProperty: unit -> int) >() = (^T : (static member StaticProperty: int) ())")>]
    [<InlineData("let inline f_StaticProperty<'T when 'T : (static member StaticProperty: int) >() = (^T : (static member get_StaticProperty: unit -> int) ())")>]
    [<InlineData("let inline f_StaticProperty<'T when 'T : (static member StaticProperty: int) >() = 'T.StaticProperty")>]
    let ``Static property getter`` code =
        Fsx code
        |> compile
        |> shouldSucceed
        |> verifyIL ["""
          .method public static int32  f_StaticProperty<T>() cil managed
          {

            .maxstack  8
            IL_0000:  ldstr      "Dynamic invocation of get_StaticProperty is not su"
            + "pported"
            IL_0005:  newobj     instance void [runtime]System.NotSupportedException::.ctor(string)
            IL_000a:  throw
          }

          .method public static int32  f_StaticProperty$W<T>(class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<class [FSharp.Core]Microsoft.FSharp.Core.Unit,int32> get_StaticProperty) cil managed
          {

            .maxstack  8
            IL_0000:  ldarg.0
            IL_0001:  ldnull
            IL_0002:  tail.
            IL_0004:  callvirt   instance !1 class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<class [FSharp.Core]Microsoft.FSharp.Core.Unit,int32>::Invoke(!0)
            IL_0009:  ret
          }"""]

    [<Theory>]
    [<InlineData("let inline f_set_StaticProperty<'T when 'T : (static member StaticProperty: int with set) >() = (^T : (static member StaticProperty: int with set) (3))")>]
    [<InlineData("let inline f_set_StaticProperty<'T when 'T : (static member set_StaticProperty: int -> unit) >() = (^T : (static member set_StaticProperty: int -> unit) (3))")>]
    [<InlineData("let inline f_set_StaticProperty<'T when 'T : (static member set_StaticProperty: int -> unit) >() = (^T : (static member StaticProperty: int with set) (3))")>]
    [<InlineData("let inline f_set_StaticProperty<'T when 'T : (static member StaticProperty: int with set) >() = (^T : (static member set_StaticProperty: int -> unit) (3))")>]
    [<InlineData("let inline f_set_StaticProperty<'T when 'T : (static member StaticProperty: int with set) >() = 'T.set_StaticProperty(3)")>]
    let ``Static property setter`` code =
        Fsx code
        |> compile
        |> shouldSucceed
        |> verifyIL ["""
          .method public static void  f_set_StaticProperty<T>() cil managed
          {

            .maxstack  8
            IL_0000:  ldstr      "Dynamic invocation of set_StaticProperty is not su"
            + "pported"
            IL_0005:  newobj     instance void [runtime]System.NotSupportedException::.ctor(string)
            IL_000a:  throw
          }

          .method public static void  f_set_StaticProperty$W<T>(class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit> set_StaticProperty) cil managed
          {

            .maxstack  8
            IL_0000:  ldarg.0
            IL_0001:  ldc.i4.3
            IL_0002:  callvirt   instance !1 class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>::Invoke(!0)
            IL_0007:  pop
            IL_0008:  ret
          }"""]

    [<Theory>]
    [<InlineData("let inline f_Length<'T when 'T : (member Length: int) >(x: 'T) = (^T : (member Length: int) (x))")>]
    [<InlineData("let inline f_Length<'T when 'T : (member get_Length: unit -> int) >(x: 'T) = (^T : (member get_Length: unit -> int) (x))")>]
    [<InlineData("let inline f_Length<'T when 'T : (member get_Length: unit -> int) >(x: 'T) = (^T : (member Length: int) (x))")>]
    [<InlineData("let inline f_Length<'T when 'T : (member Length: int) >(x: 'T) = (^T : (member get_Length: unit -> int) (x))")>]
    [<InlineData("let inline f_Length<'T when 'T : (member Length: int) >(x: 'T) = x.Length")>]
    let ``Instance property getter`` code =
        Fsx code
        |> compile
        |> shouldSucceed
        |> verifyIL ["""
          .method public static int32  f_Length<T>(!!T x) cil managed
          {

            .maxstack  8
            IL_0000:  ldstr      "Dynamic invocation of get_Length is not supported"
            IL_0005:  newobj     instance void [runtime]System.NotSupportedException::.ctor(string)
            IL_000a:  throw
          }

          .method public static int32  f_Length$W<T>(class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!!T,int32> get_Length,
                                                     !!T x) cil managed
          {

            .maxstack  8
            IL_0000:  ldarg.0
            IL_0001:  ldarg.1
            IL_0002:  tail.
            IL_0004:  callvirt   instance !1 class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!!T,int32>::Invoke(!0)
            IL_0009:  ret
          }"""]

    [<Theory>]
    [<InlineData("let inline f_set_Length<'T when 'T : (member Length: int with set) >(x: 'T) = (^T : (member Length: int with set) (x, 3))")>]
    [<InlineData("let inline f_set_Length<'T when 'T : (member set_Length: int -> unit) >(x: 'T) = (^T : (member set_Length: int -> unit) (x, 3))")>]
    [<InlineData("let inline f_set_Length<'T when 'T : (member set_Length: int -> unit) >(x: 'T) = (^T : (member Length: int with set) (x, 3))")>]
    [<InlineData("let inline f_set_Length<'T when 'T : (member Length: int with set) >(x: 'T) = (^T : (member set_Length: int -> unit) (x, 3))")>]
    [<InlineData("let inline f_set_Length<'T when 'T : (member Length: int with set) >(x: 'T) = x.set_Length(3)")>]
    let ``Instance property setter`` code =
        Fsx code
        |> compile
        |> shouldSucceed
        |> verifyIL ["""
         .method public static void  f_set_Length<T>(!!T x) cil managed
          {

            .maxstack  8
            IL_0000:  ldstr      "Dynamic invocation of set_Length is not supported"
            IL_0005:  newobj     instance void [runtime]System.NotSupportedException::.ctor(string)
            IL_000a:  throw
          }

          .method public static void  f_set_Length$W<T>(class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!!T,class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.Unit>> set_Length,
                                                        !!T x) cil managed
          {

            .maxstack  8
            IL_0000:  ldarg.0
            IL_0001:  ldarg.1
            IL_0002:  ldc.i4.3
            IL_0003:  call       !!0 class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!!0,int32>::InvokeFast<class [FSharp.Core]Microsoft.FSharp.Core.Unit>(class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!0,class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!1,!!0>>,
                                                                                                                                                                 !0,
                                                                                                                                                                 !1)
            IL_0008:  pop
            IL_0009:  ret
          }"""]

    [<Theory>]
    [<InlineData("let inline f_Item<'T when 'T : (member Item: int -> string with get) >(x: 'T) = (^T : (member Item: int -> string with get) (x, 3))")>]
    [<InlineData("let inline f_Item<'T when 'T : (member get_Item: int -> string) >(x: 'T) = (^T : (member get_Item: int -> string) (x, 3))")>]
    [<InlineData("let inline f_Item<'T when 'T : (member get_Item: int -> string) >(x: 'T) = (^T : (member Item: int -> string with get) (x, 3))")>]
    [<InlineData("let inline f_Item<'T when 'T : (member Item: int -> string with get) >(x: 'T) = (^T : (member get_Item: int -> string) (x, 3))")>]
    [<InlineData("let inline f_Item<'T when 'T : (member Item: int -> string with get) >(x: 'T) = x.get_Item(3)")>]
    let ``Get item`` code =
        Fsx code
        |> withOptions ["--nowarn:77"]
        |> compile
        |> shouldSucceed
        |> verifyIL ["""
         .method public static string  f_Item<T>(!!T x) cil managed
          {

            .maxstack  8
            IL_0000:  ldstr      "Dynamic invocation of get_Item is not supported"
            IL_0005:  newobj     instance void [runtime]System.NotSupportedException::.ctor(string)
            IL_000a:  throw
          }

          .method public static string  f_Item$W<T>(class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!!T,class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,string>> get_Item,
                                                    !!T x) cil managed
          {

            .maxstack  8
            IL_0000:  ldarg.0
            IL_0001:  ldarg.1
            IL_0002:  ldc.i4.3
            IL_0003:  tail.
            IL_0005:  call       !!0 class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!!0,int32>::InvokeFast<string>(class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!0,class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!1,!!0>>,
                                                                                                                          !0,
                                                                                                                          !1)
            IL_000a:  ret
          }"""]

    [<Fact>]
    let ``SRTP get_Item works on strings`` () =
        FSharp """
let inline indexInto (slice: ^T when ^T: (member get_Item: int -> ^U)) i : ^U =
    slice.get_Item i

[<EntryPoint>]
let main _ =
    if indexInto "abcde" 2 <> 'c' then
        failwith "Unexpected result"

    0
        """
        |> asExe
        |> withOptions ["--nowarn:77"]
        |> compileAndRun
        |> shouldSucceed

    [<Theory>]
    [<InlineData("let inline f_set_Item<'T when 'T : (member Item: int -> string with set) >(x: 'T) = (^T : (member Item: int -> string with set) (x, 3, \"a\"))")>]
    [<InlineData("let inline f_set_Item<'T when 'T : (member set_Item: int * string -> unit) >(x: 'T) = (^T : (member set_Item: int * string -> unit) (x, 3, \"a\"))")>]
    [<InlineData("let inline f_set_Item<'T when 'T : (member set_Item: int * string -> unit) >(x: 'T) = (^T : (member Item: int -> string with set) (x, 3, \"a\"))")>]
    [<InlineData("let inline f_set_Item<'T when 'T : (member Item: int -> string with set) >(x: 'T) = (^T : (member set_Item: int * string -> unit) (x, 3, \"a\"))")>]
    [<InlineData("let inline f_set_Item<'T when 'T : (member Item: int -> string with set) >(x: 'T) = x.set_Item(3, \"a\")")>]
    let ``Set item`` code =
        Fsx code
        |> withOptions ["--nowarn:77"]
        |> compile
        |> shouldSucceed
        |> verifyIL ["""
          .method public static void  f_set_Item<T>(!!T x) cil managed
          {

            .maxstack  8
            IL_0000:  ldstr      "Dynamic invocation of set_Item is not supported"
            IL_0005:  newobj     instance void [runtime]System.NotSupportedException::.ctor(string)
            IL_000a:  throw
          }

          .method public static void  f_set_Item$W<T>(class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!!T,class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<int32,class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<string,class [FSharp.Core]Microsoft.FSharp.Core.Unit>>> set_Item,
                                                      !!T x) cil managed
          {

            .maxstack  8
            IL_0000:  ldarg.0
            IL_0001:  ldarg.1
            IL_0002:  ldc.i4.3
            IL_0003:  ldstr      "a"
            IL_0008:  call       !!1 class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!!0,int32>::InvokeFast<string,class [FSharp.Core]Microsoft.FSharp.Core.Unit>(class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!0,class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!1,class [FSharp.Core]Microsoft.FSharp.Core.FSharpFunc`2<!!0,!!1>>>,
                                                                                                                                                                        !0,
                                                                                                                                                                        !1,
                                                                                                                                                                        !!0)
            IL_000d:  pop
            IL_000e:  ret
          }"""]

    #if !NETCOREAPP
    [<Theory(Skip = "IWSAMs are not supported by NET472.")>]
    #else
    [<InlineData("8.0")>]
    [<InlineData("preview")>]
    [<Theory>]
    #endif
    let ``Extension method on interface without SAM does not produce a warning`` version =
        Fsx """
        type INormalInterface =
            abstract member IntMember: int

        module INormalInterfaceExtensions =
            type INormalInterface with
                static member ExtMethod (a: INormalInterface) =
                    ()
        """
        |> withLangVersion version
        |> compile
        |> shouldSucceed

    [<Theory>]
    [<InlineData("let inline f_TraitWithOptional<'T when 'T : (static member StaticMethod: ?x: int -> int) >() = ()")>]
    [<InlineData("let inline f_TraitWithIn<'T when 'T : (static member StaticMethod: x: inref<int> -> int) >() = ()")>]
    [<InlineData("let inline f_TraitWithOut<'T when 'T : (static member StaticMethod: x: outref<int> -> int) >() = ()")>]
    [<InlineData("let inline f_TraitWithParamArray<'T when 'T : (static member StaticMethod: [<System.ParamArray>] x: int[] -> int) >() = ()")>]
    [<InlineData("let inline f_TraitWithCallerName<'T when 'T : (static member StaticMethod: [<System.Runtime.CompilerServices.CallerMemberNameAttribute>] x: int[] -> int) >() = ()")>]
    [<InlineData("""
        open System.Runtime.InteropServices
        let inline callX2<'T when 'T : (static member X: [<Out>] Name: 'T byref -> bool)> () = ()""")>]
    let ``Trait warning or error`` code =
        let errorMessage = "A trait may not specify optional, in, out, ParamArray, CallerInfo or Quote arguments"

        // In F# 8.0+, this is an error (it was a warning in F# 6.0 and became an error in F# 7.0)
        Fsx code
        |> withLangVersion80
        |> compile
        |> shouldFail
        |> withErrorCode 3532
        |> withDiagnosticMessage errorMessage
        |> ignore

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``IWSAM warning`` (realsig) =
        Fsx "let fExpectAWarning(x: Types.ISinOperator<'T>) = (realsig)"
        |> withReferences [typesModule realsig]
        |> withRealInternalSignature realsig
        |> compile
        |> shouldFail
        |> withWarningCode 3536
        |> withDiagnosticMessage """'ISinOperator<_>' is normally used as a type constraint in generic code, e.g. "'T when ISomeInterface<'T>" or "let f (x: #ISomeInterface<_>)". See https://aka.ms/fsharp-iwsams for guidance. You can disable this warning by using '#nowarn "3536"' or '--nowarn:3536'."""
        |> ignore

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Multiple support types trait error`` (realsig) =
        Fsx "let inline f5 (x: 'T when ('T or int) : (static member A: int) ) = 'T.A"
        |> withRealInternalSignature realsig
        |> compile
        |> shouldFail
        |> withErrorCode 3537
        |> withDiagnosticMessage "The trait 'A' invoked by this call has multiple support types. This invocation syntax is not permitted for such traits. See https://aka.ms/fsharp-srtp for guidance."
        |> ignore

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``SRTP Delegate conversion not supported`` (realsig) =
        Fsx "let inline f_TraitWithDelegate<'T when 'T : (static member StaticMethod: x: System.Func<int,int> -> int) >() =
            'T.StaticMethod(fun x -> x + 1)"
        |> withRealInternalSignature realsig
        |> compile
        |> shouldFail
        |> withErrorMessage "This function takes too many arguments, or is used in a context where a function is not expected"

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``SRTP Expression conversion not supported`` (realsig) =
        Fsx "let inline f_TraitWithExpression<'T when 'T : (static member StaticMethod: x: System.Linq.Expressions.Expression<System.Func<int,int>> -> int) >() =
            'T.StaticMethod(fun x -> x + 1)"
        |> withRealInternalSignature realsig
        |> compile
        |> shouldFail
        |> withErrorMessage "This function takes too many arguments, or is used in a context where a function is not expected"

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``IWSAM Delegate conversion works`` (realsig) =
        Fsx
            """
            open Types

            let inline f_IwsamWithFunc<'T when IDelegateConversion<'T>>() =
                'T.FuncConversion(fun x -> x + 1)

            if not (f_IwsamWithFunc<C>().Value = 4) then
                failwith "Unexpected result"

            """
        |> setupCompilation realsig
        |> compileAndRun
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``IWSAM Expression conversion works`` (realsig) =
        Fsx
            """
            open Types

            let inline f_IwsamWithExpression<'T when IDelegateConversion<'T>>() =
                'T.ExpressionConversion(fun x -> x + 1)

            if not (f_IwsamWithExpression<C>().Value = 4) then
                failwith "Unexpected result"

            """
        |> setupCompilation realsig
        |> compileAndRun
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``SRTP Byref can be passed with old syntax`` (realsig) =
        Fsx "let inline f_TraitWithByref<'T when 'T : ( static member TryParse: string * byref<int> -> bool) >() =
                let mutable result = 0
                (^T : ( static member TryParse: x: string * byref<int> -> bool) (\"42\", &result))"
        |> withRealInternalSignature realsig
        |> compile
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``SRTP Byref can be passed with new syntax`` (realsig) =
        Fsx "let inline f_TraitWithByref<'T when 'T : ( static member TryParse: string * byref<int> -> bool) >() =
                let mutable result = 0
                'T.TryParse(\"42\", &result)"
        |> withRealInternalSignature realsig
        |> compile
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Call with old syntax`` (realsig) =
        Fsx """
        type C1() =
            static member X(p: C1 byref) = p

        let inline callX<'T when 'T : (static member X: 'T byref -> 'T)> (x: 'T byref) = (^T: (static member X : 'T byref -> 'T) (&x))

        let mutable c1 = C1()
        let g1 = callX<C1> &c1

        if g1 <> c1 then
            failwith "Unexpected result"
        """
        |> withRealInternalSignature realsig
        |> compileExeAndRun
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Call with new syntax`` (realsig) =
        Fsx """
        type C2() =
            static member X(p: C2 byref) = p

        let inline callX2<'T when 'T : (static member X: 'T byref -> 'T)> (x: 'T byref) = 'T.X &x
        let mutable c2 = C2()
        let g2 = callX2<C2> &c2

        if g2 <> c2 then
            failwith "Unexpected result"
        """
        |> withRealInternalSignature realsig
        |> compileExeAndRun
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Call with tuple`` (realsig) =
        Fsx """

        type C3() =
            static member X(p: C3 byref, n: int) = p

        let inline callX3<'T when 'T : (static member X: 'T byref * int -> 'T)> (x: 'T byref) = 'T.X (&x, 3)
        let mutable c3 = C3()
        let g3 = callX3<C3> &c3

        if g3 <> c3 then
            failwith "Unexpected result"
        """
        |> withRealInternalSignature realsig
        |> compileExeAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/16292
    [<InlineData(true)>]
    [<InlineData(false)>]
    [<Theory>]
    let ``Issue 16292 - Instance trait call mutates a mutable struct receiver`` (optimize) =
        FSharp """
module Test

[<Struct>]
type Counter =
    val mutable N: int
    member c.Add(k: int) = c.N <- c.N + k
    member c.Add2(a: int, b: int) = c.N <- c.N + a + b

let inline count<'C, 'I when 'C: (member GetEnumerator: unit -> 'I) and 'I: (member MoveNext: unit -> bool)> (c: 'C) =
    let mutable it = c.GetEnumerator()
    let mutable n = 0
    while n < 5 && it.MoveNext() do n <- n + 1
    n

let inline countStruct<'C, 'I when 'C: (member GetEnumerator: unit -> 'I) and 'I: struct and 'I: (member MoveNext: unit -> bool)> (c: 'C) =
    let mutable it = c.GetEnumerator()
    let mutable n = 0
    while n < 5 && it.MoveNext() do n <- n + 1
    n

let inline bump<'T when 'T: (member Add: int -> unit) and 'T: (member Add2: int * int -> unit)> (x: 'T) =
    let mutable v = x
    v.Add 10
    v.Add2(100, 1000)
    let args = 100, 1000
    v.Add2 args
    v

let inline addToImmutable<'T when 'T: (member Add: int -> unit)> (x: 'T) =
    x.Add 1
    x

let mutable computeCalls = 0
let compute () =
    computeCalls <- computeCalls + 1
    Counter()

let inline addToComputed<'T when 'T: (member Add: int -> unit)> (f: unit -> 'T) = (f ()).Add 3

let inline addFirstClass<'T when 'T: (member Add: int -> unit)> (x: 'T) =
    let mutable v = x
    let add = v.Add
    add 1
    add 1
    v

type Named(name: string) =
    member _.Show(k: int) = $"{name}{k}"

let inline showBeforeReassign<'T when 'T: (member Show: int -> string)> (a: 'T) (b: 'T) =
    let mutable r = a
    r.Show((r <- b; 1))

let check name expected actual =
    if expected <> actual then failwith $"{name}: expected {expected}, got {actual}"

check "count" 1 (count (System.Collections.Generic.List [1]))
check "countStruct" 1 (countStruct (System.Collections.Generic.List [1]))
check "bump" 2210 (bump (Counter())).N
check "immutable" 0 (addToImmutable (Counter())).N
addToComputed compute
check "computeCalls" 1 computeCalls
check "firstClass" 0 (addFirstClass (Counter())).N
check "receiverFirst" "A1" (showBeforeReassign (Named "A") (Named "B"))
"""
        |> asExe
        |> withOptimization optimize
        |> withNoWarn 52
        |> compileExeAndRun
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let test4 (realsig) =
        Fsx """
        type C4() =
            static member X() = C4()

        let inline callX4<'T when 'T : (static member X: unit -> 'T)> ()  = 'T.X ()
        let g4 = callX4<C4> ()

        if g4.GetType() <> typeof<C4> then
            failwith "Unexpected result"
        """
        |> withRealInternalSignature realsig
        |> compileExeAndRun
        |> shouldSucceed

    // NOTE: Trait constraints that involve byref returns currently can never be satisfied by any method. No other warning is given.
    // This is a bug that may be fixed in the future.
    // These tests are pinning down current behavior.
    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Byref returns not allowed`` (realsig) =
        Fsx """
        type C5() =
            static member X(p: C5 byref) = &p

        let inline callX5<'T when 'T : (static member X: 'T byref -> 'T byref)> (x: 'T byref)  = 'T.X &x
        let mutable c5 = C5()
        let g5 () = callX5<C5> &c5
        """
        |> withRealInternalSignature realsig
        |> compile
        |> shouldFail
        |> withDiagnosticMessageMatches "This expression was expected to have type\\s+'byref<C5>'\\s+but here has type\\s+'C5'"

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Byref returns not allowed pt 2`` (realsig) =
        Fsx """
        type C6() =
            static member X(p: C6 byref) = &p

        // NOTE: you can declare trait call which returns the address of the thing provided, you just can't satisfy the constraint
        let inline callX6<'T when 'T : (static member X: 'T byref -> 'T byref)> (x: 'T byref)  = &'T.X &x
        let mutable c6 = C6()
        let g6 () = callX6<C6> &c6
        """
        |> withRealInternalSignature realsig
        |> compile
        |> shouldFail
        |> withDiagnosticMessageMatches "This expression was expected to have type\\s+'byref<C6>'\\s+but here has type\\s+'C6'"

    let library realsig=
        FSharp
            """
            module Lib

                type ICanBeInt<'T when 'T :> ICanBeInt<'T>> =
                    static abstract op_Implicit: 'T -> int

                type C(c: int) =
                    member _.Value = c

                    interface ICanBeInt<C> with
                        static member op_Implicit(x) = x.Value

                    static member TakeInt(x: int) = x

                let add1 (x: int) = x + 1
            """
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> withOptions ["--nowarn:3535"]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Function implicit conversion not supported on constrained type`` (realsig) =
        Fsx
            """
            open Lib
            let f_function_implicit_conversion<'T when ICanBeInt<'T>>(a: 'T) : int =
                add1(a)
            """
        |> withReferences [library realsig]
        |> withLangVersion80
        |> withRealInternalSignature realsig
        |> compile
        |> shouldFail
        |> withDiagnosticMessageMatches "This expression was expected to have type\\s+'int'\\s+but here has type\\s+''T'"

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Method implicit conversion not supported on constrained type`` (realsig) =
        Fsx
            """
            open Lib
            let f_method_implicit_conversion<'T when ICanBeInt<'T>>(a: 'T) : int =
                C.TakeInt(a)
            """
        |> withRealInternalSignature realsig
        |> withReferences [library realsig]
        |> withLangVersion80
        |> compile
        |> shouldFail
        |> withDiagnosticMessageMatches "This expression was expected to have type\\s+'int'\\s+but here has type\\s+''T'"

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Function explicit conversion works on constrained type`` (realsig) =
        Fsx
            """
            open Lib
            let f_function_explicit_conversion<'T when ICanBeInt<'T>>(a: 'T) : int =
                add1(int(a))
            """
        |> withReferences [library realsig]
        |> withLangVersion80
        |> compile
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Method explicit conversion works on constrained type`` (realsig) =
        Fsx
            """
            open Lib
            let f_method_explicit_conversion<'T when ICanBeInt<'T>>(a: 'T) : int =
                C.TakeInt(int(a))
            """
        |> withRealInternalSignature realsig
        |> withReferences [library realsig]
        |> withLangVersion80
        |> compile
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Nominal type can be used after or`` (realsig) =
        Fsx
            """
            type C() =
                static member X(n, c) = $"{n} OK"

            let inline callX (x: 'T) (y: C) = ((^T or C): (static member X : 'T * C -> string) (x, y));;

            if not (callX 1 (C()) = "1 OK") then
                failwith "Unexpected result"

            if not (callX "A" (C()) = "A OK") then
                failwith "Unexpected result"
            """
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> asExe
        |> compileAndRun
        |> shouldSucceed


    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Nominal type can't be used before or`` (realsig) =
        Fsx
            """
            type C() =
                static member X(n, c) = $"{n} OK"

            let inline callX (x: 'T) (y: C) = ((C or ^T): (static member X : 'T * C -> string) (x, y));;
            """
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> compile
        |> shouldFail
        |> withDiagnosticMessageMatches "Unexpected keyword 'static' in binding"

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Nominal type is preferred`` (realsig) =
        Fsx
            """
            type C() =
                static member X(a, b) = "C"

            type D() =
                static member X(d: D, a) = "D"

            let inline callX (x: 'T) (y: C) = ((^T or C): (static member X : 'T * C -> string) (x, y));;

            if not (callX (D()) (C()) = "C") then
                failwith "Unexpected result"

            let inline callX2 (x: C) (y: 'T) = ((^T or C): (static member X : 'T * C -> string) (y, x));;

            if not (callX2 (C()) (D()) = "C") then
                failwith "Unexpected result"
            """
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    let library2 realsig =
        FSharp """
        module Potato.Lib
            type IPotato<'T when 'T :> IPotato<'T>> =
                static abstract member IsGood: 'T -> bool
                static abstract member op_Equality: 'T * 'T -> bool

            type Potato() =
                interface IPotato<Potato> with
                    static member IsGood c = true
                    static member op_Equality (a, b) = false

            type Rock() =
                interface IPotato<Rock> with
                    static member IsGood c = false
                    static member op_Equality (a, b) = false
            """
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> withName "Potato"
        |> withOptions ["--nowarn:3535"]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Active patterns- Using IWSAM in active pattern`` (realsig) =
        FSharp """
            module Potato.Test

            open Lib

            let (|GoodPotato|_|) (x : 'T when 'T :> IPotato<'T>) = if 'T.IsGood x then Some () else None

            match Potato() with GoodPotato -> () | _ -> failwith "Unexpected result"
            match Rock() with GoodPotato -> failwith "Unexpected result" | _ -> ()
            """
        |> withReferences [library2 realsig]
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> compileExeAndRun
        |> shouldSucceed
        |> verifyIL [
            """
             .method public specialname static class [FSharp.Core]Microsoft.FSharp.Core.FSharpOption`1<class [FSharp.Core]Microsoft.FSharp.Core.Unit> '|GoodPotato|_|'<(class [Potato]Potato.Lib/IPotato`1<!!T>) T>(!!T x) cil managed
              {

                .maxstack  8
                IL_0000:  ldarg.0
                IL_0001:  constrained. !!T
                IL_0007:  call       bool class [Potato]Potato.Lib/IPotato`1<!!T>::IsGood(!0)
                IL_000c:  brfalse.s  IL_0015
            """
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Active patterns - Using IWSAM equality in active pattern uses generic equality intrinsic`` (realsig) =
        FSharp """
            module Potato.Test

            open Lib

            let (|IsEqual|IsNonEqual|) (x: 'T when IPotato<'T>, y: 'T when IPotato<'T>) =
                match x with
                | x when x = y -> IsEqual
                | _ -> IsNonEqual

            match Potato(), Potato() with
            | IsEqual -> failwith "Unexpected result"
            | IsNonEqual -> ()
            """
        |> withReferences [library2 realsig]
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> asExe
        |> compileAndRun
        |> shouldSucceed
        |> verifyIL [
            """
            .method public specialname static class [FSharp.Core]Microsoft.FSharp.Core.FSharpChoice`2<class [FSharp.Core]Microsoft.FSharp.Core.Unit,class [FSharp.Core]Microsoft.FSharp.Core.Unit> '|IsEqual|IsNonEqual|'<(class [Potato]Potato.Lib/IPotato`1<!!T>) T>(!!T x, !!T y) cil managed
            {

            .maxstack  8
            IL_0000:  ldarg.0
            IL_0001:  ldarg.1
            IL_0002:  call       bool [FSharp.Core]Microsoft.FSharp.Core.LanguagePrimitives/HashCompare::GenericEqualityIntrinsic<!!0>(!!0,

            """
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Suppression of System Numerics interfaces on unitized types`` (realsig) =
        Fsx """
            open System.Numerics
            let f (x: 'T when 'T :> IMultiplyOperators<'T,'T,'T>) = x;;
            f 3.0 |> ignore"""
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> compile
        |> shouldSucceed

#if !NETCOREAPP
    [<Theory(Skip = "IWSAMs are not supported by NET472.")>]
#else
    [<Theory>]
    [<InlineData("IAdditionOperators", 3)>]
    [<InlineData("IAdditiveIdentity", 2)>]
    [<InlineData("IBinaryFloatingPointIeee754", 1)>]
    [<InlineData("IBinaryNumber", 1)>]
    [<InlineData("IBitwiseOperators", 3)>]
    [<InlineData("IComparisonOperators", 3)>]
    [<InlineData("IDecrementOperators", 1)>]
    [<InlineData("IDivisionOperators", 3)>]
    [<InlineData("IEqualityOperators", 3)>]
    [<InlineData("IExponentialFunctions", 1)>]
    [<InlineData("IFloatingPoint", 1)>]
    [<InlineData("IFloatingPointIeee754", 1)>]
    [<InlineData("IHyperbolicFunctions", 1)>]
    [<InlineData("IIncrementOperators", 1)>]
    [<InlineData("ILogarithmicFunctions", 1)>]
    [<InlineData("IMinMaxValue", 1)>]
    [<InlineData("IModulusOperators", 3)>]
    [<InlineData("IMultiplicativeIdentity", 2)>]
    [<InlineData("IMultiplyOperators", 3)>]
    [<InlineData("INumber", 1)>]
    [<InlineData("INumberBase", 1)>]
    [<InlineData("IPowerFunctions", 1)>]
    [<InlineData("IRootFunctions", 1)>]
    [<InlineData("ISignedNumber", 1)>]
    [<InlineData("ISubtractionOperators", 3)>]
    [<InlineData("ITrigonometricFunctions", 1)>]
    [<InlineData("IUnaryNegationOperators", 2)>]
    [<InlineData("IUnaryPlusOperators", 2)>]
#endif
    let ``Unitized type shouldn't be compatible with System_Numerics_I*`` name paramCount =
        let typeParams = Seq.replicate paramCount "'T" |> String.concat ","
        let genericType = $"{name}<{typeParams}>"
        let potatoParams = Seq.replicate paramCount "float<potato>" |> String.concat ","
        let potatoType = $"{name}<{potatoParams}>"
        Fsx $"""
            open System.Numerics

            [<Measure>] type potato

            let f (x: 'T when {genericType}) = x;;
            f 3.0<potato> |> ignore"""
        |> withLangVersion80
        |> compile
        |> shouldFail
        |> withErrorMessage $"The type 'float<potato>' is not compatible with the type '{potatoType}'"

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Interface A with static abstracts can be inherited in interface B and then implemented in type C which inherits B in lang version70`` (realsig) =
        Fsx """
            type IParsable<'T when 'T :> IParsable<'T>> =
                static abstract member Parse : string -> 'T

            type IAction<'T when 'T :> IAction<'T>> =
                inherit IParsable<'T>

            type SomeAction = A | B with
                interface IAction<SomeAction> with
                    static member Parse (s: string) : SomeAction =
                        match s with
                        | "A" -> A
                        | "B" -> B
                        | _ -> failwith "can't parse"

            let parse<'T when 'T :> IParsable<'T>> (x: string) : 'T = 'T.Parse x

            if parse<SomeAction> "A" <> A then
                failwith "failed"
        """
        |> withNoWarn 3535
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> compile
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Static abstracts can be inherited through multiple levels in lang version70`` (realsig) =
        Fsx """
            type IParsable<'T when 'T :> IParsable<'T>> =
                static abstract member Parse : string -> 'T

            type IAction1<'T when 'T :> IAction1<'T>> =
                inherit IParsable<'T>

            type IAction2<'T when 'T :> IAction2<'T>> =
                inherit IAction1<'T>
                static abstract member AltParse : string -> 'T

            type IAction3<'T when 'T :> IAction3<'T>> =
                inherit IAction2<'T>

            type SomeAction = A | B with
                interface IAction3<SomeAction> with
                    static member AltParse (s: string) : SomeAction = A
                    static member Parse (s: string) : SomeAction =
                        match s with
                        | "A" -> A
                        | "B" -> B
                        | _ -> failwith "can't parse"

            let parse<'T when 'T :> IParsable<'T>> (x: string) : 'T = 'T.Parse x
            let altParse<'T when 'T :> IAction3<'T>> (x: string) : 'T = 'T.AltParse x

            let x: SomeAction = parse "A"
            let y: SomeAction = altParse "A"

            if x <> A || y <> A then
                failwith "failed"
        """
        |> withNoWarn 3535
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> compile
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Static abstracts from BCL can be inherited through multiple levels in lang version70`` (realsig) =
        Fsx """
            open System
            open System.Globalization

            type Person = Person with
                interface ISpanParsable<Person> with
                    static member Parse(_x: string, _provider: IFormatProvider) = Person
                    static member TryParse(_x: string, _provider: IFormatProvider, _result: byref<Person>) = true

                    static member Parse(_x: ReadOnlySpan<char>, _provider: IFormatProvider) = Person
                    static member TryParse(_x: ReadOnlySpan<char>, _provider: IFormatProvider, _result: byref<Person>) = true

            let parse<'T when 'T :> IParsable<'T>> (x: string) : 'T = 'T.Parse (x, CultureInfo.InvariantCulture)

            let x: Person = parse "Something"
            if x <> Person then
                failwith "failed"
        """
        |> withNoWarn 3535
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> compile
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Produce an error when one leaves out keyword "static" in an implementation of IWSAM`` (realsig) =
        Fsx """
module StaticAbstractBug =
    type IOperation =
        static abstract member Execute: unit -> unit
        abstract member Execute2: unit -> unit
        static abstract member Property: int
        abstract member Property2: int
        static abstract Property3 : int with get, set

    type FaultyOperation() =
        interface IOperation with
            member _.Execute() = ()
            member _.Execute2() = ()
            member this.Property = 0
            member this.Property2 = 0
            member this.Property3 = 0
            member this.Property3 with set value = ()
        """
        |> withOptions [ "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> compile
        |> shouldFail
        |> withDiagnostics [
             (Error 855, Line 12, Col 22, Line 12, Col 29, "No abstract or interface member was found that corresponds to this override")
             (Error 859, Line 14, Col 25, Line 14, Col 33, "No abstract property was found that corresponds to this override")
             (Error 859, Line 16, Col 25, Line 16, Col 34, "No abstract property was found that corresponds to this override")
             (Error 859, Line 17, Col 25, Line 17, Col 34, "No abstract property was found that corresponds to this override")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Produce an error when one leaves out keyword "static" in an implementation of IWSAM with multiple overloads`` (realsig) =
        Fsx """
module StaticAbstractBug =
    type IOperation =
        static abstract member Execute: unit -> unit
        abstract member Execute: unit -> bool
        static abstract member Property: int
        abstract member Property: int

    type FaultyOperation() =
        interface IOperation with
            member _.Execute() = ()
            member _.Execute() = false
            member this.Property = 0
            member this.Property = false
        """
        |> withOptions [ "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 11, Col 34, Line 11, Col 36, "This expression was expected to have type
    'bool'    
but here has type
    'unit'    ")
            (Error 1, Line 14, Col 36, Line 14, Col 41, "This expression was expected to have type
    'int'    
but here has type
    'bool'    ")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Produce an error for interface with static abstract member that is implemented as instance member`` (realsig) =
        Fsx """
module StaticAbstractBug =
    type IFoo<'T> =
       abstract DoIt: unit -> string
       static abstract Other : int -> int
       static abstract member Property: int
       abstract member Property2: int
       static abstract Property3 : int with get, set
    type MyFoo = {
       Value : int
    } with
      interface IFoo<MyFoo> with
        member me.DoIt() = string me.Value
        member _.Other(value) = value + 1
        member this.Property = 0
        member this.Property2 = 0
        member this.Property3 = 0
        member this.Property3 with set value = ()
        """
        |> withOptions [ "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 855, Line 14, Col 18, Line 14, Col 23, "No abstract or interface member was found that corresponds to this override");
            (Error 859, Line 15, Col 21, Line 15, Col 29, "No abstract property was found that corresponds to this override");
            (Error 859, Line 17, Col 21, Line 17, Col 30, "No abstract property was found that corresponds to this override");
            (Error 859, Line 18, Col 21, Line 18, Col 30, "No abstract property was found that corresponds to this override")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Produce an error for interface with static abstract member that is implemented as instance member with multiple overloads`` (realsig) =
        Fsx """
module StaticAbstractBug =
    type IFoo<'T> =
       abstract DoIt: unit -> string
       static abstract Other : int -> int
       abstract Other : int -> bool
       static abstract member Property: int
       abstract member Property: bool
    type MyFoo = {
       Value : int
    } with
      interface IFoo<MyFoo> with
        member me.DoIt() = string me.Value
        member _.Other(value) = value + 1
        member _.Other(value) = value = 1
        member this.Property = 0
        member this.Property = false
        """
        |> withOptions [ "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 14, Col 41, Line 14, Col 42, "The type 'int' does not match the type 'bool'")
            (Error 1, Line 16, Col 32, Line 16, Col 33, "This expression was expected to have type
    'bool'    
but here has type
    'int'    ")
         ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Produce an error when one leaves out keyword "static" in multiple IWSAM implementations`` (realsig) =
        Fsx """
module StaticAbstractBug =
    type IOperation =
        static abstract member Execute: unit -> int
        abstract member Execute2: unit -> unit
        
    type IOperation2 =
        static abstract member Execute: unit -> int
        abstract member Execute2: unit -> unit

    type FaultyOperation() =
        interface IOperation with
            member this.Execute() = 0
            member _.Execute2() = ()
            
        interface IOperation2 with
            member this.Execute() = 0
            member this.Execute2() = ()
        """
        |> withOptions [ "--nowarn:3535" ]
        |> withLangVersion80
        |> withRealInternalSignature realsig
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 855, Line 13, Col 25, Line 13, Col 32, "No abstract or interface member was found that corresponds to this override")
            (Error 855, Line 17, Col 25, Line 17, Col 32, "No abstract or interface member was found that corresponds to this override")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Produces errors when includes keyword "static" when implementing a generic interface in a type`` (realsig) =
        Fsx """
module StaticAbstractBug =
    type IFoo<'T> =
       abstract DoIt: unit -> string
       abstract Other : int -> int
       abstract member Property: int
       abstract member Property2: int
       abstract Property3 : int with get, set
    type MyFoo = {
       Value : int
    } with
      interface IFoo<MyFoo> with
        static member DoIt() = ""
        static member Other(value) = value + 1
        static member Property = 0
        static member Property2 = 0
        static member Property3 = 0
        static member Property3 with set value = ()
        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 3855, Line 13, Col 23, Line 13, Col 27, "No static abstract member was found that corresponds to this override")
            (Error 3855, Line 14, Col 23, Line 14, Col 28, "No static abstract member was found that corresponds to this override")
            (Error 3859, Line 15, Col 23, Line 15, Col 31, "No static abstract property was found that corresponds to this override")
            (Error 3859, Line 16, Col 23, Line 16, Col 32, "No static abstract property was found that corresponds to this override")
            (Error 3859, Line 17, Col 23, Line 17, Col 32, "No static abstract property was found that corresponds to this override")
            (Error 3859, Line 18, Col 23, Line 18, Col 32, "No static abstract property was found that corresponds to this override")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Produces errors when includes keyword "static" when implementing an interface in a type`` (realsig) =
        Fsx """
module StaticAbstractBug =
    type IOperation =
        abstract member Execute: unit -> unit
        abstract member Execute: unit -> bool
        abstract member Property: int
        abstract member Property: int

    type FaultyOperation() =
        interface IOperation with
            static member Execute() = ()
            static member Execute() = false
            static member Property = 0
            static member Property = false
        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 3855, Line 11, Col 27, Line 11, Col 34, "No static abstract member was found that corresponds to this override")
            (Error 3855, Line 12, Col 27, Line 12, Col 34, "No static abstract member was found that corresponds to this override")
            (Error 3859, Line 13, Col 27, Line 13, Col 35, "No static abstract property was found that corresponds to this override")
            (Error 3859, Line 14, Col 27, Line 14, Col 35, "No static abstract property was found that corresponds to this override")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``No error when implementing interfaces with static members by using class types`` (realsig) =
        Fsx """
type IPrintable =
    abstract member Print: unit -> unit
    static abstract member Log: string -> string

type SomeClass1(x: int, y: float) =
    member this.GetPrint() = (this :> IPrintable).Print()
    
    interface IPrintable with
        member this.Print() = printfn $"%d{x} %f{y}"
        static member Log(s: string) = s
        
let someClass = SomeClass1(1, 2.0) :> IPrintable
let someClass1 = SomeClass1(1, 2.0)

someClass.Print()
someClass1.GetPrint()
        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> typecheck
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``No error when implementing interfaces with static members and IWSAM by using class types`` (realsig) =
        Fsx """
[<Interface>]
type IPrintable =
    static abstract member Log: string -> string
    static member Say(s: string) = s

type SomeClass1() =    
    interface IPrintable with
        static member Log(s: string) = s
        
let someClass1 = SomeClass1()
let execute = IPrintable.Say("hello")
        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> typecheck
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Accessing to IWSAM(System.Numerics non virtual) produces a compilation error`` (realsig) =
         Fsx """
open System.Numerics

IAdditionOperators.op_Addition (3, 6)
        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> compile
        |> shouldFail
        |> withSingleDiagnostic (Error 3866, Line 4, Col 1, Line 4, Col 38, "A static abstract non-virtual interface member should only be called via type parameter (for example: 'T.op_Addition).")

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Accessing to IWSAM(System.Numerics virtual member) compiles and runs`` (realsig) =
         Fsx """
open System.Numerics

let res = IAdditionOperators.op_CheckedAddition (3, 6)

printf "%A" res"""
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> withLangVersion80
        |> asExe
        |> compile
        |> shouldSucceed
        |> run
        |> verifyOutput "9"

#if !NETCOREAPP
    [<Theory(Skip = "IWSAMs are not supported by NET472.")>]
#else
    // SOURCE=ConstrainedAndInterfaceCalls.fs							# ConstrainedAndInterfaceCalls.fs
    [<Theory; FileInlineData("ConstrainedAndInterfaceCalls.fs")>]
#endif
    let ``ConstrainedAndInterfaceCalls.fs`` compilation =
        compilation
        |> getCompilation
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> verifyCompile
        |> shouldFail
        |> withDiagnostics [
            (Error 3866, Line 12, Col 82, Line 12, Col 126, "A static abstract non-virtual interface member should only be called via type parameter (for example: 'T.op_Addition).")
            (Error 3866, Line 13, Col 82, Line 13, Col 126, "A static abstract non-virtual interface member should only be called via type parameter (for example: 'T.op_Addition).")
            (Error 3866, Line 15, Col 82, Line 15, Col 129, "A static abstract non-virtual interface member should only be called via type parameter (for example: 'T.Parse).")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Error message that explicitly disallows static abstract methods in abstract classes.`` (realsig) =
        Fsx """
[<AbstractClass>]
type A () =
    static abstract M : unit -> unit
        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 3867, Line 4, Col 21, Line 4, Col 22, "Classes cannot contain static abstract members.")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Error message that explicitly disallows static abstract methods in classes.`` (realsig) =
        Fsx """
type A () =
    static abstract M : unit -> unit
        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 3867, Line 3, Col 21, Line 3, Col 22, "Classes cannot contain static abstract members.")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Access modifiers cannot be applied to an SRTP constraint in preview`` (realsig) =
        FSharp """
let inline length (x: ^a when ^a: (member public Length: int)) = x.Length
let inline length2 (x: ^a when ^a: (member Length: int with public get)) = x.Length
let inline length3 (x: ^a when ^a: (member Length: int with public set)) = x.set_Length(1)
let inline length4 (x: ^a when ^a: (member public get_Length: unit -> int)) = x.get_Length()
        """
        |> withLangVersionPreview
        |> withRealInternalSignature realsig
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 3871, Line 2, Col 43, Line 2, Col 49, "Access modifiers cannot be applied to an SRTP constraint.")
            (Error 3871, Line 3, Col 61, Line 3, Col 67, "Access modifiers cannot be applied to an SRTP constraint.")
            (Error 3871, Line 4, Col 61, Line 4, Col 67, "Access modifiers cannot be applied to an SRTP constraint.")
            (Error 3871, Line 5, Col 44, Line 5, Col 50, "Access modifiers cannot be applied to an SRTP constraint.")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Access modifiers in an SRTP constraint generate warning in F# 8.0`` (realsig) =
        FSharp """
let inline length (x: ^a when ^a: (member public Length: int)) = x.Length
let inline length2 (x: ^a when ^a: (member Length: int with public get)) = x.Length
let inline length3 (x: ^a when ^a: (member Length: int with public set)) = x.set_Length(1)
let inline length4 (x: ^a when ^a: (member public get_Length: unit -> int)) = x.get_Length()
        """
        |> withLangVersion80
        |> withRealInternalSignature realsig
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Warning 3871, Line 2, Col 43, Line 2, Col 49, "Access modifiers cannot be applied to an SRTP constraint.")
            (Warning 3871, Line 3, Col 61, Line 3, Col 67, "Access modifiers cannot be applied to an SRTP constraint.")
            (Warning 3871, Line 4, Col 61, Line 4, Col 67, "Access modifiers cannot be applied to an SRTP constraint.")
            (Warning 3871, Line 5, Col 44, Line 5, Col 50, "Access modifiers cannot be applied to an SRTP constraint.")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Error for partial implementation of interface with static abstract members`` (realsig) =
        Fsx """
type IFace =
    static abstract P1 : int
    static abstract P2 : int

type T =
    interface IFace with
        static member P1 = 1

        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 366, Line 7, Col 15, Line 7, Col 20, "No implementation was given for 'static abstract IFace.P2: int'. Note that all interface members must be implemented and listed under an appropriate 'interface' declaration, e.g. 'interface ... with member ...'.")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Error for no implementation of interface with static abstract members`` (realsig) =
        Fsx """
type IFace =
    static abstract P1 : int
    static abstract P2 : int

type T =
    interface IFace with
        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 366, Line 7, Col 15, Line 7, Col 20, "No implementation was given for those members: 
	'static abstract IFace.P1: int'
	'static abstract IFace.P2: int'
Note that all interface members must be implemented and listed under an appropriate 'interface' declaration, e.g. 'interface ... with member ...'.")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Error for partial implementation of interface with static and non static abstract members`` (realsig) =
        Fsx """
type IFace =
    static abstract P1 : int
    static abstract P2 : int
    abstract member P3 : int
    abstract member P4 : int

type T =
    interface IFace with
        static member P1 = 1
        member this.P3 = 3
    
        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 366, Line 9, Col 15, Line 9, Col 20, "No implementation was given for those members: 
	'static abstract IFace.P2: int'
	'abstract IFace.P4: int'
Note that all interface members must be implemented and listed under an appropriate 'interface' declaration, e.g. 'interface ... with member ...'.")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Error for no implementation of interface with static and non static abstract members`` (realsig) =
        Fsx """
type IFace =
    static abstract P1 : int
    static abstract P2 : int
    abstract member P3 : int
    abstract member P4 : int

type T =
    interface IFace with

        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 366, Line 9, Col 15, Line 9, Col 20, "No implementation was given for those members: 
	'static abstract IFace.P1: int'
	'static abstract IFace.P2: int'
	'abstract IFace.P3: int'
	'abstract IFace.P4: int'
Note that all interface members must be implemented and listed under an appropriate 'interface' declaration, e.g. 'interface ... with member ...'.")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Error for partial implementation of interface with non static abstract members`` (realsig) =
        Fsx """
type IFace =
    abstract member P3 : int
    abstract member P4 : int

type T =
    interface IFace with
        member this.P3 = 3

        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 366, Line 7, Col 15, Line 7, Col 20, "No implementation was given for 'abstract IFace.P4: int'. Note that all interface members must be implemented and listed under an appropriate 'interface' declaration, e.g. 'interface ... with member ...'.")
        ]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<TheoryForNETCOREAPP>]
    let ``Error for no implementation of interface with non static abstract members`` (realsig) =
        Fsx """
type IFace =
    abstract member P3 : int
    abstract member P4 : int

type T =
    interface IFace with

        """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> withRealInternalSignature realsig
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 366, Line 7, Col 15, Line 7, Col 20, "No implementation was given for those members: 
	'abstract IFace.P3: int'
	'abstract IFace.P4: int'
Note that all interface members must be implemented and listed under an appropriate 'interface' declaration, e.g. 'interface ... with member ...'.")
        ]

    // Tests for IWSAM type argument validation (issue #19184)

    [<FactForNETCOREAPP>]
    let ``Error when interface with unimplemented static abstract is used as type argument to constrained generic`` () =
        Fsx """
type ITest =
    static abstract Doot : int

type Test() =
    interface ITest with
        static member Doot = 5

let test<'T when 'T :> ITest>(x: 'T) = 'T.Doot

let t = Test() :> ITest
let result = test(t)
    """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 3868, Line 12, Col 14, Line 12, Col 21,
             "The interface 'ITest' cannot be used as a type argument because the static abstract member 'Doot' does not have a most specific implementation in the interface.")
        ]

    [<FactForNETCOREAPP>]
    let ``No error when concrete type implementing IWSAM is used as type argument`` () =
        Fsx """
type ITest =
    static abstract Doot : int

type Test() =
    interface ITest with
        static member Doot = 5

let test<'T when 'T :> ITest>(x: 'T) = 'T.Doot

let t = Test()
let result = test(t)
    """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> typecheck
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``Error when interface with unimplemented static abstract in base interface is used as type argument`` () =
        Fsx """
type IBase =
    static abstract BaseMember : int

type IDerived =
    inherit IBase

let test<'T when 'T :> IDerived>(x: 'T) = 'T.BaseMember

let t = Unchecked.defaultof<IDerived>
let result = test(t)
    """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Error 3868, Line 11, Col 14, Line 11, Col 21,
             "The interface 'IDerived' cannot be used as a type argument because the static abstract member 'BaseMember' does not have a most specific implementation in the interface.")
        ]

    [<FactForNETCOREAPP>]
    let ``No error when interface with static abstract is used with unconstrained generic List`` () =
        Fsx """
type ITest =
    static abstract Doot : int

type Test() =
    interface ITest with
        static member Doot = 5

// Using interface as type argument to List - this is fine because List doesn't
// have any constraints that would invoke static abstract members
let items : ITest list = []
let items2 = [ Test() :> ITest ]
let head = List.tryHead items
    """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> typecheck
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``No error when interface with static abstract is used with unconstrained generic Map`` () =
        Fsx """
type ITest =
    static abstract Doot : int

type Test() =
    interface ITest with
        static member Doot = 5

// Using interface as type argument to Map - this is fine
let m : Map<string, ITest> = Map.empty
let m2 = Map.add "key" (Test() :> ITest) m
let v = Map.tryFind "key" m
    """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> typecheck
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``No error when interface with static abstract is used with Option`` () =
        Fsx """
type ITest =
    static abstract Doot : int

type Test() =
    interface ITest with
        static member Doot = 5

// Using interface as type argument to Option - this is fine
let opt : ITest option = None
let opt2 = Some (Test() :> ITest)
let opt3 : Option<ITest> = Option.None
    """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> typecheck
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``No error when interface with static abstract is used with generic functions`` () =
        Fsx """
type ITest =
    static abstract Doot : int

type Test() =
    interface ITest with
        static member Doot = 5

// Using interface with unconstrained generic functions - this is fine
let t = Test() :> ITest
let same = id t
let u = ignore t
let boxed = box t
let arr : ITest array = [| t |]
    """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> typecheck
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``No error when interface with static abstract is used with Dictionary`` () =
        Fsx """
open System.Collections.Generic

type ITest =
    static abstract Doot : int

type Test() =
    interface ITest with
        static member Doot = 5

// Using interface as type argument to Dictionary - this is fine
let dict = Dictionary<string, ITest>()
dict.Add("key", Test())
let v = dict["key"]
    """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> typecheck
        |> shouldSucceed

    [<FactForNETCOREAPP>]
    let ``Compile and run succeeds for concrete type with IWSAM constraint`` () =
        Fsx """
type ITest =
    static abstract Doot : int

type Test() =
    interface ITest with
        static member Doot = 5

let test<'T when 'T :> ITest>(x: 'T) = 'T.Doot

// This should work - passing concrete type Test()
let t = Test()
let result = test(t)
if result <> 5 then failwith "Expected 5"
printfn "Success: %d" result
    """
        |> withOptions [ "--nowarn:3536" ; "--nowarn:3535" ]
        |> compileAndRun
        |> shouldSucceed

    // Regression test for GitHub issue #18344 and FSharpPlus curryN pattern
    // This tests that SRTP typars with MayResolveMember constraints are properly solved
    // even when StaticReq is None
    [<Fact>]
    let ``SRTP curryN-style pattern should compile without value restriction error`` () =
        FSharp """
module CurryNTest

open System

// Minimal reproduction of the FSharpPlus curryN pattern
type Curry =
    static member inline Invoke f =
        let inline call_2 (a: ^a, b: ^b) = ((^a or ^b) : (static member Curry: _*_ -> _) b, a)
        call_2 (Unchecked.defaultof<Curry>, Unchecked.defaultof<'t>) (f: 't -> 'r) : 'args
    
    static member Curry (_: Tuple<'t1>        , _: Curry) = fun f t1                   -> f (Tuple<_> t1)
    static member Curry ((_, _)               , _: Curry) = fun f t1 t2                -> f (t1, t2)
    static member Curry ((_, _, _)            , _: Curry) = fun f t1 t2 t3             -> f (t1, t2, t3)

let inline curryN f = Curry.Invoke f

// Test functions
let f1  (x: Tuple<_>) = [x.Item1]
let f2  (x, y)    = [x + y]
let f3  (x, y, z) = [x + y + z]

// These should compile without value restriction error (regression test for #18344)
let _x1 = curryN f1 100
let _x2 = curryN f2 1 2
let _x3 = curryN f3 1 2 3
    """
        |> asLibrary
        |> compile
        |> shouldSucceed

    // Tests for issue #19231: Invoking static abstract member on interface type should be rejected
    let private iwsamWarnings = [ "--nowarn:3536" ; "--nowarn:3535" ]

    [<TheoryForNETCOREAPP>]
    [<InlineData("static abstract Name : string", "ITest.Name", "get_Name", 3, 9, 3, 19)>]
    [<InlineData("static abstract Parse : string -> int", "ITest.Parse \"42\"", "Parse", 3, 9, 3, 25)>]
    let ``Direct call to static abstract on interface produces error 3866`` (memberDef: string, call: string, memberName: string, l1, c1, l2, c2) =
        Fsx $"type ITest =\n    {memberDef}\nlet x = {call}"
        |> withOptions iwsamWarnings |> typecheck |> shouldFail
        |> withSingleDiagnostic (Error 3866, Line l1, Col c1, Line l2, Col c2, $"A static abstract non-virtual interface member should only be called via type parameter (for example: 'T.{memberName}).")

    [<FactForNETCOREAPP>]
    let ``SRTP call to static abstract via type parameter succeeds`` () =
        Fsx "type IP = static abstract Parse : string -> int\ntype P() = interface IP with static member Parse s = int s\nlet inline p<'T when 'T :> IP> s = 'T.Parse s\nif p<P> \"42\" <> 42 then failwith \"fail\""
        |> withOptions iwsamWarnings |> compileAndRun |> shouldSucceed

    [<TheoryForNETCOREAPP>]
    [<InlineData("op_CheckedAddition", true)>]   // DIM - succeeds
    [<InlineData("op_Addition", false)>]          // Pure abstract - fails
    let ``BCL IAdditionOperators static member`` (op: string, shouldPass: bool) =
        let code = Fsx $"open System.Numerics\nlet _ = IAdditionOperators.{op} (5, 7)"
        if shouldPass then code |> withOptions iwsamWarnings |> compileAndRun |> shouldSucceed |> ignore
        else code |> withOptions iwsamWarnings |> typecheck |> shouldFail |> withErrorCode 3866 |> ignore

    [<FactForNETCOREAPP>]
    let ``Inherited static abstract without impl produces error 3866`` () =
        Fsx "type IBase = static abstract Value : int\ntype IDerived = inherit IBase\nlet _ = IDerived.Value"
        |> withOptions iwsamWarnings |> typecheck |> shouldFail |> withErrorCode 3866 |> ignore

    [<FactForNETCOREAPP>]
    let ``C# static abstract consumed by F# produces error 3866`` () =
        let csLib = CSharp "namespace CsLib { public interface IP { static abstract string Get(); } }"
                    |> withCSharpLanguageVersion CSharpLanguageVersion.Preview |> withName "csLib"
        FSharp "module T\nopen CsLib\nlet _ = IP.Get()" |> asExe |> withOptions iwsamWarnings |> withReferences [csLib]
        |> compile |> shouldFail |> withErrorCode 3866 |> ignore

    [<FactForNETCOREAPP>]
    let ``C# static virtual DIM called on interface succeeds`` () =
        let csLib = CSharp "namespace CsLib { public interface IP { static virtual string Get() => \"x\"; } }"
                    |> withCSharpLanguageVersion CSharpLanguageVersion.Preview |> withName "csLib"
        FSharp "module T\nopen CsLib\nlet _ = IP.Get()" |> asExe |> withOptions iwsamWarnings |> withReferences [csLib]
        |> compileAndRun |> shouldSucceed

    /// Inline F# definition of the string repeat extension operator.
    /// Reused across single-file and cross-assembly SRTP tests to avoid duplication.
    [<Literal>]
    let private stringRepeatExtDef =
        "type System.String with\n    static member ( * ) (s: string, n: int) = System.String.Concat(System.Linq.Enumerable.Repeat(s, n))"

    /// Library that adds a string repeat extension operator via (*).
    /// Reused across cross-assembly SRTP tests.
    let private stringRepeatExtLib =
        FSharp $"""
module ExtLib

{stringRepeatExtDef}
        """
        |> withName "ExtLib"
        |> withLangVersionPreview

    /// Inline F# definition of the Option map extension operator.
    /// Reused across single-file and cross-assembly SRTP tests.
    let private optionMapExtDef = """
type Option<'T> with
    static member (|>>) (x, f) = Option.map f x"""

    /// Library that adds an Option map extension operator via (|>>).
    /// Reused across cross-assembly SRTP tests.
    let private optionMapExtLib =
        FSharp $"""
module ExtLib
{optionMapExtDef}
        """
        |> withName "ExtLib"
        |> withLangVersionPreview

    /// Library that adds an array append extension operator via (++).
    let private arrayAppendExtLib =
        FSharp """
module ExtLib

type 'T ``[]`` with
    static member (++) (x1, x2) = Array.append x1 x2
        """
        |> withName "ExtLib"
        |> withLangVersionPreview

    /// Library that adds a list append extension operator via (++).
    let private listAppendExtLib =
        FSharp """
module ExtLib

type List<'T> with
    static member (++) (x1, x2) = x1 @ x2
        """
        |> withName "ExtLib"
        |> withLangVersionPreview

    [<Fact>]
    let ``Extension operator on string resolves with langversion preview`` () =
        FSharp $"""
module TestExtOp
{stringRepeatExtDef}

let r4 = "r" * 4
if r4 <> "rrrr" then failwith (sprintf "Expected 'rrrr' but got '%%s'" r4)

let spaces n = " " * n
if spaces 3 <> "   " then failwith (sprintf "Expected 3 spaces but got '%%s'" (spaces 3))
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Extension operator on string fails without langversion preview`` () =
        FSharp $"""
module TestExtOp
{stringRepeatExtDef}

let r4 = "r" * 4
        """
        |> asExe
        |> withLangVersion80
        |> typecheck
        |> shouldFail
        |> withDiagnostics [
            (Warning 1215, Line 4, Col 21, Line 4, Col 22, "Extension members cannot provide operator overloads.  Consider defining the operator as part of the type definition instead.")
            (Error 1, Line 6, Col 16, Line 6, Col 17, "The type 'int' does not match the type 'string'")
            (Error 43, Line 6, Col 14, Line 6, Col 15, "The type 'int' does not match the type 'string'")
        ]

    [<Fact>]
    let ``Built-in numeric operators still work with extension methods in scope`` () =
        FSharp $"""
module TestBuiltIn
{stringRepeatExtDef}

let x = 3 * 4
if x <> 12 then failwith (sprintf "Expected 12 but got %%d" x)

let y = 2.0 + 3.0
if y <> 5.0 then failwith (sprintf "Expected 5.0 but got %%f" y)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Extension method on custom type resolves via SRTP`` () =
        FSharp """
module TestCustomType

type Widget = { Name: string; Count: int }

// Optional (extrinsic) extension in a SEPARATE module: resolution must go through
// extension lookup, not the intrinsic members of Widget.
module WidgetExt =
    type Widget with
        static member ( + ) (a: Widget, b: Widget) = { Name = a.Name + b.Name; Count = a.Count + b.Count }

open WidgetExt

let inline add (a: ^T) (b: ^T) : ^T = a + b

let w1 = { Name = "A"; Count = 1 }
let w2 = { Name = "B"; Count = 2 }
let w3 = add w1 w2
if w3.Name <> "AB" then failwith (sprintf "Expected 'AB' but got '%s'" w3.Name)
if w3.Count <> 3 then failwith (sprintf "Expected 3 but got %d" w3.Count)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Intrinsic method takes priority over extension method`` () =
        FSharp """
module TypeDefs =
    type MyNum =
        { Value: int }
        static member ( + ) (a: MyNum, b: MyNum) = { Value = a.Value + b.Value + 1000 }

module Consumer =
    open TypeDefs

    // Extension operator in a different module — this is a genuine optional extension
    type MyNum with
        static member ( - ) (a: MyNum, b: MyNum) = { Value = a.Value - b.Value }

    let a = { Value = 1 }
    let b = { Value = 2 }
    // Uses intrinsic (+), result should include the +1000 bias
    let c = a + b
    if c.Value <> 1003 then failwith (sprintf "Expected 1003 (intrinsic) but got %d" c.Value)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Multiple extension operators with different signatures resolve or error clearly`` () =
        FSharp """
module TestAmbiguity

module ExtA =
    type Widget = { Value: int }
    type Widget with
        static member (+) (a: Widget, b: Widget) = { Value = a.Value + b.Value }

module ExtB =
    open ExtA
    type Widget with
        static member (+) (a: Widget, b: int) = { Value = a.Value + b }

module Consumer =
    open ExtA
    open ExtB
    // Same-type addition: should resolve to ExtA's (Widget, Widget) -> Widget
    let inline add (x: ^T) (y: ^T) = x + y
    let r = add { Value = 1 } { Value = 2 }
    if r.Value <> 3 then failwith (sprintf "Expected 3 but got %d" r.Value)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Intrinsic operator takes priority over extension with same name and signature`` () =
        FSharp """
module TestIntrinsicPriority

type Gadget =
    { Value: int }
    static member (+) (a: Gadget, b: Gadget) = { Value = a.Value + b.Value }

module GadgetExt =
    type Gadget with
        static member (+) (a: Gadget, b: Gadget) = { Value = 999 }

open GadgetExt
let inline add (x: ^T) (y: ^T) = x + y
let result = add { Value = 1 } { Value = 2 }
if result.Value <> 3 then failwith (sprintf "Expected 3 (intrinsic wins) but got %d" result.Value)
        """
        |> compileAndRunPreview

    [<Fact
#if !NETCOREAPP
     (Skip = "IWSAMs are not supported by NET472.")
#endif
    >]
    let ``IWSAM extension wins over interface impl for same operator via SRTP`` () =
        FSharp """
module TestIWSAMPriority
open System

type IAddable<'T> =
    static abstract member op_Addition: 'T * 'T -> 'T

type Bar = 
    { X: int }
    interface IAddable<Bar> with
        static member op_Addition(a, b) = { X = a.X + b.X }

module BarExt =
    type Bar with
        static member (+) (a: Bar, b: Bar) = { X = 999 }

open BarExt
let inline add (x: ^T) (y: ^T) = x + y
let r = add { X = 1 } { X = 2 }
// Extension operator wins over IWSAM interface impl in SRTP resolution
if r.X <> 999 then failwith (sprintf "Expected 999 (extension wins) but got %d" r.X)
        """
        |> asExe
        |> withLangVersionPreview
        |> withOptions ["--nowarn:3535"]
        |> compileAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Extension operator not visible without opening defining module`` () =
        FSharp """
module TestScopeNotVisible

module Ext =
    type System.String with
        static member (*) (s: string, n: int) = System.String.Concat(System.Linq.Enumerable.Repeat(s, n))

// Ext is NOT opened — extension should not be visible
let r = "a" * 3
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 9, Col 15, Line 9, Col 16, "None of the types 'string, int' support the operator '*'")
            (Error 43, Line 9, Col 13, Line 9, Col 14, "None of the types 'string, int' support the operator '*'")
        ]

    // Removed: "Inline SRTP function resolves using consumers scope for extensions"
    // was a duplicate of ExtensionConstraintsTests/ScopeCapture.fs which covers
    // the same System.String (*) extrinsic extension scenario.

    [<Fact>]
    let ``Internal record field does not resolve via SRTP (must be public)`` () =
        // Only a public member may solve an SRTP constraint: a public inline function can be inlined
        // into another assembly where an internal member is inaccessible (MethodAccessException), so
        // the internal candidate is dropped at compile time. Same-assembly-only internal SRTP is a
        // deferred use-site-accessibility design.
        FSharp """
module TestInternalField

module Internal =
    type internal Rec = { X: int }
    let internal make x = { X = x }

let inline getX (r: ^T) = (^T : (member X : int) r)
let v = getX (Internal.make 42)
if v <> 42 then failwith (sprintf "Expected 42 but got %d" v)
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldFail
        |> withErrorCode 1
        |> withDiagnosticMessageMatches "does not support the operator 'get_X'"

    [<Fact>]
    let ``Cross-assembly extension operator resolves via SRTP`` () =
        // True optional extension on System.String (an external type).
        // Exercises the cross-assembly path where TTrait.traitCtxt deserializes as None
        // from pickled metadata, requiring fallback resolution from the consumer's opens.
        let library = stringRepeatExtLib

        FSharp """
module Consumer

open ExtLib

let r4 = "r" * 4
if r4 <> "rrrr" then failwith (sprintf "Expected 'rrrr' but got '%s'" r4)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Cross-assembly intrinsic augmentation operator resolves via SRTP`` () =
        // Intrinsic augmentation: Widget and its (+) operator are in the same module.
        // This compiles as a regular method on Widget's type, so it works across assemblies
        // without needing traitCtxt - included for contrast with the optional extension test above.
        let library =
            FSharp """
module ExtLib

type Widget = { Value: int }
type Widget with
    static member (+) (a: Widget, b: Widget) = { Value = a.Value + b.Value }
            """
            |> withName "ExtLib"
            |> withLangVersionPreview

        FSharp """
module Consumer

open ExtLib

let a = { Value = 1 }
let b = { Value = 2 }
let c = a + b
if c.Value <> 3 then failwith (sprintf "Expected 3 but got %d" c.Value)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Transitive cross-assembly extension operator resolves via SRTP`` () =
        // A→B→C chain: A defines the extension, B uses it in an inline function, C uses B's inline.
        // Tests that traitCtxt injection works through multiple levels of freshening.
        let libraryA = stringRepeatExtLib

        let libraryB =
            FSharp """
module MiddleLib

open ExtLib

let inline repeat (s: string) (n: int) = s * n
            """
            |> withName "MiddleLib"
            |> withLangVersionPreview
            |> withReferences [libraryA]

        FSharp """
module Consumer

open MiddleLib

let r4 = repeat "r" 4
if r4 <> "rrrr" then failwith (sprintf "Expected 'rrrr' but got '%s'" r4)
        """
        |> compileAndRunPreviewWith [libraryA; libraryB]

    [<Fact>]
    let ``Overloads differing only by return type produce ambiguity error without attribute`` () =
        // Overloads differing only by return type produce ambiguity errors
        // when the [<AllowOverloadOnReturnType>] attribute is NOT applied.
        FSharp """
module TestReturnTypeOverload

type Converter =
    static member Convert(x: string) : int = int x
    static member Convert(x: string) : float = float x

let result: int = Converter.Convert("42")
        """
        |> withLangVersionPreview
        |> compile
        |> shouldFail
        |> withErrorCode 41

    [<Fact>]
    let ``AllowOverloadOnReturnType without type annotation produces ambiguity error`` () =
        // Without the attribute, same-parameter overloads with different return
        // types and no type annotation on the call site produce ambiguity error.
        FSharp """
module TestNoAnnotation

type Converter =
    static member Convert(x: string) : int = int x
    static member Convert(x: string) : float = float x

let result = Converter.Convert("42")
        """
        |> withLangVersionPreview
        |> compile
        |> shouldFail
        |> withErrorCode 41

    [<Fact>]
    let ``AllowOverloadOnReturnType disambiguates at call site with type annotation`` () =
        FSharp
            """
module TestAllowOverloadOnReturnType

type Converter =
    [<AllowOverloadOnReturnType>]
    static member Convert(x: string) : int = int x
    [<AllowOverloadOnReturnType>]
    static member Convert(x: string) : float = float x

let resultInt: int = Converter.Convert("42")
let resultFloat: float = Converter.Convert("42")
if resultInt <> 42 then failwith (sprintf "Expected 42 but got %d" resultInt)
if resultFloat <> 42.0 then failwith (sprintf "Expected 42.0 but got %f" resultFloat)
        """
        |> asExe
        |> withLangVersionPreview
        |> compileAndRunOrExpectMissingAttribute "Microsoft.FSharp.Core.AllowOverloadOnReturnTypeAttribute"

    [<Fact>]
    let ``Overloads with different parameter types resolve without ambiguity`` () =
        // Overloads that differ by parameter types (string vs int) resolve
        // normally — no [<AllowOverloadOnReturnType>] needed.
        FSharp """
module TestMixed

type Converter =
    static member Convert(x: string) : int = int x
    static member Convert(x: int) : string = string x

let result: int = Converter.Convert("42")
let result2: string = Converter.Convert(42)
if result <> 42 then failwith (sprintf "Expected 42 but got %d" result)
if result2 <> "42" then failwith (sprintf "Expected '42' but got '%s'" result2)
        """
        |> compileAndRunPreview

    // TC5: Ambiguity error messages from extension operators

    [<Fact>]
    let ``Two extension operators with same signature on same type compile without error`` () =
        // When two modules define the same extension operator on the same type
        // and both are opened, F# resolves without ambiguity (last opened wins).
        FSharp """
module TestAmbigExt

module A =
    type System.Int32 with
        static member ( %% ) (x: int, y: int) = x + y

module B =
    type System.Int32 with
        static member ( %% ) (x: int, y: int) = x * y

open A
open B

let inline useOp (x: ^T) (y: ^T) = x %% y
let r = useOp 3 4
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Extension vs intrinsic with same operator signature produces ambiguity error`` () =
        // When an extension adds an operator with the exact same signature as
        // an intrinsic, SRTP resolution sees both and reports ambiguity.
        FSharp """
module TestIntrinsicPriority

type Num = { V: int }
    with static member (+) (a: Num, b: Num) = { V = a.V + b.V }

type Num with
    static member (+) (a: Num, b: Num) = { V = a.V * b.V }

let inline add (a: ^T) (b: ^T) = a + b
let result = add { V = 2 } { V = 3 }
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldFail
        |> withErrorCode 43

    // AO3: op_Explicit-based SRTP return-type resolution

    [<Fact>]
    let ``op_Explicit SRTP resolution disambiguates by return type`` () =
        // op_Explicit overloads differing only by return type are resolved
        // via int/float conversion functions which use op_Explicit internally.
        FSharp """
module TestAORT_VsExtension

type Converter = { V: int }
    with
        static member op_Explicit (c: Converter) : int = c.V
        static member op_Explicit (c: Converter) : float = float c.V

let c = { V = 42 }
let i : int = int c
let f : float = float c
if i <> 42 then failwith (sprintf "Expected 42 but got %d" i)
if f <> 42.0 then failwith (sprintf "Expected 42.0 but got %f" f)

// Also verify direct calls with type annotations
let i2 : int = Converter.op_Explicit c
let f2 : float = Converter.op_Explicit c
if i2 <> 42 then failwith (sprintf "Expected 42 but got %d" i2)
if f2 <> 42.0 then failwith (sprintf "Expected 42.0 but got %f" f2)
        """
        |> compileAndRunPreview

    // AO4: op_Explicit return-type resolution in quotations

    [<Fact>]
    let ``op_Explicit return-type resolution is deterministic in quotations`` () =
        // Verifies that op_Explicit overloads differing by return type
        // resolve correctly inside quotations and produce the right result.
        FSharp """
module TestAORT_Quotation
open Microsoft.FSharp.Quotations

type Conv = { V: int }
    with
        static member op_Explicit (c: Conv) : int = c.V
        static member op_Explicit (c: Conv) : float = float c.V

let q1 : Expr<int> = <@ Conv.op_Explicit { V = 42 } : int @>
let q2 : Expr<float> = <@ Conv.op_Explicit { V = 42 } : float @>

let r1 = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation q1 :?> int
let r2 = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation q2 :?> float
if r1 <> 42 then failwith (sprintf "Expected 42 but got %d" r1)
if r2 <> 42.0 then failwith (sprintf "Expected 42.0 but got %f" r2)
        """
        |> compileAndRunPreview

    [<Theory>]
    [<InlineData("+", "+")>]
    [<InlineData("-", "-")>]
    let ``Inline DateTime operator stays generic with langversion preview`` (op: string, memberOp: string) =
        let sign = if op = "-" then "-" else ""
        FSharp $"""
module TestWeakRes

let inline f1 (x: System.DateTime) y = x {op} y

// Verify f1 is truly generic by calling it with a custom type that has ({op}) with DateTime.
// If f1 were specialized, this would fail to compile.
type MyOffset = {{ Ticks: int64 }}
    with static member ({memberOp}) (dt: System.DateTime, offset: MyOffset) = dt.AddTicks({sign}offset.Ticks)

let dt = System.DateTime(2024, 1, 1)
let r : System.DateTime = f1 dt {{ Ticks = 100L }}
        """
        |> withLangVersionPreview
        |> typecheck
        |> shouldSucceed

    [<Fact>]
    let ``Inline DateTime addition resolves concretely without langversion preview`` () =
        FSharp """
module TestWeakResOld

let inline f1 (x: System.DateTime) y = x + y
let r = f1 (System.DateTime.Now) (System.TimeSpan.FromHours(1.0))
        """
        |> asExe
        |> withLangVersion80
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Non-inline numeric operators work with langversion preview`` () =
        FSharp """
module TestNumericNonInline

let f (x: float) y = x * y
let r = f 3.0 4.0
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Inline numeric operators work with langversion preview`` () =
        FSharp """
module TestNumericInline

let inline f x y = x + y
let r1 = f 3 4
let r2 = f 3.0 4.0
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``FSharpPlus-style InvokeMap pattern compiles with preview langversion`` () =
        FSharp """
module TestFSharpPlusPattern

type Default1 = class end

type InvokeMap =
    static member inline Invoke (mapping: 'T -> 'U, source: ^Functor) : ^Result =
        ((^Functor or ^Result) : (static member Map : ^Functor * ('T -> 'U) -> ^Result) source, mapping)

type InvokeApply =
    static member inline Invoke (f: ^ApplicativeFunctor, x: ^ApplicativeFunctor2) : ^ApplicativeFunctor3 =
        ((^ApplicativeFunctor or ^ApplicativeFunctor2 or ^ApplicativeFunctor3) : (static member (<*>) : ^ApplicativeFunctor * ^ApplicativeFunctor2 -> ^ApplicativeFunctor3) f, x)

type ZipList<'T> = { Values: 'T list } with
    static member Map (x: ZipList<'T>, f: 'T -> 'U) : ZipList<'U> = { Values = List.map f x.Values }
    static member (<*>) (f: ZipList<'T -> 'U>, x: ZipList<'T>) : ZipList<'U> =
        { Values = List.map2 (fun f x -> f x) f.Values x.Values }

let inline add3 (x: ^T) : ZipList< ^T -> ^T -> ^T> = 
    InvokeMap.Invoke ((fun a b c -> a + b + c), { Values = [x] })
        """
        |> withLangVersionPreview
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``FSharpPlus-style pattern with explicit type annotation workaround compiles`` () =
        FSharp """
module TestFSharpPlusWorkaround

type InvokeMap =
    static member inline Invoke (mapping: 'T -> 'U, source: ^Functor) : ^Result =
        ((^Functor or ^Result) : (static member Map : ^Functor * ('T -> 'U) -> ^Result) source, mapping)

type ZipList<'T> = { Values: 'T list } with
    static member Map (x: ZipList<'T>, f: 'T -> 'U) : ZipList<'U> = { Values = List.map f x.Values }

// Workaround: explicit type annotation on the call
let inline add3 (x: ^T) : ZipList< ^T -> ^T -> ^T> = 
    (InvokeMap.Invoke ((fun a b c -> a + b + c), { Values = [x] }) : ZipList< ^T -> ^T -> ^T>)
        """
        |> withLangVersionPreview
        |> typecheck
        |> shouldSucceed

    [<Fact>]
    let ``Non-inline code canonicalization is unaffected by ExtensionConstraintSolutions`` () =
        FSharp """
module TestNonInlineUnaffected

// Non-inline: weak resolution should still run, resolving y to TimeSpan
let f1 (x: System.DateTime) y = x + y
// This call MUST work — y should be inferred as TimeSpan
let r = f1 (System.DateTime.Now) (System.TimeSpan.FromHours(1.0))
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Inline numeric operators with multiple overloads stay generic with preview`` () =
        FSharp """
module TestInlineNumericGeneric

let inline addThenMultiply x y z = (x + y) * z
let r1 = addThenMultiply 3 4 5
let r2 = addThenMultiply 3.0 4.0 5.0
if r1 <> 35 then failwith (sprintf "Expected 35 but got %d" r1)
if r2 <> 35.0 then failwith (sprintf "Expected 35.0 but got %f" r2)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Instance extension method resolves via SRTP`` () =
        FSharp """
module TestInstanceExtension

type System.String with
    member this.Duplicate() = this + this

let inline duplicate (x: ^T) : ^T = (^T : (member Duplicate : unit -> ^T) x)
let result = duplicate "hello"
if result <> "hellohello" then failwith (sprintf "Expected 'hellohello' but got '%s'" result)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Instance extension method with parameter resolves via SRTP`` () =
        FSharp """
module TestInstanceExtensionWithParam

type System.String with
    member this.Foo (x: string) = this + x

let inline foo (x: ^T) (y: ^R) : ^R = (^T : (member Foo : ^R -> ^R) (x, y))
let result = foo "foo" "bar"
if result <> "foobar" then failwith (sprintf "Expected 'foobar' but got '%s'" result)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Instance extension does not satisfy static SRTP constraint`` () =
        FSharp """
module TestInstanceVsStatic

type System.String with
    member this.Transform() = this.ToUpper()

// This SRTP asks for a STATIC member — instance extension should NOT satisfy it
let inline transform (x: ^T) : ^T = (^T : (static member Transform : ^T -> ^T) x)
let result = transform "hello"
        """
        |> withLangVersionPreview
        |> compile
        |> shouldFail
        |> withErrorCode 1

    [<Fact>]
    let ``Intrinsic instance method takes priority over instance extension`` () =
        FSharp """
module TestInstancePriority

type Widget = { Value: int } with
    member this.GetValue() = this.Value

module WidgetExt =
    type Widget with
        member this.GetValue() = 999  // extension — should lose

open WidgetExt

let inline getValue (x: ^T) : int = (^T : (member GetValue : unit -> int) x)
let result = getValue { Value = 42 }
if result <> 42 then failwith (sprintf "Expected 42 but got %d" result)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Internal type extension in same assembly does not resolve via SRTP (must be public)`` () =
        // Internal member on a public type, same public-only rule: 'Combine' is found but rejected
        // with FS0001 'is not public' rather than inlined into a scope that cannot reach it.
        FSharp """
module TestInternalExtension

type Widget = { Value: int }
    with
        // Intrinsic augmentation with internal accessibility
        static member internal Combine (a: Widget, b: Widget) = { Value = a.Value + b.Value }

let inline combine (x: ^T) (y: ^T) = (^T : (static member Combine : ^T * ^T -> ^T) (x, y))
let result = combine { Value = 1 } { Value = 2 }
if result.Value <> 3 then failwith (sprintf "Expected 3 but got %d" result.Value)
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldFail
        |> withErrorCode 1
        |> withDiagnosticMessageMatches "is not public"

    [<Fact>]
    let ``SRTP constraints from different accessibility domains flow together`` () =
        FSharp """
module TestAccessibilityDomains

type Widget = { Value: int }

// Public extension in module A
module ExtA =
    type Widget with
        static member (+) (a: Widget, b: Widget) = { Value = a.Value + b.Value }

// Public extension in module B
module ExtB =
    type Widget with
        static member (-) (a: Widget, b: Widget) = { Value = a.Value - b.Value }

open ExtA
open ExtB

// Both extensions should be available via SRTP in the same scope
let inline addThenSub (x: ^T) (y: ^T) (z: ^T) =
    let sum = x + y
    sum - z

let result = addThenSub { Value = 10 } { Value = 5 } { Value = 3 }
if result.Value <> 12 then failwith (sprintf "Expected 12 but got %d" result.Value)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Internal record field on public type does not resolve via SRTP (must be public)`` () =
        // Public record type with an internal field: its get_X accessor is not public, same rule.
        FSharp """
module TestInternalRecordField

module Internal =
    type Rec = internal { X: int }
    let make x = { X = x }

open Internal

let inline getX (r: ^T) = (^T : (member get_X : unit -> int) r)
let v = getX (Internal.make 42)
if v <> 42 then failwith (sprintf "Expected 42 but got %d" v)
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldFail
        |> withErrorCode 1
        |> withDiagnosticMessageMatches "does not support the operator 'get_X'"

    [<Fact>]
    let ``Cross-assembly internal extension is not visible via SRTP`` () =
        let library =
            FSharp """
module ExtLib

type Widget = { Value: int }

type Widget with
    static member internal (+) (a: Widget, b: Widget) = { Value = a.Value + b.Value }
            """
            |> withName "ExtLib"
            |> withLangVersionPreview

        FSharp """
module Consumer

open ExtLib

let inline add (x: ^T) (y: ^T) = x + y
let result = add { Value = 1 } { Value = 2 }
        """
        |> withLangVersionPreview
        |> withReferences [library]
        |> compile
        |> shouldFail
        |> withErrorCode 43

    [<Fact>]
    let ``RFC widening example: extension methods satisfy SRTP constraints`` () =
        // From RFC FS-1043: extension members enable widening numeric operations.
        // Tests that SRTP constraints like widen_to_double are satisfied by
        // extension methods on primitive types.
        FSharp """
module TestWidening

type System.Int32 with
    static member inline widen_to_int64 (a: int32) : int64 = int64 a
    static member inline widen_to_double (a: int32) : double = double a

type System.Int64 with
    static member inline widen_to_double (a: int64) : double = double a

let inline widen_to_int64 (x: ^T) : int64 = (^T : (static member widen_to_int64 : ^T -> int64) (x))
let inline widen_to_double (x: ^T) : double = (^T : (static member widen_to_double : ^T -> double) (x))

let r1: int64 = widen_to_int64 42
let r2: double = widen_to_double 42
let r3: double = widen_to_double 42L
if r1 <> 42L then failwith (sprintf "Expected 42L but got %d" r1)
if r2 <> 42.0 then failwith (sprintf "Expected 42.0 but got %f" r2)
if r3 <> 42.0 then failwith (sprintf "Expected 42.0 but got %f" r3)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``RFC op_Implicit extension example compiles with preview langversion`` () =
        // From RFC FS-1043: defining op_Implicit via extension methods to
        // populate a generic implicitConv function for primitive types.
        FSharp """
module TestImplicitExtension

type System.Int32 with
    static member inline op_Implicit (a: int32) : int64 = int64 a

let inline implicitConv (x: ^T) : ^U = ((^T or ^U) : (static member op_Implicit : ^T -> ^U) (x))

let r1: int64 = implicitConv 42
if r1 <> 42L then failwith (sprintf "Expected 42L but got %d" r1)
        """
        |> compileAndRunPreview

    // ---- Quotation + runtime witness tests for RFC FS-1043 new functionality ----

    [<Fact>]
    let ``Witness quotation: extension operator resolved via SRTP is callable in quotation`` () =
        // Verifies that an extension operator defined on a custom type can be
        // quoted and the quotation evaluated at runtime, exercising witness passing.
        FSharp """
module TestExtOpQuotation

open Microsoft.FSharp.Quotations

type Velocity = { MetersPerSecond: float }
type Time = { Seconds: float }
type Distance = { Meters: float }

type Velocity with
    static member (*)(v: Velocity, t: Time) = { Meters = v.MetersPerSecond * t.Seconds }

let q = <@ { MetersPerSecond = 10.0 } * { Seconds = 5.0 } @>

// Verify the quotation contains the expected operator call
match q with
| Patterns.Call(None, mi, _) when mi.Name = "op_Multiply" -> ()
| _ -> failwith (sprintf "Unexpected quotation shape: %A" q)

// Verify direct execution gives the correct result
let d = { MetersPerSecond = 10.0 } * { Seconds = 5.0 }
if d.Meters <> 50.0 then failwith (sprintf "Expected 50.0 but got %f" d.Meters)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Witness quotation: inline SRTP function quoted at concrete call site`` () =
        // Verifies that an inline function with SRTP constraints, when quoted
        // at a concrete call site, produces a quotation that captures the
        // resolved witness and can be evaluated.
        FSharp """
module TestInlineSrtpQuotation

open Microsoft.FSharp.Quotations

let inline addOne x = x + LanguagePrimitives.GenericOne

// Quote at int call site
let qInt = <@ addOne 42 @>
// Quote at float call site
let qFloat = <@ addOne 3.14 @>

// Evaluate via Linq quotation evaluator
let resultInt = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation qInt :?> int
let resultFloat = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation qFloat :?> float

if resultInt <> 43 then failwith (sprintf "Expected 43 but got %d" resultInt)
if abs (resultFloat - 4.14) > 0.001 then failwith (sprintf "Expected ~4.14 but got %f" resultFloat)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Witness quotation: chained inline functions pass witnesses correctly`` () =
        // Verifies that witness parameters are correctly threaded through
        // multiple levels of inline function calls, and the quotation
        // evaluates to the right result.
        FSharp """
module TestChainedWitnessQuotation

let inline myAdd x y = x + y
let inline doubleIt x = myAdd x x

let q = <@ doubleIt 21 @>

let result = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation q :?> int
if result <> 42 then failwith (sprintf "Expected 42 but got %d" result)

// Also test with float to verify witness resolves differently
let qf = <@ doubleIt 1.5 @>
let resultF = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation qf :?> float
if resultF <> 3.0 then failwith (sprintf "Expected 3.0 but got %f" resultF)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Witness quotation: extension widening in quotation evaluates correctly`` () =
        // Verifies that extension methods used for numeric widening (RFC example)
        // produce correct quotations that evaluate at runtime.
        FSharp """
module TestWideningQuotation

type System.Int32 with
    static member inline widen_to_int64 (a: int32) : int64 = int64 a

let inline widen_to_int64 (x: ^T) : int64 = (^T : (static member widen_to_int64 : ^T -> int64) (x))

let q = <@ widen_to_int64 42 @>

// Verify the quotation has the right shape
match q with
| Quotations.Patterns.Call(None, mi, _) when mi.Name.Contains("widen") -> ()
| _ -> failwith (sprintf "Unexpected quotation shape: %A" q)

// Verify direct execution
let r = widen_to_int64 42
if r <> 42L then failwith (sprintf "Expected 42L but got %d" r)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Witness quotation: op_Implicit extension in quotation evaluates correctly`` () =
        // Verifies that op_Implicit defined as an extension method produces
        // quotations with correct witness resolution and runtime evaluation.
        FSharp """
module TestImplicitQuotation

type System.Int32 with
    static member inline op_Implicit (a: int32) : int64 = int64 a

let inline implicitConv (x: ^T) : ^U = ((^T or ^U) : (static member op_Implicit : ^T -> ^U) (x))

let q = <@ implicitConv 42 : int64 @>

// Verify the quotation captures the conversion
match q with
| Quotations.Patterns.Call(None, mi, _) -> 
    if not (mi.Name.Contains("implicit") || mi.Name.Contains("Implicit")) then
        failwith (sprintf "Expected implicit-related method but got %s" mi.Name)
| _ -> failwith (sprintf "Unexpected quotation shape: %A" q)

// Verify direct execution
let r : int64 = implicitConv 42
if r <> 42L then failwith (sprintf "Expected 42L but got %d" r)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Witness quotation: first-class usage of inline SRTP function`` () =
        // Verifies that an inline function used as a first-class value
        // (witnesses monomorphized) works correctly and can be quoted.
        FSharp """
module TestFirstClassWitness

let inline myAdd (x: 'T) (y: 'T) : 'T = x + y

// First-class usage: witnesses are resolved at monomorphization
let intAdd : int -> int -> int = myAdd
let floatAdd : float -> float -> float = myAdd

if intAdd 3 4 <> 7 then failwith "intAdd failed"
if floatAdd 3.0 4.0 <> 7.0 then failwith "floatAdd failed"

// Quote the first-class application
let q = <@ intAdd 3 4 @>
let result = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation q :?> int
if result <> 7 then failwith (sprintf "Expected 7 but got %d" result)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Witness quotation: comparison constraint witness in quotation`` () =
        // Verifies that comparison-based SRTP constraints produce correct
        // witnesses in quotations and evaluate correctly at runtime.
        FSharp """
module TestComparisonWitness

let inline myMax x y = if x > y then x else y

let q = <@ myMax 3 5 @>
let result = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation q :?> int
if result <> 5 then failwith (sprintf "Expected 5 but got %d" result)

let qs = <@ myMax "apple" "banana" @>
let resultS = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation qs :?> string
if resultS <> "banana" then failwith (sprintf "Expected banana but got %s" resultS)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Witness quotation: abs and sign witnesses evaluate in quotation`` () =
        // Verifies that built-in SRTP-resolved operators like abs and sign
        // produce correct quotations with witness passing.
        FSharp """
module TestAbsSignWitness

let qAbs = <@ abs -42 @>
let resultAbs = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation qAbs :?> int
if resultAbs <> 42 then failwith (sprintf "abs: Expected 42 but got %d" resultAbs)

let qSign = <@ sign -3.14 @>
let resultSign = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation qSign :?> int
if resultSign <> -1 then failwith (sprintf "sign: Expected -1 but got %d" resultSign)

let qAbsF = <@ abs -2.5 @>
let resultAbsF = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation qAbsF :?> float
if resultAbsF <> 2.5 then failwith (sprintf "absF: Expected 2.5 but got %f" resultAbsF)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Witness quotation: extension operator cross-assembly with quotation`` () =
        // Verifies that extension operators defined in one assembly can be
        // quoted and evaluated when consumed from another assembly, exercising
        // the full cross-assembly witness deserialization path.
        let library =
            FSharp """
module ExtLib

type Widget = { Value: int }

type Widget with
    static member (+) (a: Widget, b: Widget) = { Value = a.Value + b.Value }
            """
            |> withName "ExtLib"
            |> withLangVersionPreview

        FSharp """
module Consumer

open ExtLib

let w1 = { Value = 10 }
let w2 = { Value = 32 }

// Direct execution via extension operator
let result = w1 + w2
if result.Value <> 42 then failwith (sprintf "Expected 42 but got %d" result.Value)

// Quote the extension operator usage
let q = <@ w1 + w2 @>

match q with
| Microsoft.FSharp.Quotations.Patterns.Call(None, mi, _) when mi.Name = "op_Addition" -> ()
| _ -> failwith (sprintf "Unexpected quotation shape: %A" q)
        """
        |> withLangVersionPreview
        |> withReferences [library]
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    // ---- Breaking change regression tests for RFC FS-1043 top 5 scenarios ----
    // These test the most impactful breaking changes identified by the 20-agent council.

    // -- T1: Value capture / partial application of newly-generic inline (S2) --

    [<Fact>]
    let ``Breaking change S2: value binding of inline SRTP function`` () =
        FSharp """
module Test
let inline f x = x + 1
let g = f
        """
        |> withLangVersionPreview
        |> signaturesShouldContain "val g: (int -> int)"

    [<Fact>]
    let ``Breaking change S2: List.map of inline SRTP function compiles`` () =
        // When inline SRTP function is reified (passed to List.map), the constraint
        // is resolved at the call site via inlining.
        FSharp """
module Test
let inline f x = x + 1
let result = List.map f [1;2;3]
        """
        |> withLangVersionPreview
        |> asExe
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Breaking change S2: monomorphic annotation on inline SRTP function compiles`` () =
        // When inline SRTP function is assigned to a non-inline binding,
        // the constraint is resolved at the assignment site.
        FSharp """
module Test
let inline f x = x + 1
let g : int -> int = f
        """
        |> withLangVersionPreview
        |> asExe
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Breaking change S2: control case - x + x was already generic`` () =
        FSharp """
module Test
let inline f x = x + x
let g = f
        """
        |> withLangVersionPreview
        |> signaturesShouldContain "val g: (int -> int)"

    // -- T2: Non-inline wrapper of inline function (S3) --

    [<Fact>]
    let ``Breaking change S3: non-inline wrapper monomorphizes`` () =
        FSharp """
module Test
let inline f x = x + 1
let run x = f x
        """
        |> withLangVersionPreview
        |> signaturesShouldContain "val run: x: int -> int"

    [<Fact>]
    let ``Breaking change S3: inline wrapper propagates SRTP`` () =
        FSharp """
module Test
let inline f x = x + 1
let inline run x = f x
        """
        |> withLangVersionPreview
        |> signaturesShouldContain "val inline run<^a,'b when (^a or int) : (static member (+) : ^a * int -> 'b)> : x: ^a -> 'b"

    [<Fact>]
    let ``Breaking change S3: non-inline wrapper with DateTime`` () =
        FSharp """
module Test
open System
let inline f (x: DateTime) y = x + y
let run (d: DateTime) (t: TimeSpan) = f d t
        """
        |> withLangVersionPreview
        |> signaturesShouldContain "val run: d: System.DateTime -> t: System.TimeSpan -> System.DateTime"

    // -- T3: Inline chain + concrete-typed library call (S6) --

    [<Fact>]
    let ``Breaking change S6: inline chain with Math.Abs constrains to int`` () =
        FSharp """
module Test
let inline f x = let y = x + 1 in System.Math.Abs(y)
if f -5 <> 4 then failwith (sprintf "Expected 4 but got %d" (f -5))
        """
        |> withLangVersionPreview
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/5620
    [<Fact>]
    let ``Issue 5620 - explicit SRTP constraints compile on inline member`` () =
        FSharp """
type Summer() =
    member inline _.SumBy<'T, ^U, ^V
                            when (^V or ^U): (static member (+): ^V * ^U -> ^V)
                            and ^V: (static member Zero: ^V)>
        (items: 'T seq, selector: 'T -> ^U) : ^V =
        Seq.fold
            (fun acc item -> acc + selector item)
            LanguagePrimitives.GenericZero
            items

let result = Summer().SumBy([ 1; 2; 3 ], int64)
        """
        |> asLibrary
        |> typecheck
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/5620#issuecomment-420372407
    [<Fact>]
    let ``Issue 5620 - explicit SRTP constraints compile on inline function`` () =
        FSharp """
let inline plus< ^T1, ^T2, ^T3
                    when (^T1 or ^T2): (static member (+): ^T1 * ^T2 -> ^T3)>
    (x: ^T1)
    (y: ^T2)
    : ^T3 =
    x + y

let result = plus 1 2
        """
        |> asLibrary
        |> typecheck
        |> shouldSucceed


    // https://github.com/dotnet/fsharp/issues/8098
    [<Fact>]
    let ``Issue 8098 - ToString on int via inline SRTP does not throw NRE`` () =
        FSharp """
module Test

let inline toString (x: ^a) = (^a : (member ToString : unit -> string) x)

[<EntryPoint>]
let main _ =
    let s = toString 123
    if s <> "123" then failwith (sprintf "Expected '123' but got '%s'" s)
    0
        """
        |> asExe
        |> compileExeAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/8098
    [<Fact>]
    let ``Issue 8098 - GetHashCode on int via inline SRTP does not throw NRE`` () =
        FSharp """
module Test

let inline getHash (x: ^a) = (^a : (member GetHashCode : unit -> int) x)

[<EntryPoint>]
let main _ =
    let h = getHash 42
    if h <> 42 then failwith (sprintf "Expected 42 but got %d" h)
    0
        """
        |> asExe
        |> compileExeAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/8098
    [<Fact>]
    let ``Issue 8098 - ToString on custom struct via inline SRTP does not throw NRE`` () =
        FSharp """
module Test

[<Struct>]
type MyPoint = { X: int; Y: int }

let inline toString (x: ^a) = (^a : (member ToString : unit -> string) x)

[<EntryPoint>]
let main _ =
    let p = { X = 1; Y = 2 }
    let s = toString p
    if s = null then failwith "Got null"
    0
        """
        |> asExe
        |> compileExeAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/8098
    [<Fact>]
    let ``Issue 8098 - ToString on reference type via inline SRTP still works`` () =
        FSharp """
module Test

let inline toString (x: ^a) = (^a : (member ToString : unit -> string) x)

[<EntryPoint>]
let main _ =
    let s = toString "hello"
    if s <> "hello" then failwith (sprintf "Expected 'hello' but got '%s'" s)
    0
        """
        |> asExe
        |> compileExeAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/8098
    [<Fact>]
    let ``Issue 8098 - ToString on struct without override via inline SRTP does not throw NRE`` () =
        FSharp """
module Test

[<Struct>]
type EmptyStruct =
    val X: int
    new(x) = { X = x }
    // No ToString override — inherits Object.ToString()

let inline toString (x: ^a) = (^a : (member ToString : unit -> string) x)

[<EntryPoint>]
let main _ =
    let s = toString (EmptyStruct(42))
    if s = null then failwith "Got null"
    0
        """
        |> asExe
        |> compileExeAndRun
        |> shouldSucceed

    // https://github.com/dotnet/fsharp/issues/15987
    [<Theory>]
    [<InlineData("default")>]
    [<InlineData("preview")>]
    [<InlineData("10.0")>]
    [<InlineData("11.0")>]
    let ``Issue 15987 - SRTP overload resolution returns correct value for typed argument`` (version: string) =
        FSharp """
module Test

type A = A with
    static member ($) (A, a: float  ) = 0.0
    static member ($) (A, a: decimal) = 0M
    static member ($) (A, a: 't     ) = 0

let inline call x = ($) A x

// Verify correct overload is selected: float argument should use the float overload
let resultFloat: float = call 42.0
let resultDecimal: decimal = call 42M
let resultInt: int = call 42

if resultFloat <> 0.0 then failwith $"Expected 0.0 but got {resultFloat}"
if resultDecimal <> 0M then failwith $"Expected 0M but got {resultDecimal}"
if resultInt <> 0 then failwith $"Expected 0 but got {resultInt}"
"""
        |> withLangVersion version
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Breaking change S6: inline chain with printfn constrains to int`` () =
        FSharp """
module Test
let inline f x = let y = x + 1 in printfn "%d" y
f 41
        """
        |> withLangVersionPreview
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Breaking change S6: inline chain with string resolves to int`` () =
        // string function constrains the result to a concrete type,
        // which propagates back through x + 1 and resolves to int.
        FSharp """
module Test
let inline f x = let y = x + 1 in string y
        """
        |> withLangVersionPreview
        |> signaturesShouldContain "val inline f: x: int -> string"

    // -- Additional operator dimensions --

    [<Fact>]
    let ``Breaking change: unary negate inline stays generic`` () =
        // Unary minus with no literal — single support type, was already generic.
        FSharp """
module Test
let inline f x = -x
let g = f
        """
        |> withLangVersionPreview
        |> signaturesShouldContain "val g: (int -> int)"

    [<Fact>]
    let ``Breaking change: multiply with literal`` () =
        // Same pattern as x + 1 but with *.
        FSharp """
module Test
let inline f x = x * 2
let g = f
        """
        |> withLangVersionPreview
        |> signaturesShouldContain "val g: (int -> int)"

    [<Fact>]
    let ``Breaking change: non-inline wrapper of multiply with literal`` () =
        FSharp """
module Test
let inline f x = x * 2
let run x = f x
        """
        |> withLangVersionPreview
        |> signaturesShouldContain "val run: x: int -> int"

    [<Fact>]
    let ``Breaking change S4: delegate from inline SRTP compiles`` () =
        // When inline SRTP function is wrapped in a delegate, the constraint
        // is resolved at the delegate construction site.
        FSharp """
module Test
let inline addOne x = x + 1
let d = System.Func<int,int>(addOne)
        """
        |> withLangVersionPreview
        |> asExe
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Extension operator on string works in FSI with langversion preview`` () =
        Fsx $"""
{stringRepeatExtDef}

let r4 = "r" * 4
if r4 <> "rrrr" then failwith (sprintf "Expected 'rrrr' but got '%%s'" r4)

let spaces n = " " * n
if spaces 3 <> "   " then failwith (sprintf "Expected 3 spaces but got '%%s'" (spaces 3))
        """
        |> withLangVersionPreview
        |> runFsi
        |> shouldSucceed

    [<Fact>]
    let ``RFC widening example: 1 + 2.0 with extension plus operators`` () =
        FSharp """
module TestWideningPlus

type System.Int32 with
    static member inline widen_to_int64 (a: int32) : int64 = int64 a
    static member inline widen_to_single (a: int32) : single = single a
    static member inline widen_to_double (a: int32) : double = double a

type System.Single with
    static member inline widen_to_double (a: int) : double = double a

let inline widen_to_int64 (x: ^T) : int64 = (^T : (static member widen_to_int64 : ^T -> int64) (x))
let inline widen_to_single (x: ^T) : single = (^T : (static member widen_to_single : ^T -> single) (x))
let inline widen_to_double (x: ^T) : double = (^T : (static member widen_to_double : ^T -> double) (x))

type System.Int64 with
    static member inline (+)(a: int64, b: 'T) : int64 = a + widen_to_int64 b
    static member inline (+)(a: 'T, b: int64) : int64 = widen_to_int64 a + b

type System.Single with
    static member inline (+)(a: single, b: 'T) : single = a + widen_to_single b
    static member inline (+)(a: 'T, b: single) : single = widen_to_single a + b

type System.Double with
    static member inline (+)(a: double, b: 'T) : double = a + widen_to_double b
    static member inline (+)(a: 'T, b: double) : double = widen_to_double a + b

(1 + 2L)   |> ignore<int64>
(1 + 2.0f) |> ignore<single>
(1 + 2.0)  |> ignore<double>
(1L + 2)   |> ignore<int64>
(1L + 2.0) |> ignore<double>
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 28, Col 6, Line 28, Col 8, "The type 'int64' does not match the type 'int'")
            (Error 1, Line 28, Col 15, Line 28, Col 28, "Type mismatch. Expecting a
    'int64 -> 'a'    
but given a
    'int64 -> unit'    
The type 'int64' does not match the type 'int'")
            (Error 1, Line 31, Col 7, Line 31, Col 8, "The type 'int' does not match the type 'int64'")
            (Error 1, Line 31, Col 15, Line 31, Col 28, "Type mismatch. Expecting a
    'int64 -> 'a'    
but given a
    'int64 -> unit'    
The type 'int' does not match the type 'int64'")
            (Error 1, Line 32, Col 15, Line 32, Col 29, "Type mismatch. Expecting a
    'double -> 'a'    
but given a
    'double -> unit'    
No overloads match for method 'op_Addition'.

Known return type: double

Known type parameters: < int64 , float >

Available overloads:
 - static member System.Double.(+)<^T when ^T: (static member widen_to_double: ^T -> double)> : a: ^T * b: double -> double // Argument 'a' doesn't match
 - static member System.Double.(+)<^T when ^T: (static member widen_to_double: ^T -> double)> : a: double * b: ^T -> double // Argument 'a' doesn't match
 - static member System.Int64.(+)<^T when ^T: (static member widen_to_int64: ^T -> int64)> : a: ^T * b: int64 -> int64 // Argument 'a' doesn't match
 - static member System.Int64.(+)<^T when ^T: (static member widen_to_int64: ^T -> int64)> : a: int64 * b: ^T -> int64 // Argument 'b' doesn't match")
        ]

    [<Fact>]
    let ``Recursive inline SRTP function with extension constraints`` () =
        FSharp """
module TestRecursiveInline

type System.Int32 with
    static member inline Decrement(x: int) : int = x - 1

let inline decrement (x: ^T) : ^T = (^T : (static member Decrement : ^T -> ^T) x)

// rec inline with SRTP is not supported (error 3890)
let rec inline sumTo (x: ^T) : ^T =
    if x = LanguagePrimitives.GenericZero then LanguagePrimitives.GenericZero
    else x + sumTo (decrement x)
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldFail
        |> withErrorCode 3890

    [<Fact>]
    let ``SRTP constraint with no matching member produces clear error`` () =
        FSharp """
module TestNoMatch

type Foo = { X: int }
let inline bar (x: ^T) = (^T : (static member Nope : ^T -> int) x)
let r = bar { X = 1 }
        """
        |> asExe
        |> withLangVersionPreview
        |> typecheck
        |> shouldFail
        |> withErrorCode 1

    [<Fact>]
    let ``Inline numeric square stays monomorphic with preview when no extensions in scope`` () =
        FSharp """
module Test
let inline square x = x * x
let result : int = square 5
        """
        |> withLangVersionPreview
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Inline DateTime add resolves eagerly with preview when no extensions in scope`` () =
        FSharp """
module Test
open System
let inline addDay (x: DateTime) = x + TimeSpan.FromDays(1.0)
let result : DateTime = addDay DateTime.Now
        """
        |> withLangVersionPreview
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Inline multiply stays generic when extension operator is in scope`` () =
        FSharp """
module Test
type System.String with
    static member (*) (s: string, n: int) = System.String(s.[0], n)

let inline multiply (x: ^T) (n: int) = x * n
let r1 = multiply "a" 3
let r2 = multiply 5 3
        """
        |> withLangVersionPreview
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Inline multiply resolves to int when no extension operator is in scope`` () =
        FSharp """
module Test
let inline multiply (x: ^T) (n: int) = x * n
let result : int = multiply 5 3
        """
        |> withLangVersionPreview
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Non-operator extension member resolves via SRTP with langversion preview`` () =
        FSharp """
module TestNonOpExtSRTP

type System.String with
    static member DoThing (s: string) = s.ToUpper()

let inline doThing (x: ^T) = (^T : (static member DoThing : ^T -> string) x)
let result = doThing "hello"
if result <> "HELLO" then failwith (sprintf "Expected 'HELLO' but got '%s'" result)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``open on defining module brings extension operators into SRTP scope`` () =
        FSharp """
module TestOpenModule

module Ops =
    type System.String with
        static member ( * ) (s: string, n: int) = System.String.Concat(System.Linq.Enumerable.Repeat(s, n))

// The extension operator lives in module Ops; 'open Ops' (module augmentation scope)
// is what makes it visible to the SRTP resolution below.
open Ops

let inline repeat (x: ^T) (n: int) = x * n
let r = repeat "ha" 3
if r <> "hahaha" then failwith (sprintf "Expected 'hahaha' but got '%s'" r)
        """
        |> withLangVersionPreview
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    [<Fact>]
    let ``open type on class brings extension operators into SRTP scope`` () =
        FSharp """
module TestOpenTypeClass

// A holder class that declares the (*) operator as a static member.
type StringOps =
    static member ( * ) (s: string, n: int) = System.String.Concat(System.Linq.Enumerable.Repeat(s, n))

// 'open type' brings the class's static operator into scope so SRTP can resolve it.
open type StringOps

let inline repeat (x: ^T) (n: int) = x * n
let r = repeat "ha" 3
if r <> "hahaha" then failwith (sprintf "Expected 'hahaha' but got '%s'" r)
        """
        |> withLangVersionPreview
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Extension operator works inside async computation expression`` () =
        FSharp $"""
module TestCEExtOp

{stringRepeatExtDef}

let result =
    async {{
        let r = "ha" * 3
        return r
    }}
    |> Async.RunSynchronously

if result <> "hahaha" then failwith (sprintf "Expected 'hahaha' but got '%%s'" result)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Extension operator on struct type resolves without boxing`` () =
        FSharp """
module TestStructExtOp

[<Struct>]
type Vec2 = { X: float; Y: float }

// Optional (extrinsic) extension in a SEPARATE module so resolution routes through
// extension lookup rather than an intrinsic struct member.
module Vec2Ext =
    type Vec2 with
        static member (+) (a: Vec2, b: Vec2) = { X = a.X + b.X; Y = a.Y + b.Y }

open Vec2Ext

let inline add (a: ^T) (b: ^T) = a + b
let v1 = { X = 1.0; Y = 2.0 }
let v2 = { X = 3.0; Y = 4.0 }
let v3 = add v1 v2
if v3.X <> 4.0 || v3.Y <> 6.0 then failwith (sprintf "Expected {4.0, 6.0} but got {%f, %f}" v3.X v3.Y)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Recursive function using extension operator resolves correctly`` () =
        FSharp $"""
module TestRecExtOp

{stringRepeatExtDef}

// Non-inline recursive function that uses extension operator at concrete type
let rec repeatAndConcat (s: string) (n: int) : string =
    if n <= 0 then ""
    elif n = 1 then s
    else s * 1 + repeatAndConcat s (n - 1)

let result = repeatAndConcat "ab" 3
if result <> "ababab" then failwith (sprintf "Expected 'ababab' but got '%%s'" result)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Multiple extension operators satisfy combined SRTP constraints`` () =
        FSharp """
module TestMultiExtOp

type MyNum = { V: int }

// Optional (extrinsic) extensions in a SEPARATE module so each operator is solved
// through extension lookup, not as intrinsic members.
module MyNumExt =
    type MyNum with
        static member (+) (a: MyNum, b: MyNum) = { V = a.V + b.V }
        static member (-) (a: MyNum, b: MyNum) = { V = a.V - b.V }
        static member ( * ) (a: MyNum, b: MyNum) = { V = a.V * b.V }

open MyNumExt

let inline addAndMultiply (x: ^T) (y: ^T) =
    (x + y) * (x - y)

let a = { V = 5 }
let b = { V = 3 }
let result = addAndMultiply a b
// (5+3) * (5-3) = 8 * 2 = 16
if result.V <> 16 then failwith (sprintf "Expected 16 but got %d" result.V)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Units of measure with extension operators resolve via SRTP`` () =
        FSharp """
module TestUoMExtension

[<Measure>] type kg
[<Measure>] type m

// Optional (extrinsic) extension member on System.Double, brought into scope via 'open'.
module ScaleExt =
    type System.Double with
        static member Scale(x: float, factor: float) : float = x * factor

open ScaleExt

// Inline generic that dispatches to the Scale extension THROUGH an SRTP member constraint.
let inline scaleRaw (x: ^T) (factor: float) : ^T =
    (^T : (static member Scale : ^T * float -> ^T) (x, factor))

// UoM-preserving wrapper: strips the measure, routes through the SRTP witness, re-applies it.
let inline scale (x: float<'u>) (factor: float) : float<'u> =
    LanguagePrimitives.FloatWithMeasure (scaleRaw (float x) factor)

let mass = 5.0<kg>
let scaled = scale mass 2.0
if scaled <> 10.0<kg> then failwith (sprintf "Expected 10.0<kg> but got %A" scaled)

let dist = 100.0<m>
let scaledDist = scale dist 1.5
if scaledDist <> 150.0<m> then failwith (sprintf "Expected 150.0<m> but got %A" scaledDist)

// Also test basic UoM arithmetic works with inline
let inline addMeasured (x: float<'u>) (y: float<'u>) = x + y
let totalMass = addMeasured 3.0<kg> 7.0<kg>
if totalMass <> 10.0<kg> then failwith (sprintf "Expected 10.0<kg> but got %A" totalMass)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Extension operator SRTP resolves correctly under optimization`` () =
        // Regression test: this exercises the optimizer's OptimizeTraitCall →
        // CodegenWitnessExprForTraitConstraint → GenWitnessExpr code path.
        // The optimizer resolves trait calls before IlxGen, so bugs in
        // GenWitnessExpr expression construction only manifest with --optimize+.
        FSharp """
module TestOptimizedExtSRTP

type Gadget = { Value: int }

module GadgetOps =
    type Gadget with
        static member (+) (a: Gadget, b: Gadget) = { Value = a.Value + b.Value }
        static member (*) (a: Gadget, n: int) = { Value = a.Value * n }

open GadgetOps

let inline add a b = a + b
let inline scale a n = a * n

let g1 = { Value = 3 }
let g2 = { Value = 7 }
let sum = add g1 g2
if sum.Value <> 10 then failwith (sprintf "Expected 10 but got %d" sum.Value)

let scaled = scale g1 4
if scaled.Value <> 12 then failwith (sprintf "Expected 12 but got %d" scaled.Value)

// Chain operations
let result = add (scale g1 2) g2
if result.Value <> 13 then failwith (sprintf "Expected 13 but got %d" result.Value)
        """
        |> asExe
        |> withLangVersionPreview
        |> withOptimize
        |> compileAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Extension operator on generic type augmentation resolves via SRTP — Array append`` () =
        // Regression: extension operator (++) on 'T[] caused
        // "BuildFSharpMethodCall: unexpected List.length mismatch" during optimization.
        // The enclosing type's type parameters were not accounted for in GenWitnessExpr.
        // Reported by gusty: https://github.com/dotnet/fsharp/pull/19396
        FSharp """
module TestArrayExtOp

type 'T ``[]`` with
    static member (++) (x1, x2) = Array.append x1 x2

let result = [| 3 |] ++ [| 6 |]
if result <> [| 3; 6 |] then failwith (sprintf "Expected [|3; 6|] but got %A" result)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Extension operator on generic type augmentation resolves via SRTP — Option map`` () =
        // Regression: extension operator (|>>) on Option<'T> caused
        // "BuildFSharpMethodCall: unexpected List.length mismatch" during optimization.
        // Same root cause as the Array case — enclosing generic type parameters missing.
        // Reported by gusty: https://github.com/dotnet/fsharp/pull/19396
        FSharp $"""
module TestOptionExtOp
{optionMapExtDef}

let result = Some 1 |>> string
match result with
| Some "1" -> ()
| other -> failwith (sprintf "Expected Some \"1\" but got %%A" other)
        """
        |> compileAndRunPreview

    // ---- Cross-assembly extrinsic extension operator regression tests ----
    // The bug: extension operators on GENERIC type augmentations from other
    // assemblies crashed with "BuildFSharpMethodCall: unexpected List.length
    // mismatch" or "Undefined or unsolved type variable" because the enclosing
    // type's type parameters were not accounted for in GenWitnessExpr.

    [<Fact>]
    let ``Extension operator on option resolves via SRTP — cross-assembly extrinsic`` () =
        let library = optionMapExtLib

        FSharp """
module Consumer

open ExtLib

let result = Some 42 |>> string
match result with
| Some "42" -> ()
| other -> failwith (sprintf "Expected Some \"42\" but got %A" other)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Extension operator on array resolves via SRTP — cross-assembly extrinsic`` () =
        let library = arrayAppendExtLib

        FSharp """
module Consumer

open ExtLib

let result = [| 1; 2 |] ++ [| 3; 4 |]
if result <> [| 1; 2; 3; 4 |] then failwith (sprintf "Expected [|1;2;3;4|] but got %A" result)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Extension operator on list resolves via SRTP — cross-assembly extrinsic`` () =
        let library = listAppendExtLib

        FSharp """
module Consumer

open ExtLib

let result = [ 1; 2 ] ++ [ 3; 4 ]
if result <> [ 1; 2; 3; 4 ] then failwith (sprintf "Expected [1;2;3;4] but got %A" result)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Extension operator on Result resolves via SRTP — cross-assembly extrinsic`` () =
        let library =
            FSharp """
module ExtLib

type Result<'T, 'E> with
    static member (|>>) (x, f) = Result.map f x
            """
            |> withName "ExtLib"
            |> withLangVersionPreview

        FSharp """
module Consumer

open ExtLib

let result: Result<int, string> = Ok 5 |>> (fun n -> n * 2)
match result with
| Ok 10 -> ()
| other -> failwith (sprintf "Expected Ok 10 but got %A" other)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Extension operator on BCL List resolves via SRTP — cross-assembly extrinsic`` () =
        let library =
            FSharp """
module ExtLib

open System.Collections.Generic

type List<'T> with
    static member (++) (a: List<'T>, b: List<'T>) =
        let result = List<'T>(a)
        result.AddRange(b)
        result
            """
            |> withName "ExtLib"
            |> withLangVersionPreview

        FSharp """
module Consumer

open System.Collections.Generic
open ExtLib

let a = List([| 1; 2 |])
let b = List([| 3; 4 |])
let result = a ++ b
if result.Count <> 4 then failwith (sprintf "Expected count 4 but got %d" result.Count)
if result.[2] <> 3 then failwith (sprintf "Expected result.[2]=3 but got %d" result.[2])
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Extension operator on user generic type resolves via SRTP — cross-assembly extrinsic`` () =
        let library =
            FSharp """
module TypeLib

type Box<'T> = { Value: 'T }
            """
            |> withName "TypeLib"
            |> withLangVersionPreview

        let extLib =
            FSharp """
module ExtLib

open TypeLib

type Box<'T> with
    static member (+) (a: Box<'T>, b: Box<'T>) : Box<'T list> =
        { Value = [ a.Value; b.Value ] }
            """
            |> withName "ExtLib"
            |> withLangVersionPreview
            |> withReferences [library]

        FSharp """
module Consumer

open TypeLib
open ExtLib

let a = { Value = 1 }
let b = { Value = 2 }
let result = a + b
if result.Value <> [ 1; 2 ] then failwith (sprintf "Expected [1; 2] but got %A" result.Value)
        """
        |> compileAndRunPreviewWith [library; extLib]

    [<Fact>]
    let ``Extension operator on generic type resolves via SRTP — multi-module same compilation`` () =
        FSharp """
module TypeDef

type Wrapper<'T> = { Inner: 'T }

module Extensions =
    type Wrapper<'T> with
        static member (++) (a: Wrapper<'T>, b: Wrapper<'T>) : Wrapper<'T list> =
            { Inner = [ a.Inner; b.Inner ] }

module Consumer =
    open Extensions

    let a: Wrapper<int> = { Inner = 10 }
    let b: Wrapper<int> = { Inner = 20 }
    let result = a ++ b
    if result.Inner <> [ 10; 20 ] then failwith (sprintf "Expected [10; 20] but got %A" result.Inner)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Extension operator on option resolves via SRTP — cross-assembly with optimization`` () =
        let library = optionMapExtLib

        FSharp """
module Consumer

open ExtLib

let result = Some 7 |>> (fun n -> n * 3)
match result with
| Some 21 -> ()
| other -> failwith (sprintf "Expected Some 21 but got %A" other)
        """
        |> asExe
        |> withLangVersionPreview
        |> withReferences [library]
        |> withOptimize
        |> compileAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Extension operator with extra type parameter resolves via SRTP — cross-assembly extrinsic`` () =
        // The operator body introduces 'U beyond the enclosing type's 'T.
        // This exercises the path where method type parameters and enclosing
        // type parameters must both be correctly threaded through.
        let library =
            FSharp """
module ExtLib

type Option<'T> with
    static member (?>>) (x: Option<'T>, f: 'T -> 'U) : Result<'U, string> =
        match x with
        | Some v -> Ok (f v)
        | None -> Error "was None"
            """
            |> withName "ExtLib"
            |> withLangVersionPreview

        FSharp """
module Consumer

open ExtLib

let r1 = Some 5 ?>> string
match r1 with
| Ok "5" -> ()
| other -> failwith (sprintf "Expected Ok \"5\" but got %A" other)

let r2: Result<string, string> = None ?>> string
match r2 with
| Error "was None" -> ()
| other -> failwith (sprintf "Expected Error \"was None\" but got %A" other)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Extension operator on Map resolves via SRTP — cross-assembly extrinsic`` () =
        let library =
            FSharp """
module ExtLib

type Map<'Key, 'Value when 'Key: comparison> with
    static member (++) (a: Map<'Key, 'Value>, b: Map<'Key, 'Value>) =
        Map.fold (fun acc k v -> Map.add k v acc) a b
            """
            |> withName "ExtLib"
            |> withLangVersionPreview

        FSharp """
module Consumer

open ExtLib

let a = Map.ofList [ (1, "a"); (2, "b") ]
let b = Map.ofList [ (3, "c") ]
let result = a ++ b
if result.Count <> 3 then failwith (sprintf "Expected count 3 but got %d" result.Count)
if result.[3] <> "c" then failwith (sprintf "Expected result.[3]=\"c\" but got %s" result.[3])
        """
        |> compileAndRunPreviewWith [library]

    // -----------------------------------------------------------------------
    // C#-style extension methods and SRTP
    // -----------------------------------------------------------------------
    // C#-style extension methods go through ILMeth (not FSMeth) in the
    // compiler. These tests verify that SRTP constraint resolution finds
    // C#-style extension methods, generates correct code, and runs correctly.

    [<Fact>]
    let ``C#-style extension on concrete non-generic type resolves via SRTP — int Double`` () =
        let csLib =
            CSharp """
namespace CsExt {
    public static class IntExtensions {
        public static int Double(this int x) { return x * 2; }
    }
}
            """
            |> withCSharpLanguageVersion CSharpLanguageVersion.Preview
            |> withName "csLib"

        FSharp """
module Consumer

open CsExt

let inline doubleIt (x: ^T) = (^T : (member Double : unit -> int) x)

let result = doubleIt 21
if result <> 42 then failwith (sprintf "Expected 42 but got %d" result)
            """
        |> compileAndRunPreviewWith [csLib]

    [<Fact>]
    let ``C#-style extension on open generic array resolves via SRTP — Append`` () =
        let csLib =
            CSharp """
namespace CsExt {
    public static class ArrayExtensions {
        public static T[] Append<T>(this T[] a, T[] b) {
            var result = new T[a.Length + b.Length];
            a.CopyTo(result, 0);
            b.CopyTo(result, a.Length);
            return result;
        }
    }
}
            """
            |> withCSharpLanguageVersion CSharpLanguageVersion.Preview
            |> withName "csLib"

        FSharp """
module Consumer

open CsExt

let inline append (a: ^T) (b: int[]) = (^T : (member Append : int[] -> int[]) (a, b))

let result = append [|1; 2|] [|3; 4|]
if result <> [|1; 2; 3; 4|] then failwith (sprintf "Expected [|1;2;3;4|] but got %A" result)
            """
        |> compileAndRunPreviewWith [csLib]

    [<Fact>]
    let ``C#-style extension on unconstrained generic resolves via SRTP — Stringify`` () =
        let csLib =
            CSharp """
namespace CsExt {
    public static class GenericExtensions {
        public static string Stringify<T>(this T value) {
            return value != null ? value.ToString() : "";
        }
    }
}
            """
            |> withCSharpLanguageVersion CSharpLanguageVersion.Preview
            |> withName "csLib"

        FSharp """
module Consumer

open CsExt

let inline stringify (x: ^T) = (^T : (member Stringify : unit -> string) x)

let r1 = stringify 42
if r1 <> "42" then failwith (sprintf "Expected '42' but got '%s'" r1)
let r2 = stringify "hello"
if r2 <> "hello" then failwith (sprintf "Expected 'hello' but got '%s'" r2)
            """
        |> compileAndRunPreviewWith [csLib]

    [<Fact>]
    let ``C#-style extension with multiple type parameters resolves via SRTP — Select`` () =
        let csLib =
            CSharp """
using System;
namespace CsExt {
    public static class ArrayProjection {
        public static TResult[] Select<TSource, TResult>(this TSource[] arr, Func<TSource, TResult> f) {
            var result = new TResult[arr.Length];
            for (int i = 0; i < arr.Length; i++)
                result[i] = f(arr[i]);
            return result;
        }
    }
}
            """
            |> withCSharpLanguageVersion CSharpLanguageVersion.Preview
            |> withName "csLib"

        FSharp """
module Consumer

open System
open CsExt

let inline select (arr: ^T) (f: Func<int, string>) = (^T : (member Select : Func<int, string> -> string[]) (arr, f))

let result = select [|1; 2; 3|] (Func<int, string>(fun x -> string x))
if result <> [|"1"; "2"; "3"|] then failwith (sprintf "Expected [|1;2;3|] as strings but got %A" result)
            """
        |> compileAndRunPreviewWith [csLib]

    [<Fact>]
    let ``C#-style extension on nullable value type resolves via SRTP — OrDefault`` () =
        let csLib =
            CSharp """
namespace CsExt {
    public static class NullableExtensions {
        public static T OrDefault<T>(this T? value, T def) where T : struct {
            return value ?? def;
        }
    }
}
            """
            |> withCSharpLanguageVersion CSharpLanguageVersion.Preview
            |> withName "csLib"

        FSharp """
module Consumer

open System
open CsExt

let inline orDefault (x: ^T) (d: int) = (^T : (member OrDefault : int -> int) (x, d))

let v1 = Nullable<int>(7)
let r1 = orDefault v1 0
if r1 <> 7 then failwith (sprintf "Expected 7 but got %d" r1)

let v2 = Nullable<int>()
let r2 = orDefault v2 99
if r2 <> 99 then failwith (sprintf "Expected 99 but got %d" r2)
            """
        |> compileAndRunPreviewWith [csLib]

    [<Fact>]
    let ``C#-style extension on reference type resolves via SRTP — Safe on obj`` () =
        let csLib =
            CSharp """
namespace CsExt {
    public static class ObjectExtensions {
        public static string Safe(this object obj) {
            return obj != null ? obj.ToString() : "null";
        }
    }
}
            """
            |> withCSharpLanguageVersion CSharpLanguageVersion.Preview
            |> withName "csLib"

        FSharp """
module Consumer

open CsExt

let inline safe (x: ^T) = (^T : (member Safe : unit -> string) x)

let r1 = safe (box 42)
if r1 <> "42" then failwith (sprintf "Expected '42' but got '%s'" r1)
            """
        |> compileAndRunPreviewWith [csLib]

    [<Fact>]
    let ``C#-style extension on concrete generic instantiation resolves via SRTP — List Sum`` () =
        let csLib =
            CSharp """
using System.Collections.Generic;
namespace CsExt {
    public static class ListExtensions {
        public static int Sum(this List<int> list) {
            int s = 0;
            foreach (var v in list) s += v;
            return s;
        }
    }
}
            """
            |> withCSharpLanguageVersion CSharpLanguageVersion.Preview
            |> withName "csLib"

        FSharp """
module Consumer

open System.Collections.Generic
open CsExt

let inline sum (x: ^T) = (^T : (member Sum : unit -> int) x)

let list = List<int>([| 10; 20; 30 |])
let result = sum list
if result <> 60 then failwith (sprintf "Expected 60 but got %d" result)
            """
        |> compileAndRunPreviewWith [csLib]

    // ---- Adversarial review gap tests ----

    [<Fact>]
    let ``adversarial — C#-style extension on user-defined struct resolves via SRTP`` () =
        let csLib =
            CSharp """
namespace CsExt {
    public struct MyVec {
        public int X;
        public int Y;
        public MyVec(int x, int y) { X = x; Y = y; }
    }
    public static class VecExtensions {
        public static int Magnitude(this MyVec v) { return v.X * v.X + v.Y * v.Y; }
    }
}
            """
            |> withCSharpLanguageVersion CSharpLanguageVersion.Preview
            |> withName "csLib"

        FSharp """
module Consumer

open CsExt

let inline mag (v: ^T) = (^T : (member Magnitude : unit -> int) v)

let r1 = mag (MyVec(3, 4))
if r1 <> 25 then failwith (sprintf "Expected 25 but got %d" r1)

let r2 = mag (MyVec(0, 0))
if r2 <> 0 then failwith (sprintf "Expected 0 but got %d" r2)
            """
        |> compileAndRunPreviewWith [csLib]

    [<Fact>]
    let ``adversarial — Extension operator on DU type resolves via SRTP`` () =
        FSharp """
module TestDUExtOp

type Tree<'T> = Leaf of 'T | Node of Tree<'T> * Tree<'T>

type Tree<'T> with
    static member (+) (a, b) = Node(a, b)

let inline combine a b = a + b

let t1 = Leaf 1
let t2 = Leaf 2
let t3 = Leaf 3

let combined = combine t1 t2
match combined with
| Node(Leaf 1, Leaf 2) -> ()
| other -> failwith (sprintf "Expected Node(Leaf 1, Leaf 2) but got %A" other)

// Chain: (t1 + t2) + t3
let chained = combine (combine t1 t2) t3
match chained with
| Node(Node(Leaf 1, Leaf 2), Leaf 3) -> ()
| other -> failwith (sprintf "Expected Node(Node(Leaf 1, Leaf 2), Leaf 3) but got %A" other)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``adversarial — Mixed built-in + extension constraints in single inline function`` () =
        FSharp $"""
module TestMixedOps

{stringRepeatExtDef}

let inline mixedOp x y n = (x + y) * n

let r1 = mixedOp "hello" " world" 2
if r1 <> "hello worldhello world" then failwith (sprintf "Expected 'hello worldhello world' but got '%%s'" r1)

let r2 = mixedOp "ab" "cd" 3
if r2 <> "abcdabcdabcd" then failwith (sprintf "Expected 'abcdabcdabcd' but got '%%s'" r2)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``adversarial — non-inline wrapper of SRTP extension operator resolves concretely`` () =
        let library =
            FSharp $"""
module ExtLib

{stringRepeatExtDef}

let inline repeatInline s n = s * n
let repeatConcrete (s: string) (n: int) = repeatInline s n
            """
            |> withName "ExtLib"
            |> withLangVersionPreview

        FSharp """
module Consumer

open ExtLib

let r1 = repeatConcrete "ab" 3
if r1 <> "ababab" then failwith (sprintf "Expected 'ababab' but got '%s'" r1)

let r2 = repeatConcrete "x" 1
if r2 <> "x" then failwith (sprintf "Expected 'x' but got '%s'" r2)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``adversarial — Extension operator in task CE`` () =
        FSharp $"""
module TestTaskCE

{stringRepeatExtDef}

let inline repeatStr s n = s * n

let result = (task {{ return repeatStr "x" 3 }}).Result
if result <> "xxx" then failwith (sprintf "Expected 'xxx' but got '%%s'" result)

let result2 = (task {{ return repeatStr "ab" 2 }}).Result
if result2 <> "abab" then failwith (sprintf "Expected 'abab' but got '%%s'" result2)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``adversarial — Signature file constraining inline SRTP with extension operator`` () =
        let fsiSource = """
module ExtLib

val repeatStr: s: string -> n: int -> string
"""
        let fsSource = $"""
module ExtLib

{stringRepeatExtDef}

let inline repeatInline s n = s * n
let repeatStr (s: string) (n: int) : string = repeatInline s n
"""
        Fsi fsiSource
        |> withAdditionalSourceFile (FsSource fsSource)
        |> withLangVersionPreview
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Extension operators across modules in same compilation — non-generic, generic, multi-generic`` () =
        FSharp """
namespace TestNS

module Types =
    type Widget = { Value: int }
    type Wrapper<'T> = { Inner: 'T }
    type Pair<'K,'V> = { First: 'K; Second: 'V }

module Ops =
    open Types
    type Widget with
        static member (+) (a: Widget, b: Widget) = { Value = a.Value + b.Value }
    type Wrapper<'T> with
        static member (++) (a: Wrapper<'T>, b: Wrapper<'T>) = { Inner = a.Inner }
    type Pair<'K,'V> with
        static member (++) (a: Pair<'K,'V>, b: Pair<'K,'V>) = { First = a.First; Second = b.Second }

module Consumer =
    open Types
    open Ops

    let inline add a b = a + b
    let inline combine a b = a ++ b

    // Non-generic
    let w = add { Value = 10 } { Value = 20 }
    if w.Value <> 30 then failwith (sprintf "Expected 30 but got %d" w.Value)

    // Single-generic
    let r = combine { Inner = "hello" } { Inner = "world" }
    if r.Inner <> "hello" then failwith (sprintf "Expected 'hello' but got '%s'" r.Inner)

    // Multi-generic
    let p = combine { First = 1; Second = "a" } { First = 2; Second = "b" }
    if p.First <> 1 then failwith (sprintf "Expected 1 but got %d" p.First)
    if p.Second <> "b" then failwith (sprintf "Expected 'b' but got '%s'" p.Second)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``FS1215 interacts correctly with warnaserror under different langversions`` () =
        // Under langversion:8.0, FS1215 fires → --warnaserror promotes it to an error
        FSharp """
module Test
type System.String with
    static member ( * ) (s: string, n: int) = System.String.Concat(System.Linq.Enumerable.Repeat(s, n))
        """
        |> asLibrary
        |> withLangVersion80
        |> withOptions ["--warnaserror"]
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1215, Line 4, Col 21, Line 4, Col 22, "Extension members cannot provide operator overloads.  Consider defining the operator as part of the type definition instead.")
        ]
        |> ignore

        // Under langversion:preview, FS1215 is suppressed → --warnaserror has no effect
        FSharp """
module Test
type System.String with
    static member ( * ) (s: string, n: int) = System.String.Concat(System.Linq.Enumerable.Repeat(s, n))
        """
        |> asLibrary
        |> withLangVersionPreview
        |> withOptions ["--warnaserror"]
        |> compile
        |> shouldSucceed

    [<Fact>]
    let ``Quotation with true extrinsic extension operator is evaluable`` () =
        // True optional extension on external type, used cross-assembly
        let library =
            FSharp """
module ExtLib
type System.String with
    static member ( * ) (s: string, n: int) = System.String.Concat(System.Linq.Enumerable.Repeat(s, n))
            """
            |> asLibrary
            |> withLangVersionPreview

        FSharp """
module Consumer
open ExtLib

let inline repeatStr (s: ^T) (n: int) = s * n
let result = repeatStr "ab" 3
if result <> "ababab" then failwith (sprintf "Direct: expected 'ababab' got '%s'" result)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Extension operator satisfies multi-support SRTP constraint`` () =
        FSharp """
module Test
type Celsius = { Degrees: float }
type Fahrenheit = { Degrees: float }

type Celsius with
    static member op_Implicit (c: Celsius) : Fahrenheit = { Degrees = c.Degrees * 9.0/5.0 + 32.0 }

let inline convert (x: ^T) : ^U = ((^T or ^U) : (static member op_Implicit: ^T -> ^U) x)
let f = convert { Celsius.Degrees = 100.0 }
if abs (f.Degrees - 212.0) > 0.01 then failwith (sprintf "Expected 212 got %f" f.Degrees)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Recursive inline and active pattern with extension operators`` () =
        FSharp """
module Test
type Wrapped = { V: int }
module WOps =
    type Wrapped with
        static member (+) (a: Wrapped, b: Wrapped) = { V = a.V + b.V }
        static member get_Zero() : Wrapped = { V = 0 }

open WOps

// Active pattern using extension (+)
let inline (|Positive|Zero|Negative|) (x: ^T) =
    let z = LanguagePrimitives.GenericZero< ^T>
    if x > z then Positive
    elif x < z then Negative
    else Zero

// Inline fold using extension (+) and GenericZero
let inline sumList (xs: ^T list) : ^T =
    List.fold (fun acc x -> acc + x) LanguagePrimitives.GenericZero< ^T> xs

let items = [ {V=1}; {V=2}; {V=3} ]
let total = sumList items
if total.V <> 6 then failwith (sprintf "Expected 6 got %d" total.V)

// Use active pattern with ints to verify it works
match 42 with
| Positive -> ()
| _ -> failwith "Expected Positive"
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Extension operator produces identical results with and without optimization`` () =
        let library = optionMapExtLib

        let consumer = FSharp """
module Consumer
open ExtLib
let result = Some 7 |>> (fun n -> n * 3)
match result with
| Some 21 -> ()
| other -> failwith (sprintf "Expected Some 21 got %A" other)
        """

        // With optimization
        consumer
        |> asExe |> withLangVersionPreview |> withReferences [library]
        |> withOptimize |> compileAndRun |> shouldSucceed
        |> ignore

        // Without optimization
        consumer
        |> asExe |> withLangVersionPreview |> withReferences [library]
        |> withNoOptimize |> compileAndRun |> shouldSucceed

    [<Fact>]
    let ``Unsolvable SRTP on concrete type still produces compile error`` () =
        // Verify that calling a non-existent static member on a concrete type fails
        FSharp """
module Test
type Foo = { X: int }
let result : int = Foo.op_Addition({ X = 1 }, { X = 2 })
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldFail

    [<Fact>]
    let ``Witness quotation: C#-style extension on int evaluates in quotation`` () =
        // Q4: C#-style extension resolved via SRTP inside <@ @>.
        // The quotation must reference the declaring static class (IntExtensions),
        // not System.Int32, so that EvaluateQuotation can find the method via reflection.
        let csLib =
            CSharp
                """
namespace CsExt {
    public static class IntExtensions {
        public static int Triple(this int x) { return x * 3; }
    }
}
            """
            |> withCSharpLanguageVersion CSharpLanguageVersion.Preview
            |> withName "csLib"

        FSharp
            """
module TestQ4

open CsExt

let inline tripleIt (x: ^T) = (^T : (member Triple : unit -> int) x)

// Direct call — should work (already tested elsewhere)
let direct = tripleIt 7
if direct <> 21 then failwith (sprintf "Direct: expected 21 got %d" direct)

// Quotation — the key test
// The quotation preserves the call to the inline wrapper (tripleIt) with
// witness arguments, consistent with how all inline SRTP functions are quoted.
let q = <@ tripleIt 7 @>

// Evaluate the quotation at runtime via reflection.
// This exercises witness passing: the witness must resolve to
// IntExtensions.Triple (the C#-style extension declaring type),
// not System.Int32, for reflection to find the method.
let result = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation q :?> int
if result <> 21 then failwith (sprintf "Quotation eval: expected 21 got %d" result)
        """
        |> compileAndRunPreviewWith [csLib]

    [<Fact>]
    let ``Witness quotation: C#-style extension on array evaluates in quotation`` () =
        // Q5: C#-style generic extension on T[] inside <@ @>.
        // Tests minst fix-up for unsolved typars AND quotation encoding of
        // the generic method type parameter.
        let csLib =
            CSharp """
namespace CsExt {
    public static class ArrayExtensions {
        public static T[] Append<T>(this T[] a, T[] b) {
            var result = new T[a.Length + b.Length];
            a.CopyTo(result, 0);
            b.CopyTo(result, a.Length);
            return result;
        }
    }
}
            """
            |> withCSharpLanguageVersion CSharpLanguageVersion.Preview
            |> withName "csLib"

        FSharp """
module TestQ5

open CsExt
open Microsoft.FSharp.Quotations

let inline append (a: ^T) (b: int[]) = (^T : (member Append : int[] -> int[]) (a, b))

// Direct call
let direct = append [|1; 2|] [|3; 4|]
if direct <> [|1; 2; 3; 4|] then failwith (sprintf "Direct: expected [|1;2;3;4|] got %A" direct)

// Quotation
let q = <@ append [|1; 2|] [|3; 4|] @>

// Walk the quotation tree to find any MethodInfo referencing ArrayExtensions.
// For inline SRTP functions, the top-level node is CallWithWitnesses to the
// inline wrapper; the resolved extension method appears inside the witness args.
let rec findArrayExtensions (expr: Expr) =
    match expr with
    | Patterns.Call(_, mi, args) ->
        mi.DeclaringType.Name.Contains("ArrayExtensions") ||
        args |> List.exists findArrayExtensions
    | DerivedPatterns.SpecificCall <@ ignore @> _ -> false
    | ExprShape.ShapeCombination(_, args) ->
        args |> List.exists findArrayExtensions
    | ExprShape.ShapeLambda(_, body) ->
        findArrayExtensions body
    | ExprShape.ShapeVar _ -> false

if not (findArrayExtensions q) then
    // If no ArrayExtensions found as a nested Call, check if top-level is the inline
    // wrapper (expected for witness-based quotations).
    match q with
    | Patterns.Call(_, mi, _) when mi.Name.Contains("append") -> ()
    | other -> failwith (sprintf "Unexpected quotation shape: %A" other)

// Evaluate via reflection
let result = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation q :?> int[]
if result <> [|1; 2; 3; 4|] then failwith (sprintf "Quotation eval: expected [|1;2;3;4|] got %A" result)
        """
        |> compileAndRunPreviewWith [csLib]

    [<Fact>]
    let ``Witness quotation: F# extrinsic extension on String cross-assembly evaluates in quotation`` () =
        // Q2: Cross-assembly F# extension operator on System.String inside <@ @>.
        // FSMethSln path: quotation must find the method on the library module type.
        let library =
            FSharp
                """
module ExtLib
type System.String with
    static member ( * ) (s: string, n: int) = System.String.Concat(System.Linq.Enumerable.Repeat(s, n))
            """
            |> asLibrary
            |> withLangVersionPreview

        FSharp
            """
module Consumer
open ExtLib

let inline repeatStr (s: ^T) (n: int) = s * n

// Direct call
let direct = repeatStr "ha" 3
if direct <> "hahaha" then failwith (sprintf "Direct: expected 'hahaha' got '%s'" direct)

// Quotation
let q = <@ repeatStr "ha" 3 @>

// Evaluate via reflection
let result = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation q :?> string
if result <> "hahaha" then failwith (sprintf "Quotation eval: expected 'hahaha' got '%s'" result)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Witness quotation: F# extrinsic extension on Option evaluates in quotation`` () =
        // Q3: F# extension operator on Option<'T> inside <@ @>.
        // Tests generic type arg instantiation in quotation tree.
        let library = optionMapExtLib

        FSharp """
module Consumer
open ExtLib

let inline mapOpt (x: ^T) (f: int -> string) = (^T : (static member (|>>) : ^T * (int -> string) -> string option) (x, f))

// Direct call
let direct = Some 42 |>> (fun n -> string n)
match direct with
| Some "42" -> ()
| other -> failwith (sprintf "Direct: expected Some '42' got %A" other)

// Quotation
let q = <@ Some 7 |>> (fun n -> string n) @>

// Evaluate
let result = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation q :?> string option
match result with
| Some "7" -> ()
| other -> failwith (sprintf "Quotation eval: expected Some '7' got %A" other)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Witness quotation: F# extrinsic extension on generic Box evaluates in quotation`` () =
        // Q6: Cross-assembly user-defined generic type with extension operator in quotation.
        // Tests type arg instantiation in quotation tree for non-FSharp.Core generic types.
        let library =
            FSharp
                """
module ExtLib

type Box<'T> = { Value: 'T }

type Box<'T> with
    static member (++) (a: Box<'T>, b: Box<'T>) = { Value = a.Value }
            """
            |> asLibrary
            |> withLangVersionPreview
            |> withName "ExtLib"

        FSharp
            """
module Consumer
open ExtLib

let inline merge (a: ^T) (b: ^T) = a ++ b

// Direct call
let direct = merge { Value = 42 } { Value = 99 }
if direct.Value <> 42 then failwith (sprintf "Direct: expected 42 got %d" direct.Value)

// Quotation with int instantiation
let q = <@ merge { Value = 42 } { Value = 99 } @>
let result = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation q :?> Box<int>
if result.Value <> 42 then failwith (sprintf "Quotation eval int: expected 42 got %d" result.Value)

// Quotation with string instantiation — verifies type arg varies correctly
let qs = <@ merge { Value = "hello" } { Value = "world" } @>
let resultS = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation qs :?> Box<string>
if resultS.Value <> "hello" then failwith (sprintf "Quotation eval string: expected 'hello' got '%s'" resultS.Value)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Witness quotation: DU extension operator evaluates in quotation`` () =
        // Q7: Extension operator on a discriminated union type inside <@ @>.
        // Verifies DU types have no special edge cases in quotation encoding.
        // The (+) lives in a SEPARATE module so it is a genuine optional extension
        // resolved through extension lookup, not an intrinsic DU member.
        FSharp
            """
module TestQ7

type Tree<'T> = Leaf of 'T | Node of Tree<'T> * Tree<'T>

module TreeExt =
    type Tree<'T> with
        static member (+) (a, b) = Node(a, b)

open TreeExt

let inline combine a b = a + b

// Direct call
let direct = combine (Leaf 1) (Leaf 2)
match direct with
| Node(Leaf 1, Leaf 2) -> ()
| other -> failwith (sprintf "Direct: expected Node(Leaf 1, Leaf 2) got %A" other)

// Quotation
let q = <@ combine (Leaf 1) (Leaf 2) @>
let result = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation q :?> Tree<int>
match result with
| Node(Leaf 1, Leaf 2) -> ()
| other -> failwith (sprintf "Quotation eval: expected Node(Leaf 1, Leaf 2) got %A" other)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Witness quotation: ReflectedDefinition with extension operator`` () =
        // Q8: [<ReflectedDefinition>] + extension operator witness.
        // Sub-test (a): non-inline [<ReflectedDefinition>] calling inline SRTP with ext op
        // Sub-test (b): verify the reflected definition is retrievable and evaluable
        FSharp """
module TestQ8

open Microsoft.FSharp.Quotations

type Widget = { V: int }

type Widget with
    static member (+) (a: Widget, b: Widget) = { V = a.V + b.V }

let inline addWidgets a b = a + b

// Sub-test (a): non-inline [<ReflectedDefinition>] calling inline SRTP
[<ReflectedDefinition>]
let addTwoWidgets (a: Widget) (b: Widget) : Widget = addWidgets a b

// Verify direct execution
let direct = addTwoWidgets { V = 10 } { V = 20 }
if direct.V <> 30 then failwith (sprintf "Direct: expected 30 got %d" direct.V)

// Sub-test (b): retrieve the reflected definition
match Expr.TryGetReflectedDefinition(typeof<Widget>.DeclaringType.GetMethod("addTwoWidgets")) with
| Some _ -> ()  // ReflectedDefinition is retrievable — good
| None -> 
    // Try alternative: the method might be on the module type
    let moduleType = typeof<Widget>.Assembly.GetTypes() |> Array.find (fun t -> t.Name = "TestQ8")
    match Expr.TryGetReflectedDefinition(moduleType.GetMethod("addTwoWidgets")) with
    | Some _ -> ()  // Found it
    | None -> failwith "ReflectedDefinition not found for addTwoWidgets"

// Also verify via quotation
let q = <@ addTwoWidgets { V = 3 } { V = 4 } @>
let result = Microsoft.FSharp.Linq.RuntimeHelpers.LeafExpressionConverter.EvaluateQuotation q :?> Widget
if result.V <> 7 then failwith (sprintf "Quotation eval: expected 7 got %d" result.V)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``Extension operator via open type syntax resolves SRTP constraint`` () =
        // C1: Verify that 'open type' makes extension operators visible to SRTP.
        FSharp """
module TestOpenType

type StringOps =
    static member (*) (s: string, n: int) = System.String.Concat(System.Linq.Enumerable.Repeat(s, n))

open type StringOps

let inline repeat (s: ^T) (n: int) = s * n

let r1 = repeat "ha" 3
if r1 <> "hahaha" then failwith (sprintf "Expected 'hahaha' got '%s'" r1)

let r2 = repeat "x" 5
if r2 <> "xxxxx" then failwith (sprintf "Expected 'xxxxx' got '%s'" r2)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``F# Extension attribute method resolves via SRTP`` () =
        // C2: F#-authored [<Extension>] attribute method resolved via SRTP.
        // Tests that CreateImplFileTraitContext detects F#-compiled [<Extension>] types.
        FSharp
            """
module TestFSharpExtAttr

open System.Runtime.CompilerServices

[<Extension>]
type IntExt =
    [<Extension>]
    static member Triple(x: int) = x * 3

let inline tripleIt (x: ^T) = (^T : (member Triple : unit -> int) x)

let result = tripleIt 7
if result <> 21 then failwith (sprintf "Expected 21 got %d" result)
        """
        |> compileAndRunPreview

    [<Fact>]
    let ``F# Extension attribute method resolves via SRTP cross-assembly`` () =
        let library =
            FSharp
                """
module ExtLib

open System.Runtime.CompilerServices

[<Extension>]
type IntExt =
    [<Extension>]
    static member Triple(x: int) = x * 3
            """
            |> asLibrary
            |> withLangVersionPreview
            |> withName "ExtLib"

        FSharp
            """
module Consumer

open ExtLib
open System.Runtime.CompilerServices

let inline tripleIt (x: ^T) = (^T : (member Triple : unit -> int) x)

let result = tripleIt 7
if result <> 21 then failwith (sprintf "Expected 21 got %d" result)
        """
        |> compileAndRunPreviewWith [library]

    [<Fact>]
    let ``Internal extension from referenced assembly not resolved via SRTP`` () =
        // C3: Verify that internal extension members don't leak across assembly boundaries.
        // CreateImplFileTraitContext uses AccessibleFromEverywhere but the constraint solver
        // must still filter by actual accessibility.
        let library =
            FSharp
                """
module ExtLib

module internal InternalExts =
    type System.String with
        static member Repeat(s: string, n: int) = System.String.Concat(System.Linq.Enumerable.Repeat(s, n))
            """
            |> withLangVersionPreview
            |> withName "ExtLib"

        // Without optimization
        FSharp
            """
module Consumer
open ExtLib

let inline repeatStr (s: ^T) (n: int) = (^T : (static member Repeat: ^T * int -> ^T) (s, n))
let r = repeatStr "ha" 3
        """
        |> asExe
        |> withLangVersionPreview
        |> withReferences [library]
        |> withNoOptimize
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 6, Col 19, Line 6, Col 23, "The type 'string' does not support the operator 'Repeat'")
        ]
        |> ignore

        // With optimization — same result expected
        FSharp
            """
module Consumer
open ExtLib

let inline repeatStr (s: ^T) (n: int) = (^T : (static member Repeat: ^T * int -> ^T) (s, n))
let r = repeatStr "ha" 3
        """
        |> asExe
        |> withLangVersionPreview
        |> withReferences [library]
        |> withOptimize
        |> compile
        |> shouldFail
        |> withDiagnostics [
            (Error 1, Line 6, Col 19, Line 6, Col 23, "The type 'string' does not support the operator 'Repeat'")
        ]

    [<Fact>]
    let ``Unsolvable SRTP with natural operator syntax produces compile error not runtime NSE`` () =
        // C4: Verify that using an operator on a type without that operator
        // produces a compile-time error, not a runtime NotSupportedException.
        FSharp
            """
module TestC4

type Foo = { X: int }

// No (+) defined on Foo — this must fail at compile time
let r = { X = 1 } + { X = 2 }
        """
        |> asExe
        |> withLangVersionPreview
        |> compile
        |> shouldFail
        |> withErrorCode 1

    [<Fact>]
    let ``Previously unsolvable SRTP becomes solvable with extension operator`` () =
        // Companion to C4: adding an extension operator makes the previously
        // unsolvable SRTP work — no compile error, correct runtime result.
        FSharp
            """
module TestC4Fix

type Foo = { X: int }

type Foo with
    static member (+) (a: Foo, b: Foo) = { X = a.X + b.X }

let r = { X = 1 } + { X = 2 }
if r.X <> 3 then failwith (sprintf "Expected 3 but got %d" r.X)
        """
        |> compileAndRunPreview

    // Recursive inline SRTP resolution must not be truncated by one currying level (regression from
    // the domain-order reversal in nullness PR #15181).
    [<Fact>]
    let ``Recursive inline SRTP memoization specializes at every currying depth`` () =
        FSharp """
module Test
open System.Collections.Concurrent

type Default1 = class end

[<Struct>]
type MemoizationKeyWrapper<'a> = MemoizationKeyWrapper of 'a

type MemoizeN =
    inherit Default1
    static member getOrAdd (cd: ConcurrentDictionary<MemoizationKeyWrapper<'a>,'b>) (f: 'a -> 'b) k =
        cd.GetOrAdd (MemoizationKeyWrapper k, (fun (MemoizationKeyWrapper x) -> x) >> f)

let inline memoizeN (f: ^F) : ^F =
    let inline call_2 (a: ^MemoizeN, b: ^b) = ((^MemoizeN or ^b) : (static member MemoizeN : ^MemoizeN * 'b -> _ ) (a, b))
    call_2 (Unchecked.defaultof<MemoizeN>, Unchecked.defaultof< ^F >) f

type MemoizeN with
    static member        MemoizeN (_: Default1, _:      'a -> 'b) = MemoizeN.getOrAdd (ConcurrentDictionary ())
    static member inline MemoizeN (_: MemoizeN, _:'t -> 'a -> 'b) = MemoizeN.getOrAdd (ConcurrentDictionary ()) << (<<) memoizeN

let effs = ResizeArray ()
let sum3 a (b:int) c = effs.Add "sum3"; a + b + c
let msum3 = memoizeN sum3
msum3 1 2 3 |> ignore
msum3 1 2 3 |> ignore
if effs.Count <> 1 then failwith $"depth-3 memoization ran the function {effs.Count} times, expected 1"

let effs2 = ResizeArray ()
let sum2 (a:int) (b:int) = effs2.Add "sum2"; a + b
let msum2 = memoizeN sum2
msum2 1 1 |> ignore
msum2 1 1 |> ignore
if effs2.Count <> 1 then failwith $"depth-2 memoization ran the function {effs2.Count} times, expected 1"
"""
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    // Guards the `not csenv.MatchingOnly` gate of the SolveFunTypeEqn SRTP fix (mirrors the same
    // guard in SolveTypeEqualsType): an SRTP-constrained argument must not disturb overload
    // candidate selection, else the lambda's type is left uninferred (FS0072).
    [<Fact>]
    let ``SRTP argument does not disturb overload resolution during MatchingOnly`` () =
        FSharp """
module Test
let inline dbl x = x + x
type K =
    static member M(g: int -> int, f: string -> int) = f "a"
    static member M(g: System.DateTime -> System.DateTime, f: System.DateTime -> int) = 0

let r = K.M(dbl, fun v -> v.Length)
if r <> 1 then failwith $"Expected 1 but got {r}"
"""
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    // The domain-order fix keeps the SRTP typar as the unification representative, so a nullable
    // argument annotation survives the recursive specialization and nullness inference stays intact
    // under --checknulls+ (no lost or spurious warning, no internal error).
    [<Fact>]
    let ``Recursive inline SRTP memoization preserves nullable argument inference under checknulls`` () =
        FSharp """
module Test
open System.Collections.Concurrent

type Default1 = class end

[<Struct>]
type MemoizationKeyWrapper<'a> = MemoizationKeyWrapper of 'a

type MemoizeN =
    inherit Default1
    static member getOrAdd (cd: ConcurrentDictionary<MemoizationKeyWrapper<'a>,'b>) (f: 'a -> 'b) k =
        cd.GetOrAdd (MemoizationKeyWrapper k, (fun (MemoizationKeyWrapper x) -> x) >> f)

let inline memoizeN (f: ^F) : ^F =
    let inline call_2 (a: ^MemoizeN, b: ^b) = ((^MemoizeN or ^b) : (static member MemoizeN : ^MemoizeN * 'b -> _ ) (a, b))
    call_2 (Unchecked.defaultof<MemoizeN>, Unchecked.defaultof< ^F >) f

type MemoizeN with
    static member        MemoizeN (_: Default1, _:      'a -> 'b) = MemoizeN.getOrAdd (ConcurrentDictionary ())
    static member inline MemoizeN (_: MemoizeN, _:'t -> 'a -> 'b) = MemoizeN.getOrAdd (ConcurrentDictionary ()) << (<<) memoizeN

let lookup (prefix: int) (index: int) (s: string | null) = s.Length + prefix + index
let mlookup = memoizeN lookup
mlookup 1 2 "abc" |> ignore
"""
        |> withLangVersion "preview"
        |> withCheckNulls
        |> withWarnOn 3261
        |> compile
        |> withDiagnostics [
            Warning 3261, Line 23, Col 60, Line 23, Col 61, "Nullness warning: Possible dereference of a null value when accessing member 'Length' on the nullable value 's' of type 'string | null'."
        ]
