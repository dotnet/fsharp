namespace EmittedIL.RealInternalSignature

open Xunit
open FSharp.Test
open FSharp.Test.Compiler

module Inlining =

    let verifyCompilation compilation =
        compilation
        |> withOptions [ "--test:EmitFeeFeeAs100001" ]
        |> asExe
        |> withOptimize
        |> withEmbeddedPdb
        |> withEmbedAllSource
        |> ignoreWarnings
        |> compile
        |> verifyILBaseline

    let withRealInternalSignature realSig compilation =
        compilation
        |> withOptions [if realSig then "--realsig+" else "--realsig-" ]

    // SOURCE=Match01.fs SCFLAGS="-a --optimize+" COMPILE_ONLY=1 POSTCMD="..\\CompareIL.cmd Match01.dll"	# Match01.fs
    [<Theory; FileInlineData("Match01.fs", Realsig=BooleanOptions.Both)>]
    let ``Match01_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompilation

    // Regression baseline for dotnet/fsharp#20368: the inline StackGuard.Guard shape must inline the
    // [<InlineIfLambda>] lambda on the common path. In `callDirect` the closure `newobj` is confined to
    // the cold else-branch (common path allocates nothing); `callPiped` shows the `<|` form hoisting it
    // to method entry. A regression that reintroduces a common-path allocation changes this baseline.
    // Realsig has no effect on this IL, so a single variant is snapshotted.
    [<Theory; FileInlineData("StackGuardInlineIfLambda.fs")>]
    let ``StackGuardInlineIfLambda_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompilation

    [<Theory; FileInlineData("Regression_TLR_MutualInnerRec.fs", Realsig=BooleanOptions.Both)>]
    let ``Regression_TLR_MutualInnerRec_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompilation

    [<Theory; FileInlineData("Regression_TLR_MutualInnerRec_Point2D.fs", Realsig=BooleanOptions.Both)>]
    let ``Regression_TLR_MutualInnerRec_Point2D_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompilation

    [<Theory; FileInlineData("Regression_TLR_MutualInnerRec_Generic.fs", Realsig=BooleanOptions.Both)>]
    let ``Regression_TLR_MutualInnerRec_Generic_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompilation

    [<Theory; FileInlineData("Regression_TLR_MutualInnerRec_CapturedEnv.fs", Realsig=BooleanOptions.Both)>]
    let ``Regression_TLR_MutualInnerRec_CapturedEnv_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompilation

    // Baseline lock for dotnet/fsharp#19933: a closure inside a `type C with member ...`
    // augmentation must nest inside C (realsig+) so it can reach C's IL-private members.
    // Realsig=Both snapshots both the realsig+ nesting and the realsig- lowering.
    [<Theory; FileInlineData("AugmentationClosureNesting.fs", Realsig=BooleanOptions.Both)>]
    let ``AugmentationClosureNesting_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompilation

    // SOURCE=Match02.fs SCFLAGS="-a --optimize+" COMPILE_ONLY=1 POSTCMD="..\\CompareIL.cmd Match02.dll"	# Match02.fs
    [<Theory; FileInlineData("Match02.fs")>]
    let ``Match02_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompilation

    // SOURCE=StructUnion01.fs SCFLAGS="-a --optimize+" COMPILE_ONLY=1 POSTCMD="..\\CompareIL.cmd StructUnion01.dll"	# StructUnion01.fs
    [<Theory; FileInlineData("StructUnion01.fs")>]
    let ``StructUnion01_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompilation

    [<Theory; FileInlineData("FSharpDelegateBetaReduction.fs", Realsig=BooleanOptions.True, Optimize=BooleanOptions.Both)>]
    let ``FSharpDelegateBetaReduction_fs`` compilation =
        compilation
        |> getCompilation
        |> withOptions [ "--test:EmitFeeFeeAs100001" ]
        |> asExe
        |> withEmbeddedPdb
        |> withEmbedAllSource
        |> ignoreWarnings
        |> compile
        |> verifyILBaseline

    [<Fact>]
    let ``List contains inlining`` () =
        Fsx """module Test
let data = [nanf |> float;5.0;infinity]
let found = data |> List.contains nan
        """
        |> asExe
        |> compile
        (* This is the essential aspect of the IL we are interested in - doing a direct specialized 'ceq' on primitive values, and not going via a GenericEqualityIntrinsic call*)
        |> verifyIL
            ["""
    .method assembly static bool  contains@1<a>(!!a e,
                                                  class [FSharp.Core]Microsoft.FSharp.Collections.FSharpList`1<float64> xs1) cil managed
      {
        .custom instance void [runtime]System.Runtime.CompilerServices.CompilerGeneratedAttribute::.ctor() = ( 01 00 00 00 ) 
        
        .maxstack  4
        .locals init (class [FSharp.Core]Microsoft.FSharp.Collections.FSharpList`1<float64> V_0,
                 class [FSharp.Core]Microsoft.FSharp.Collections.FSharpList`1<float64> V_1,
                 float64 V_2)
        IL_0000:  ldarg.1
        IL_0001:  call       instance class [FSharp.Core]Microsoft.FSharp.Collections.FSharpList`1<!0> class [FSharp.Core]Microsoft.FSharp.Collections.FSharpList`1<float64>::get_TailOrNull()
        IL_0006:  brfalse.s  IL_000a
    
        IL_0008:  br.s       IL_000c
    
        IL_000a:  ldc.i4.0
        IL_000b:  ret
    
        IL_000c:  ldarg.1
        IL_000d:  stloc.0
        IL_000e:  ldloc.0
        IL_000f:  call       instance class [FSharp.Core]Microsoft.FSharp.Collections.FSharpList`1<!0> class [FSharp.Core]Microsoft.FSharp.Collections.FSharpList`1<float64>::get_TailOrNull()
        IL_0014:  stloc.1
        IL_0015:  ldloc.0
        IL_0016:  call       instance !0 class [FSharp.Core]Microsoft.FSharp.Collections.FSharpList`1<float64>::get_HeadOrDefault()
        IL_001b:  stloc.2
        IL_001c:  ldc.r8     (00 00 00 00 00 00 F8 FF)
        IL_0025:  ldloc.2
        IL_0026:  ceq
        IL_0028:  brfalse.s  IL_002c
    
        IL_002a:  ldc.i4.1
        IL_002b:  ret
    
        IL_002c:  ldarg.0
        IL_002d:  ldloc.1
        IL_002e:  starg.s    xs1
        IL_0030:  starg.s    e
        IL_0032:  br.s       IL_0000
      }"""]

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Inlining field with private module`` (realSig) =
        Fsx """
module private PrivateModule =
    let moduleValue = 1

    let inline getModuleValue () =
        moduleValue

[<EntryPoint>]
let main argv =
    //   [FS1118] Failed to inline the value 'getModuleValue' marked 'inline', perhaps because a recursive value was marked 'inline'
    //   (fixed by making PrivateModule internal instead of private)
    PrivateModule.getModuleValue () |> ignore
    0
            """
        |> withOptimize
        |> withRealInternalSignature realSig
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Inlining field with private class`` (realSig) =
        Fsx """
type private FirstType () =
    member this.FirstMethod () = ()

type private SecondType () =
    member this.SecondMethod () =
        let inline callFirstMethod (first: FirstType) =
            first.FirstMethod ()

        callFirstMethod (FirstType())

printfn $"{(SecondType ()).SecondMethod()}"
            """
        |> withOptimize
        |> withRealInternalSignature realSig
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    [<InlineData(true)>]        // RealSig
    [<InlineData(false)>]       // Regular
    [<Theory>]
    let ``Inlining deep local functions field with private class`` (realSig) =
        Fsx """
type private FirstType () =
    member this.FirstMethod () = ()

type private SecondType () =
    member this.SecondMethod () =
        let inline callFirstMethod (first: FirstType) =
            first.FirstMethod ()

        let inline callFirstMethodDeeper (first: FirstType) =
            callFirstMethod (first)

        let inline callFirstMethodMoreDeeper (first: FirstType) =
            callFirstMethodDeeper (first)

        let inline callFirstMethodMostDeeply (first: FirstType) =
            callFirstMethodMoreDeeper (first)

        callFirstMethodMostDeeply (FirstType())

printfn $"{(SecondType ()).SecondMethod()}"
            """
        |> withOptimize
        |> withRealInternalSignature realSig
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    [<Theory>]
    [<InlineData("--optimize-")>]
    [<InlineData("--optimize+")>]
    let ``Issue 20614 - inline base call to inline member`` optimization =
        let library =
            FSharp """
module InlineBaseCall

type One() =
    member inline _.Source1 x = x
    member inline _.P = 5

type Two() =
    inherit One()
    member inline this.Source2 x = base.Source1 x
    // A generic sibling that uses 'base' wraps the members in a free-choice type binding
    member inline this.P2 = base.P
    member this.Generic x = base.Source1 x
"""
            |> withOptions [ optimization ]
            |> asLibrary

        FSharp """
module Consumer

open InlineBaseCall

[<EntryPoint>]
let main _ =
    let two = Two()
    if two.Source2 42 = 42 && two.P2 = 5 && two.Generic "a" = "a" then 0 else 1
"""
        |> withReferences [ library ]
        |> withOptions [ optimization ]
        |> asExe
        |> compileAndRun
        |> shouldSucceed

    [<Theory>]
    [<InlineData("--optimize-")>]
    [<InlineData("--optimize+")>]
    let ``Issue 20614 - base reference cannot escape inline member`` optimization =
        FSharp """
module InlineBaseCall

type One() =
    member _.Value = 2
    member inline this.Source1 x = this.Value + x

type Two() =
    inherit One()
    member inline this.Source2 x = base.Source1 x
    member inline this.Text () = base.ToString()
"""
        |> withOptions [ optimization ]
        |> asLibrary
        |> compile
        |> shouldFail
        |> withErrorCodes [ 3925; 3925 ]

    let private issue20912Library =
        """
module State

#nowarn "9"

open System.Threading
open Microsoft.FSharp.NativeInterop

let mutable value = "ok"
let mutable counter = 0

let inline read () = Volatile.Read(&value)
let inline write (v: string) = Volatile.Write(&value, v)
let inline bump () = Interlocked.Increment(&counter)
let readNI () = Volatile.Read(&value)
let inline readPlain () = value
let inline internal readIf flag = if flag then Volatile.Read(&value) else "no"
let inline update ([<InlineIfLambda>] f: string -> string) = Volatile.Write(&value, f (Volatile.Read(&value)))
let inline bang () = update (fun x -> x + "!")

module Inner =
    let mutable value = "inner"
    let inline read () = Volatile.Read(&value)

module Srtp =
    let mutable value = "srtp"
    let inline get () = Volatile.Read(&value)

    let inline readAs< ^T when ^T: (static member Id: string -> string)> () =
        (^T: (static member Id: string -> string) get ())

    let inline localAs< ^T when ^T: (static member Id: string -> string)> () =
        let inline g () = get ()
        (^T: (static member Id: string -> string) g ())

    let inline readNoAs< ^T when ^T: (static member Id: string -> string)> () =
        (^T: (static member Id: string -> string) readIf false)

    let inline readDirect< ^T when ^T: (static member Id: string -> string)> () =
        (^T: (static member Id: string -> string) Volatile.Read(&value))

    let inline readYes< ^T when ^T: (static member Id: string -> string)> () =
        (^T: (static member Id: string -> string) readIf true)

    let inline readFlag< ^T when ^T: (static member Id: string -> string)> flag =
        (^T: (static member Id: string -> string) (if flag then Volatile.Read(&value) else "no"))

    let mutable other = "other"

    let inline pick< ^T when ^T: (static member Id: string -> string)> flag =
        (^T: (static member Id: string -> string) (if flag then Volatile.Read(&value) else Volatile.Read(&other)))

    let inline upd< ^T when ^T: (static member Id: string -> string)> () =
        Volatile.Write(&value, (^T: (static member Id: string -> string) Volatile.Read(&value)))
        value

module Forced =
    let mutable value = "forced"
    let inline get () = Volatile.Read(&value)

    [<NoDynamicInvocation>]
    let inline read () = get ()

    [<NoDynamicInvocation>]
    let inline nested () =
        let inline g () = get ()
        g ()

module Frame =
    let mutable value = "frame"
    let inline get () = Volatile.Read(&value)

    let inline withBuffer () =
        let p = NativePtr.stackalloc<byte> 1
        NativePtr.write p 1uy
        get () + string (NativePtr.read p)
"""

    let private issue20912App call =
        $"""
module App

type T =
    static member Id(s: string) = s

let inline apply ([<InlineIfLambda>] f: unit -> string) = f ()

[<EntryPoint>]
let main _ =
    printfn "%%s" ({call})
    0
"""

    let private issue20912Lib realSig =
        FSharp issue20912Library
        |> withName "Lib"
        |> withOptions [ "--optimize+" ]
        |> withRealInternalSignature realSig
        |> asLibrary

    [<Theory>]
    [<InlineData("State.read ()", "ok", "--optimize+", false, "call       string [Lib]State::read()", "ldsflda")>]
    [<InlineData("(State.write \"ok2\"; State.value)", "ok2", "--optimize+", false, "", "ldsflda")>]
    [<InlineData("string (State.bump ())", "1", "--optimize+", false, "", "ldsflda")>]
    [<InlineData("State.readNI ()", "ok", "--optimize+", false, "", "ldsflda")>]
    [<InlineData("State.Inner.read ()", "inner", "--optimize+", false, "", "ldsflda")>]
    [<InlineData("State.Srtp.readAs<T> ()", "srtp", "--optimize+", false, "call       string [Lib]State/Srtp::get()", "ldsflda")>]
    [<InlineData("State.Srtp.localAs<T> ()", "srtp", "--optimize+", false, "call       string [Lib]State/Srtp::get()", "ldsflda")>]
    [<InlineData("State.Srtp.readNoAs<T> ()", "no", "--optimize+", false, "", "readIf")>]
    [<InlineData("State.Srtp.readFlag<T> false", "no", "--optimize+", false, "", "ldsflda")>]
    [<InlineData("(State.bang (); State.value)", "ok!", "--optimize+", false, "call       void [Lib]State::bang()", "State::update")>]
    [<InlineData("State.read ()", "ok", "--optimize+", true, "", "State::read()")>]
    [<InlineData("State.readPlain ()", "ok", "--optimize+", false, "call       string [Lib]State::get_value()", "State::readPlain")>]
    [<InlineData("State.read ()", "ok", "--optimize-", false, "", "")>]
    [<InlineData("apply State.read", "ok", "--optimize+", false, "", "ldsflda")>]
    [<InlineData("apply State.readNI", "ok", "--optimize+", false, "", "ldsflda")>]
    [<InlineData("State.Forced.read ()", "forced", "--optimize+", false, "call       string [Lib]State/Forced::get()", "ldsflda")>]
    [<InlineData("State.Forced.nested ()", "forced", "--optimize+", false, "call       string [Lib]State/Forced::get()", "ldsflda")>]
    [<InlineData("State.Frame.withBuffer ()", "frame1", "--optimize+", false, "call       string [Lib]State/Frame::get()", "ldsflda")>]
    let ``Issue 20912 - address of module mutable in cross-assembly inline``
        (call: string, expected: string, exeOptimization: string, sameAssembly: bool, ilPresent: string, ilAbsent: string)
        =
        for realSig in [ false; true ] do
            let app = issue20912App call

            let exe =
                if sameAssembly then
                    FSharp issue20912Library
                    |> withAdditionalSourceFile (SourceCodeFileKind.Create("App.fs", app))
                else
                    FSharp app |> withReferences [ issue20912Lib realSig ]

            let result =
                exe
                |> withOptions [ exeOptimization ]
                |> withRealInternalSignature realSig
                |> compileExeAndRun
                |> shouldSucceed
                |> withDiagnostics []
                |> withStdOutContains expected

            if ilPresent <> "" then
                result |> verifyILPresent [ ilPresent ]

            if ilAbsent <> "" then
                result |> verifyILNotPresent [ ilAbsent ]

    [<Theory>]
    [<InlineData("State.Srtp.readDirect<T> ()", "--optimize+", 1)>]
    [<InlineData("State.Srtp.readDirect<T> ()", "--optimize-", 1)>]
    [<InlineData("State.Srtp.readYes<T> ()", "--optimize+", 1)>]
    [<InlineData("State.Srtp.readYes<T> ()", "--optimize-", 1)>]
    [<InlineData("State.Srtp.pick<T> false", "--optimize+", 1)>]
    [<InlineData("State.Srtp.upd<T> ()", "--optimize+", 1)>]
    [<InlineData("State.Srtp.upd<T> ()", "--optimize-", 1)>]
    let ``Issue 20912 - must-inline cross-assembly body taking address of module mutable warns``
        (call: string, exeOptimization: string, warnings: int)
        =
        for realSig in [ false; true ] do
            let result =
                FSharp(issue20912App call)
                |> withReferences [ issue20912Lib realSig ]
                |> withOptions [ exeOptimization ]
                |> withRealInternalSignature realSig
                |> asExe
                |> compile
                |> shouldFail
                |> withWarningCodes [ 3926 ]

            Assert.Equal(warnings, result.Output.Diagnostics.Length)
            Assert.All(result.Output.Diagnostics, fun d -> Assert.Equal(11, d.Range.StartLine))

    [<Theory>]
    [<InlineData("--optimize+")>]
    [<InlineData("--optimize-")>]
    let ``Issue 20912 - callback dropped by its inline function does not warn for a surviving copy`` (exeOptimization: string) =
        for realSig in [ false; true ] do
            let result =
                FSharp
                    """
module App

type T =
    static member Id(s: string) = s

[<NoDynamicInvocation>]
let inline skip ([<InlineIfLambda>] _f: unit -> string) = "skip"

[<EntryPoint>]
let main _ =
    printfn "%s" (skip (fun () -> State.Srtp.readDirect<T> ()))
    printfn "%s" (State.Srtp.readDirect<T> ())
    0
"""
                |> withReferences [ issue20912Lib realSig ]
                |> withOptions [ exeOptimization ]
                |> withRealInternalSignature realSig
                |> asExe
                |> compile
                |> shouldFail
                |> withWarningCodes [ 3926 ]

            Assert.Equal(1, result.Output.Diagnostics.Length)
            Assert.Equal(13, result.Output.Diagnostics[0].Range.StartLine)



    [<Theory>]
    [<InlineData("Mid.read false", "no", false)>]
    [<InlineData("Mid.read true", "srtp", true)>]
    let ``Issue 20912 - inline body already holding another assembly's field address is inlined, not called``
        (call: string, expected: string, warns: bool)
        =
        for realSig in [ false; true ] do
            // Mid.read's exported body holds &State.Srtp.value, as an older compiler also produced.
            let mid =
                FSharp
                    """
module Mid

type T =
    static member Id(s: string) = s

let inline read flag = if flag then State.Srtp.readDirect<T> () else "no"
"""
                |> withName "Mid"
                |> withReferences [ issue20912Lib realSig ]
                |> withOptions [ "--optimize+"; "--nowarn:3926" ]
                |> withRealInternalSignature realSig
                |> asLibrary

            let result =
                FSharp(issue20912App call)
                |> withReferences [ issue20912Lib realSig; mid ]
                |> withOptions [ "--optimize+" ]
                |> withRealInternalSignature realSig
                |> asExe
                |> compile

            if warns then
                result |> shouldFail |> withWarningCodes [ 3926 ] |> ignore
            else
                result
                |> shouldSucceed
                |> withDiagnostics []
                |> run
                |> shouldSucceed
                |> withStdOutContains expected
                |> verifyILNotPresent [ "Mid::read" ]
                |> ignore

    [<Fact>]
    let ``Issue 20912 - helper made internal only by signature is inlined into exported SRTP body`` () =
        for realSig in [ false; true ] do
            let lib =
                Fsi
                    """
module Sig

val mutable value: string
val inline internal get: flag: bool -> string
val inline readAs< ^T when ^T: (static member Id: string -> string)> : unit -> string
"""
                |> withAdditionalSourceFile (
                    FsSource
                        """
module Sig

open System.Threading

let mutable value = "sig"
let inline get flag = if flag then Volatile.Read(&value) else "no"

let inline readAs< ^T when ^T: (static member Id: string -> string)> () =
    (^T: (static member Id: string -> string) get false)
"""
                )
                |> withName "Lib"
                |> withOptions [ "--optimize+" ]
                |> withRealInternalSignature realSig
                |> asLibrary

            FSharp(issue20912App "Sig.readAs<T> ()")
            |> withReferences [ lib ]
            |> withOptions [ "--optimize+" ]
            |> withRealInternalSignature realSig
            |> compileExeAndRun
            |> shouldSucceed
            |> withDiagnostics []
            |> withStdOutContains "no"
            |> verifyILNotPresent [ "Sig::get" ]
            |> ignore

    // Test empty string pattern optimization in inlining
    [<Theory; FileInlineData("EmptyStringPattern.fs")>]
    let ``EmptyStringPattern_fs`` compilation =
        compilation
        |> getCompilation
        |> verifyCompilation
