module FSharp.Compiler.Service.Tests.Symbols

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Service.Tests.Common
open FSharp.Compiler.Symbols
open FSharp.Compiler.Syntax
open FSharp.Compiler.SyntaxTrivia
open FSharp.Test.Assert
open Xunit

module ActivePatterns =
    let completePatternInput = """
let (|True|False|) = function
    | true -> True
    | false -> False

match true with
| True | False -> ()
"""

    let partialPatternInput = """
let (|String|_|) = function
    | :? String -> Some ()
    | _ -> None

match "foo" with
| String
| _ -> ()
"""

    let getCaseUsages source line =
         let fileName, options = mkTestFileAndOptions [| |]
         let _, checkResults = parseAndCheckFile fileName source options

         checkResults.GetAllUsesOfAllSymbolsInFile()
         |> Array.ofSeq
         |> Array.filter (fun su -> su.Range.StartLine = line && su.Symbol :? FSharpActivePatternCase)
         |> Array.map (fun su -> su.Symbol :?> FSharpActivePatternCase)

    [<Fact>]
    let ``Active pattern case indices`` () =
        let getIndices = Array.map (fun (case: FSharpActivePatternCase) -> case.Index)

        getCaseUsages completePatternInput 7 |> getIndices |> shouldEqual [| 0; 1 |]
        getCaseUsages partialPatternInput 7 |> getIndices |> shouldEqual [| 0 |]

    [<Fact>]
    let ``Active pattern group names`` () =
        let getGroupName (case: FSharpActivePatternCase) = case.Group.Name.Value

        getCaseUsages completePatternInput 7 |> Array.head |> getGroupName |> shouldEqual "|True|False|"
        getCaseUsages partialPatternInput 7 |> Array.head |> getGroupName |> shouldEqual "|String|_|"

module ExternDeclarations =
    [<Fact>]
    let ``Access modifier`` () =
        let parseResults, checkResults = getParseAndCheckResults """
extern int a()
extern int public b()
extern int private c()
"""
        let (SynModuleOrNamespace (decls = decls)) = getSingleModuleLikeDecl parseResults.ParseTree

        [ None
          Some "Public"
          Some "Private" ]
        |> List.zip decls
        |> List.iter (fun (actual, expected) ->
            match actual with
            | SynModuleDecl.Let (bindings = [SynBinding (accessibility = access)]) -> Option.map string access |> shouldEqual expected
            | decl -> failwithf "unexpected decl: %O" decl)

        [ "a", (true, false, false, false)
          "b", (true, false, false, false)
          "c", (false, false, false, true) ]
        |> List.iter (fun (name, expected) ->
            match findSymbolByName name checkResults with
            | :? FSharpMemberOrFunctionOrValue as mfv ->
                let access = mfv.Accessibility
                (access.IsPublic, access.IsProtected, access.IsInternal, access.IsPrivate)
                |> shouldEqual expected
            | _ -> failwithf "Couldn't get mfv: %s" name)

    [<Fact>]
    let ``Range of attribute should be included in SynDecl.Let and SynBinding`` () =
        let parseResults =
            getParseResults
                """
[<DllImport("oleacc.dll")>]
extern int AccessibleChildren()"""

        match parseResults with
        | ParsedInput.ImplFile (ParsedImplFileInput (contents = [ SynModuleOrNamespace.SynModuleOrNamespace(decls = [
            SynModuleDecl.Let(isRecursive = false ; bindings = [ SynBinding(range = mb) ] ; range = ml)
        ]) ])) ->
            assertRange (2, 0) (3, 31) ml
            assertRange (2, 0) (3, 31) mb
        | _ -> failwith "Could not get valid AST"

    [<Fact>]
    let ``void keyword in extern`` () =
        let ast = getParseResults """
[<DllImport(@"__Internal", CallingConvention = CallingConvention.Cdecl)>]
extern void setCallbridgeSupportTarget(IntPtr newTarget)
"""

        match ast with
        | ParsedInput.ImplFile(ParsedImplFileInput(contents = [
            SynModuleOrNamespace.SynModuleOrNamespace(decls = [
                SynModuleDecl.Let(isRecursive = false ; bindings = [ SynBinding(returnInfo =
                    Some (SynBindingReturnInfo(typeName =
                        SynType.App(typeName =
                            SynType.LongIdent(SynLongIdent([unitIdent], [], [Some (IdentTrivia.OriginalNotation "void")])))))) ] )
                ])
            ])) ->
            Assert.Equal("unit", unitIdent.idText)
        | _ ->
            failwith $"Could not get valid AST, got {ast}"

    [<Fact>]
    let ``nativeptr in extern`` () =
        let ast = getParseResults """
[<DllImport(@"__Internal", CallingConvention = CallingConvention.Cdecl)>]
extern int AccessibleChildren(int* x)
"""

        match ast with
        | ParsedInput.ImplFile(ParsedImplFileInput(contents = [
            SynModuleOrNamespace.SynModuleOrNamespace(decls = [
                SynModuleDecl.Let(isRecursive = false ; bindings = [ SynBinding(headPat =
                    SynPat.LongIdent(argPats = SynArgPats.Pats [
                        SynPat.Tuple(elementPats = [
                            SynPat.Attrib(pat = SynPat.Typed(targetType = SynType.App(typeName = SynType.LongIdent(
                                SynLongIdent([nativeptrIdent], [], [Some (IdentTrivia.OriginalNotation "*")])
                                ))))
                        ])
                    ])) ])
                ])
            ])) ->
            Assert.Equal("nativeptr", nativeptrIdent.idText)
        | _ ->
            failwith $"Could not get valid AST, got {ast}"

    [<Fact>]
    let ``byref in extern`` () =
        let ast = getParseResults """
[<DllImport(@"__Internal", CallingConvention = CallingConvention.Cdecl)>]
extern int AccessibleChildren(obj& x)
"""

        match ast with
        | ParsedInput.ImplFile(ParsedImplFileInput(contents = [
            SynModuleOrNamespace.SynModuleOrNamespace(decls = [
                SynModuleDecl.Let(isRecursive = false ; bindings = [ SynBinding(headPat =
                    SynPat.LongIdent(argPats = SynArgPats.Pats [
                        SynPat.Tuple(elementPats = [
                            SynPat.Attrib(pat = SynPat.Typed(targetType = SynType.App(typeName = SynType.LongIdent(
                                SynLongIdent([byrefIdent], [], [Some (IdentTrivia.OriginalNotation "&")])
                                ))))
                        ])
                    ])) ])
                ])
            ])) ->
            Assert.Equal("byref", byrefIdent.idText)
        | _ ->
            failwith $"Could not get valid AST, got {ast}"

    [<Fact>]
    let ``nativeint in extern`` () =
        let ast = getParseResults """
[<DllImport(@"__Internal", CallingConvention = CallingConvention.Cdecl)>]
extern int AccessibleChildren(void* x)
"""

        match ast with
        | ParsedInput.ImplFile(ParsedImplFileInput(contents = [
            SynModuleOrNamespace.SynModuleOrNamespace(decls = [
                SynModuleDecl.Let(isRecursive = false ; bindings = [ SynBinding(headPat =
                    SynPat.LongIdent(argPats = SynArgPats.Pats [
                        SynPat.Tuple(elementPats = [
                            SynPat.Attrib(pat = SynPat.Typed(targetType = SynType.App(typeName = SynType.LongIdent(
                                SynLongIdent([nativeintIdent], [], [Some (IdentTrivia.OriginalNotation "void*")])
                                ))))
                        ])
                    ])) ])
                ])
            ])) ->
            Assert.Equal("nativeint", nativeintIdent.idText)
        | _ ->
            failwith $"Could not get valid AST, got {ast}"

module XmlDocSig =

    [<Fact>]
    let ``XmlDocSig of modules in namespace`` () =
        let source = """
namespace Ns1
module Mod1 =
    let val1 = 1
    module Mod2 =
       let func2 () = ()
"""
        let fileName, options = mkTestFileAndOptions [| |]
        let _, checkResults = parseAndCheckFile fileName source options

        let mod1 = checkResults.PartialAssemblySignature.FindEntityByPath ["Ns1"; "Mod1"] |> Option.get
        let mod2 = checkResults.PartialAssemblySignature.FindEntityByPath ["Ns1"; "Mod1"; "Mod2"] |> Option.get
        let mod1val1 = mod1.MembersFunctionsAndValues |> Seq.find (fun m -> m.DisplayName = "val1")
        let mod2func2 = mod2.MembersFunctionsAndValues |> Seq.find (fun m -> m.DisplayName = "func2")
        mod1.XmlDocSig |> shouldEqual "T:Ns1.Mod1"
        mod2.XmlDocSig |> shouldEqual "T:Ns1.Mod1.Mod2"
        mod1val1.XmlDocSig |> shouldEqual "P:Ns1.Mod1.val1"
        mod2func2.XmlDocSig |> shouldEqual "M:Ns1.Mod1.Mod2.func2"

    [<Fact>]
    let ``XmlDocSig of modules`` () =
         let source = """
module Mod1 
let val1 = 1
module Mod2 =
    let func2 () = ()
"""
         let fileName, options = mkTestFileAndOptions [| |]
         let _, checkResults = parseAndCheckFile fileName source options

         let mod1 = checkResults.PartialAssemblySignature.FindEntityByPath ["Mod1"] |> Option.get
         let mod2 = checkResults.PartialAssemblySignature.FindEntityByPath ["Mod1"; "Mod2"] |> Option.get
         let mod1val1 = mod1.MembersFunctionsAndValues |> Seq.find (fun m -> m.DisplayName = "val1")
         let mod2func2 = mod2.MembersFunctionsAndValues |> Seq.find (fun m -> m.DisplayName = "func2")
         mod1.XmlDocSig |> shouldEqual "T:Mod1"
         mod2.XmlDocSig |> shouldEqual "T:Mod1.Mod2"
         mod1val1.XmlDocSig |> shouldEqual "P:Mod1.val1"
         mod2func2.XmlDocSig |> shouldEqual "M:Mod1.Mod2.func2"

    // https://github.com/dotnet/fsharp/issues/21082
    [<Fact>]
    let ``XmlDocSig of conversion operators includes the return type`` () =
        let source = """
module M
type Money() =
    static member op_Explicit(m: Money) : int = 0
    static member op_Explicit(m: Money) : float = 0.0
"""
        let fileName, options = mkTestFileAndOptions [| |]
        let _, checkResults = parseAndCheckFile fileName source options

        let money = checkResults.PartialAssemblySignature.FindEntityByPath ["M"; "Money"] |> Option.get
        let decimal =
            checkResults.ProjectContext.GetReferencedAssemblies()
            |> List.pick (fun asm -> asm.Contents.FindEntityByPath ["System"; "Decimal"])
        let opExplicitSigs (e: FSharpEntity) =
            e.MembersFunctionsAndValues
            |> Seq.filter (fun m -> m.CompiledName = "op_Explicit")
            |> Seq.map _.XmlDocSig
            |> Set.ofSeq

        opExplicitSigs money |> shouldEqual (set [ "M:M.Money.op_Explicit(M.Money)~System.Int32"; "M:M.Money.op_Explicit(M.Money)~System.Double" ])
        opExplicitSigs decimal |> Set.contains "M:System.Decimal.op_Explicit(System.Decimal)~System.Int32" |> shouldEqual true

module XmlDocSigOfILMethods =
    open System.IO
    open System.Text.RegularExpressions
    open FSharp.Test.Compiler

    /// Compiles 'source' as Docs.dll without interface data, lets 'rewriteXml' replace Docs.xml,
    /// and returns the originally generated doc IDs and a lookup of the XmlDocSigs of an imported entity's members.
    let private importWithoutInterfaceData source (rewriteXml: string -> string) =
        let outDir = TestFramework.createTemporaryDirectory ()
        let xmlPath = Path.Combine(outDir.FullName, "Docs.xml")

        let dllPath =
            FSharp source
            |> asLibrary
            |> withName "Docs"
            |> withOutputDirectory (Some outDir)
            |> withNoInterfaceData
            |> withOptions [ $"--doc:{xmlPath}" ]
            |> compile
            |> shouldSucceed
            |> fun result -> result.OutputPath.Value

        let generatedXml = File.ReadAllText xmlPath
        File.WriteAllText(xmlPath, rewriteXml generatedXml)

        let generatedIds =
            Regex.Matches(generatedXml, "<member name=\"([^\"]+)\">")
            |> Seq.cast<Match>
            |> Seq.map (fun m -> m.Groups[1].Value)
            |> set

        let fileName, options = mkTestFileAndOptions [| $"-r:{dllPath}" |]
        let _, checkResults = parseAndCheckFile fileName "module M" options

        let xmlDocSigs path =
            checkResults.ProjectContext.GetReferencedAssemblies()
            |> List.pick (fun asm -> asm.Contents.FindEntityByPath path)
            |> _.MembersFunctionsAndValues
            |> Seq.filter (fun m -> not m.IsConstructor)
            |> Seq.map _.XmlDocSig
            |> set

        generatedIds, xmlDocSigs

    let private methodIdsOf (prefix: string) (ids: Set<string>) =
        ids |> Set.filter _.StartsWith(prefix, System.StringComparison.Ordinal)

    // https://github.com/dotnet/fsharp/issues/21082
    [<Fact>]
    let ``XmlDocSig of return-type overloads imported without interface data matches the generated XML`` () =
        let generatedIds, xmlDocSigs =
            importWithoutInterfaceData """
namespace Docs
type Parser() =
    /// Int.
    [<AllowOverloadOnReturnType>]
    static member Parse(text: string) : int = 0
    /// Float.
    [<AllowOverloadOnReturnType>]
    static member Parse(text: string) : float = 0.0
    /// Single.
    [<AllowOverloadOnReturnType>]
    static member Single(text: string) : int = 0
    /// Generic int.
    [<AllowOverloadOnReturnType>]
    static member Gen<'a>(x: 'a) : int = 0
    /// Generic same.
    [<AllowOverloadOnReturnType>]
    static member Gen<'a>(x: 'a) : 'a = x
    /// Convert.
    [<CompiledName("op_Explicit")>]
    static member Convert(p: Parser) : int = 0
    /// Convert to a 2D array.
    static member op_Explicit(p: Parser) : int[,] = Array2D.zeroCreate 0 0
    /// Checked convert.
    static member op_CheckedExplicit(p: Parser) : int = 0
    /// Renamed convert.
    [<CompiledName("ToFloat")>]
    static member op_Explicit(p: Parser) : float = 0.0
    /// Instance, not a conversion.
    member this.op_Implicit(s: string) : int = 0
    /// Two args, not a conversion.
    static member op_Implicit(p: Parser, n: int) : int = 0
    /// Same compiled name, string.
    [<CompiledName("Conv")>]
    static member A(x: int) : string = ""
    /// Same compiled name, int.
    [<CompiledName("Conv")>]
    static member B(x: int) : int = 0

type C() =
    /// Property.
    member _.P : int = 0
    /// Method sharing the getter's compiled name.
    [<CompiledName("get_P")>]
    member _.Read() : string = ""

#nowarn "3535"
type IConv<'T> =
    /// Slot, not special-name.
    static abstract op_Explicit: int -> 'T

module Ext =
    type Parser with
        /// Extension convert.
        static member op_Explicit(p: Parser) : float = 0.0

module Funcs =
    /// Same compiled name, string.
    [<CompiledName("Conv")>]
    let a (x: int) : string = ""
    /// Same compiled name, int.
    [<CompiledName("Conv")>]
    let b (x: int) : int = 0
"""
                // No documented IDs, so the fallback to legacy IDs cannot hide a mismatch.
                (fun _ -> "<doc><members/></doc>")

        xmlDocSigs ["Docs"; "Parser"] |> shouldEqual (methodIdsOf "M:Docs.Parser." generatedIds)
        generatedIds |> Set.contains "M:Docs.Parser.op_Explicit(Docs.Parser)~System.Int32[0:,0:]" |> shouldEqual true

        xmlDocSigs ["Docs"; "C"] |> methodIdsOf "M:" |> shouldEqual (set [ "M:Docs.C.get_P" ])
        generatedIds |> Set.contains "M:Docs.C.get_P" |> shouldEqual true

        xmlDocSigs ["Docs"; "IConv`1"] |> shouldEqual (set [ "M:Docs.IConv`1.op_Explicit(System.Int32)" ])
        generatedIds |> Set.contains "M:Docs.IConv`1.op_Explicit(System.Int32)" |> shouldEqual true

        // The generated ID keeps the '.' of the compiled extension name; the IL path encodes it as '#'.
        xmlDocSigs ["Docs"; "Ext"]
        |> shouldEqual (set [ "M:Docs.Ext.Parser#op_Explicit#Static(Docs.Parser)~System.Double" ])
        generatedIds |> Set.contains "M:Docs.Ext.Parser.op_Explicit.Static(Docs.Parser)~System.Double" |> shouldEqual true

        xmlDocSigs ["Docs"; "Funcs"]
        |> shouldEqual (set [ "M:Docs.Funcs.Conv(System.Int32)~System.String"; "M:Docs.Funcs.Conv(System.Int32)~System.Int32" ])
        Set.isSubset (xmlDocSigs ["Docs"; "Funcs"]) generatedIds |> shouldEqual true

    [<Fact>]
    let ``XmlDocSig of conversion operators falls back to the unsuffixed ID of older XML files`` () =
        let generatedIds, xmlDocSigs =
            importWithoutInterfaceData """
namespace Docs
type Money() =
    /// To int.
    static member op_Explicit(m: Money) : int = 0
"""
                (fun xml -> Regex.Replace(xml, "~[^\"]+\"", "\""))

        generatedIds |> methodIdsOf "M:" |> shouldEqual (set [ "M:Docs.Money.op_Explicit(Docs.Money)~System.Int32" ])
        xmlDocSigs ["Docs"; "Money"] |> shouldEqual (set [ "M:Docs.Money.op_Explicit(Docs.Money)" ])

    [<Fact>]
    let ``XmlDocSig of methods with multi-dimensional array parameters falls back to the IDs of older XML files`` () =
        let generatedIds, xmlDocSigs =
            importWithoutInterfaceData """
namespace Docs
type Arrays() =
    /// Rank 2.
    static member Two(a: int[,]) = 0
    /// Rank 3.
    static member Three(a: int[,,]) = 0
    /// Rank 2 to int.
    static member op_Explicit(a: Arrays) : int[,] = Array2D.zeroCreate 0 0
"""
                // Older compilers wrote rank 'n' arrays as '[0:, 0:, ...]' with 'n - 1' dimensions and no '~ReturnType'.
                (fun xml -> xml.Replace("[0:,0:,0:]", "[0:, 0:]").Replace("[0:,0:]", "[0:]").Replace("~System.Int32[0:]", ""))

        generatedIds |> methodIdsOf "M:" |> shouldEqual (set [
            "M:Docs.Arrays.Two(System.Int32[0:,0:])"
            "M:Docs.Arrays.Three(System.Int32[0:,0:,0:])"
            "M:Docs.Arrays.op_Explicit(Docs.Arrays)~System.Int32[0:,0:]" ])

        xmlDocSigs ["Docs"; "Arrays"] |> shouldEqual (set [
            "M:Docs.Arrays.Two(System.Int32[0:])"
            "M:Docs.Arrays.Three(System.Int32[0:, 0:])"
            "M:Docs.Arrays.op_Explicit(Docs.Arrays)" ])

module Attributes =
    [<Fact>]
    let ``Emit conditional attributes`` () =
        let source = """
open System
open System.Diagnostics

[<Conditional("Bar")>]
type FooAttribute() =
    inherit Attribute()

[<Foo>]
let x = 123
"""
        let fileName, options = mkTestFileAndOptions [| "--noconditionalerasure" |]
        let _, checkResults = parseAndCheckFile fileName source options

        checkResults.GetAllUsesOfAllSymbolsInFile()
        |> Array.ofSeq
        |> Array.tryFind (fun su -> su.Symbol.DisplayName = "x")
        |> Option.orElseWith (fun _ -> failwith "Could not get symbol")
        |> Option.map (fun su -> su.Symbol :?> FSharpMemberOrFunctionOrValue)
        |> Option.iter (fun symbol -> symbol.Attributes.Count |> shouldEqual 1)

    [<Fact>]
    let ``FCS - [<X>] surfaces on the method's Attributes only`` () =
        let source = """
open System.ComponentModel
type Calculator() =
    [<Description "method">]
    member _.Compu{caret}te () = 1
"""
        let mfv = (Checker.getSymbolUse source).Symbol :?> FSharpMemberOrFunctionOrValue
        mfv.HasAttribute<System.ComponentModel.DescriptionAttribute>() |> shouldEqual true
        mfv.ReturnParameter.HasAttribute<System.ComponentModel.DescriptionAttribute>() |> shouldEqual false

    [<Fact>]
    let ``FCS - [<return: X>] surfaces on ReturnParameter.Attributes only`` () =
        let source = """
open System.ComponentModel
type Calculator() =
    [<return: Description "return">]
    member _.Compu{caret}te () = 1
"""
        let mfv = (Checker.getSymbolUse source).Symbol :?> FSharpMemberOrFunctionOrValue
        mfv.HasAttribute<System.ComponentModel.DescriptionAttribute>() |> shouldEqual false
        mfv.ReturnParameter.HasAttribute<System.ComponentModel.DescriptionAttribute>() |> shouldEqual true

    [<Fact>]
    let ``FCS - [<X>] and [<return: X>] surface independently on the same member`` () =
        let source = """
open System.ComponentModel
type Calculator() =
    [<Description "method">]
    [<return: Description "return">]
    member _.Compu{caret}te () = 1
"""
        let mfv = (Checker.getSymbolUse source).Symbol :?> FSharpMemberOrFunctionOrValue
        mfv.HasAttribute<System.ComponentModel.DescriptionAttribute>() |> shouldEqual true
        mfv.ReturnParameter.HasAttribute<System.ComponentModel.DescriptionAttribute>() |> shouldEqual true

module Types =
    [<Fact>]
    let ``FSharpType.Print parent namespace qualifiers`` () =
        let _, checkResults = getParseAndCheckResults """
namespace Ns1.Ns2
type T() = class end
type A = T

namespace Ns1.Ns3
type B = Ns1.Ns2.T

namespace Ns1.Ns4
open Ns1.Ns2
type C = Ns1.Ns2.T

namespace Ns1.Ns5
open Ns1
type D = Ns1.Ns2.T

namespace Ns1.Ns2.Ns6
type E = Ns1.Ns2.T
"""
        [| "A", "T"
           "B", "Ns1.Ns2.T"
           "C", "T"
           "D", "Ns2.T"
           "E", "Ns1.Ns2.T" |]
        |> Array.iter (fun (symbolName, expectedPrintedType) ->
            let symbolUse = findSymbolUseByName symbolName checkResults
            match symbolUse.Symbol with
            | :? FSharpEntity as entity ->
                entity.AbbreviatedType.Format(symbolUse.DisplayContext)
                |> shouldEqual expectedPrintedType

            | _ -> failwithf "Couldn't get entity: %s" symbolName)

    [<Fact>]
    let ``Interface 01`` () =
        let _, checkResults = getParseAndCheckResults """
open System

IDisposable
"""
        findSymbolUseByName "IDisposable" checkResults |> ignore

    [<Fact>]
    let ``Interface 02`` () =
        let _, checkResults = getParseAndCheckResults """
System.IDisposable
"""
        findSymbolUseByName "IDisposable" checkResults |> ignore

    [<Fact>]
    let ``Interface 03`` () =
        let _, checkResults = getParseAndCheckResults """
open System

{ new IDisposable with }
"""
        findSymbolUseByName "IDisposable" checkResults |> ignore


    [<Fact>]
    let ``Interface 04 - Type arg`` () =
        let _, checkResults = getParseAndCheckResults """
open System.Collections.Generic

IList<int>
"""
        let symbolUse = findSymbolUseByName "IList`1" checkResults
        let symbol = symbolUse.Symbol :?> FSharpEntity
        let typeArg = symbol.GenericArguments[0]
        typeArg.Format(symbolUse.DisplayContext) |> shouldEqual "int"

    [<Fact>]
    let ``Interface 05 - Type arg`` () =
        let _, checkResults = getParseAndCheckResults """
type I<'T> =
    abstract M: 'T -> unit

{ new I<_> with
      member this.M(i: int) = () }
"""
        let symbolUse =
            getSymbolUses checkResults
            |> Seq.findBack (fun symbolUse -> symbolUse.Symbol.DisplayName = "I")

        let symbol = symbolUse.Symbol :?> FSharpEntity
        let typeArg = symbol.GenericArguments[0]
        typeArg.Format(symbolUse.DisplayContext) |> shouldEqual "int"

    [<Fact>]
    let ``Interface 06 - Type arg`` () =
        let _, checkResults = getParseAndCheckResults """
type I<'T> =
    abstract M: 'T -> unit

{ new I<int> with
      member this.M _ = () }
"""
        let symbolUse =
            getSymbolUses checkResults
            |> Seq.findBack (fun symbolUse -> symbolUse.Symbol.DisplayName = "I")

        let symbol = symbolUse.Symbol :?> FSharpEntity
        let typeArg = symbol.GenericArguments[0]
        typeArg.Format(symbolUse.DisplayContext) |> shouldEqual "int"

    [<Fact>]
    let ``Operator 01 - Type arg`` () =
        let _, checkResults = getParseAndCheckResults """
[1] |> ignore
"""
        let _symbolUses = checkResults.GetAllUsesOfAllSymbolsInFile()
        ()

    [<Fact>]
    let ``FSharpType.Format can use prefix representations`` () =
            let _, checkResults = getParseAndCheckResults """
type 't folks =
| Nil
| Cons of 't * 't folks

let tester: int folks = Cons(1, Nil)
"""
            let prefixForm = "folks<int>"
            let entity = "tester"
            let symbolUse = findSymbolUseByName entity checkResults
            match symbolUse.Symbol with
            | :? FSharpMemberOrFunctionOrValue as v ->
                    v.FullType.Format (symbolUse.DisplayContext.WithPrefixGenericParameters())
                    |> shouldEqual prefixForm
            | _ -> failwithf "Couldn't get member: %s" entity

    [<Fact>]
    let ``FSharpType.Format can use suffix representations`` () =
            let _, checkResults = getParseAndCheckResults """
type Folks<'t> =
| Nil
| Cons of 't * Folks<'t>

let tester: Folks<int> = Cons(1, Nil)
"""
            let suffixForm = "int Folks"
            let entity = "tester"
            let symbolUse = findSymbolUseByName entity checkResults
            match symbolUse.Symbol with
            | :? FSharpMemberOrFunctionOrValue as v ->
                    v.FullType.Format (symbolUse.DisplayContext.WithSuffixGenericParameters())
                    |> shouldEqual suffixForm
            | _ -> failwithf "Couldn't get member: %s" entity

    [<Fact>]
    let ``FSharpType.Format defaults to derived suffix representations`` () =
            let _, checkResults = getParseAndCheckResults """
type Folks<'t> =
| Nil
| Cons of 't * Folks<'t>

type 't Group = 't list

let tester: Folks<int> = Cons(1, Nil)

let tester2: int Group = []
"""
            let cases =
                ["tester", "Folks<int>"
                 "tester2", "int Group"]
            cases
            |> List.iter (fun (entityName, expectedTypeFormat) ->
                let symbolUse = findSymbolUseByName entityName checkResults
                match symbolUse.Symbol with
                | :? FSharpMemberOrFunctionOrValue as v ->
                        v.FullType.Format symbolUse.DisplayContext
                        |> shouldEqual expectedTypeFormat
                | _ -> failwithf "Couldn't get member: %s" entityName
            )

    [<Theory>]
    [<InlineData 2>]
    [<InlineData 6>]
    [<InlineData 32>]
    let ``FsharpType.Format default to arrayNd shorthands for multidimensional arrays`` rank =
            let commas = System.String(',', rank - 1)
            let _, checkResults = getParseAndCheckResults $""" let myArr : int[{commas}] = Unchecked.defaultOf<_>"""
            let symbolUse = findSymbolUseByName "myArr" checkResults
            match symbolUse.Symbol  with
            | :? FSharpMemberOrFunctionOrValue as v ->
                v.FullType.Format symbolUse.DisplayContext
                |> shouldEqual $"int array{rank}d"

            | other -> failwithf "myArr was supposed to be a value, but is %A"  other

    [<Fact>]
    let ``FSharpType.Format with top-level prefix generic parameters style`` () =
        let _, checkResults = getParseAndCheckResults """
let f (x: int list seq) = ()
"""
        let symbolUse = findSymbolUseByName "x" checkResults
        let symbol = symbolUse.Symbol :?> FSharpMemberOrFunctionOrValue
        let typeArg = symbol.FullType
        let displayContext = symbolUse.DisplayContext

        let topLevelPrefixStyle =
            displayContext.WithTopLevelPrefixGenericParameters()

        let topLevelPrefixWithNestedPrefixStyle1 =
            displayContext.WithPrefixGenericParameters().WithTopLevelPrefixGenericParameters()

        // Should be idempotent
        let topLevelPrefixWithNestedPrefixStyle2 =
            topLevelPrefixWithNestedPrefixStyle1.WithTopLevelPrefixGenericParameters()

        [ typeArg.Format(topLevelPrefixStyle)
          typeArg.Format(topLevelPrefixWithNestedPrefixStyle1)
          typeArg.Format(topLevelPrefixWithNestedPrefixStyle2) ]
        |> shouldBe [
            "seq<int list>"
            "seq<list<int>>"
            "seq<list<int>>" ]

    [<Fact>]
    let ``Unfinished long ident type `` () =
        let _, checkResults = getParseAndCheckResults """
let g (s: string) = ()

let f1 a1 a2 a3 a4 =
    if true then
        a1
        a2

    a3
    a4

    g a2
    g a4

let f2 b1 b2 b3 b4 b5 =
    if true then
        b1.
        b2.
        b5.

    b3.
    b4.

    g b2
    g b4
    g b5.
"""
        let symbolTypes =
            ["a1", Some "unit"
             "a2", Some "unit"
             "a3", Some "unit"
             "a4", Some "unit"

             "b1", None
             "b2", Some "string"
             "b3", None
             "b4", Some "string"
             "b5", None]
            |> dict

        for symbol in getSymbolUses checkResults |> getSymbols do
            match symbol with
            | :? FSharpMemberOrFunctionOrValue as mfv ->
                match symbolTypes.TryGetValue(mfv.DisplayName) with
                | true, Some expectedType ->
                    mfv.FullType.TypeDefinition.DisplayName |> shouldEqual expectedType
                | true, None ->
                    mfv.FullType.IsGenericParameter |> shouldEqual true
                    mfv.FullType.AllInterfaces.Count |> shouldEqual 0
                | _ -> ()
            | _ -> ()

    [<Theory>]
    [<InlineData("(string | null) list", "(string | null) list")>]
    [<InlineData("(string | null)", "string | null")>]
    [<InlineData("string | null * int", "(string | null) * int")>]
    [<InlineData("int * string | null", "int * (string | null)")>]
    [<InlineData("int * string | null * int", "int * (string | null) * int")>]
    [<InlineData("(int -> int) | null", "(int -> int) | null")>]
    [<InlineData("((int -> int) | null) list", "((int -> int) | null) list")>]
    [<InlineData("((int -> int) | null -> int) | null", "((int -> int) | null -> int) | null")>]
    [<InlineData("int -> string | null", "int -> string | null")>]
    [<InlineData("string | null -> int", "string | null -> int")>]
    [<InlineData("int -> int * string | null", "int -> int * (string | null)")>]
    [<InlineData("int -> string | null -> int", "int -> string | null -> int")>]
    [<InlineData("('a | null) list", "('a | null) list")>]
    [<InlineData("('a | null)", "'a | null")>]
    let ``Nullable types`` declaredType formattedType =
        let _, checkResults = getParseAndCheckResults $"""
let f (x: {declaredType}) = ()
"""
        let symbolUse = findSymbolUseByName "x" checkResults
        let symbol = symbolUse.Symbol :?> FSharpMemberOrFunctionOrValue
        let typeArg = symbol.FullType
        typeArg.Format(symbolUse.DisplayContext) |> shouldEqual formattedType

    [<Theory>]
    [<InlineData("let x: IEnumerable<int> = []", "IEnumerable<int>")>]
    [<InlineData("let x = [1].AsEnumerable()", "int seq")>]
    let ``Format IEnumerable`` code formattedType =
        let _, checkResults = getParseAndCheckResults $"""
open System.Collections.Generic
open System.Linq
{code}
"""
        let symbolUse = findSymbolUseByName "x" checkResults
        let symbol = symbolUse.Symbol :?> FSharpMemberOrFunctionOrValue
        let typeArg = symbol.FullType
        typeArg.Format(symbolUse.DisplayContext) |> shouldEqual formattedType


module FSharpMemberOrFunctionOrValue =
    let private chooseMemberOrFunctionOrValue (su: FSharpSymbolUse) =
        match su.Symbol with :? FSharpMemberOrFunctionOrValue as mfv -> Some mfv | _ -> None

    let private pickPropertySymbol (su: FSharpSymbolUse) =
        match su.Symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv when mfv.IsProperty -> Some (mfv, su.Range)
        | _ -> None

    [<Fact>]
    let ``Both Set and Get symbols are present`` () =
        let context, checkResults = Checker.getCheckedResolveContext """
namespace Foo

type Foo =
    member _.X{caret}
            with get (y: int) : string = ""
            and set (a: int) (b: float) = ()
"""

        // "X" resolves a symbol but it will either be the property, get or set symbol.
        // Use get_ or set_ to differentiate.
        let xPropertySymbol, _ = checkResults.GetSymbolUses(context) |> List.pick pickPropertySymbol

        Assert.True xPropertySymbol.IsProperty
        Assert.True xPropertySymbol.HasGetterMethod
        Assert.True xPropertySymbol.HasSetterMethod

        let getSymbol = findSymbolUseByName "get_X" checkResults
        match getSymbol.Symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            Assert.Equal(1, mfv.CurriedParameterGroups.[0].Count)
        | symbol -> failwith $"Expected {symbol} to be FSharpMemberOrFunctionOrValue"

        let setSymbol = findSymbolUseByName "set_X" checkResults
        match setSymbol.Symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            Assert.Equal(2, mfv.CurriedParameterGroups.[0].Count)
        | symbol -> failwith $"Expected {symbol} to be FSharpMemberOrFunctionOrValue"

    [<Fact>]
    let ``AutoProperty with get, set has property symbol 01`` () =
        let symbols = Checker.getSymbolUses """
namespace Foo

type Foo =
    member val AutoPropGe{caret}tSet = 0 with get, set
"""
        let autoPropertySymbol, mAutoPropSymbolUse = symbols |> List.pick pickPropertySymbol
        Assert.True autoPropertySymbol.IsProperty
        Assert.True autoPropertySymbol.HasGetterMethod
        Assert.True autoPropertySymbol.HasSetterMethod
        Assert.True (autoPropertySymbol.GetterMethod.CompiledName.StartsWith("get_"))
        Assert.True (autoPropertySymbol.SetterMethod.CompiledName.StartsWith("set_"))
        assertRange (5, 15) (5, 29) mAutoPropSymbolUse

        let symbols = symbols |> List.choose chooseMemberOrFunctionOrValue
        match symbols with
        | [ propMfv; setMfv; getMfv ] ->
            Assert.True propMfv.IsProperty
            Assert.True(getMfv.CompiledName.StartsWith("get_"))
            Assert.True(setMfv.CompiledName.StartsWith("set_"))
        | _ -> failwith $"Expected three symbols, got %A{symbols}"

    // https://github.com/dotnet/fsharp/issues/3939
    [<Fact>]
    let ``AutoProperty with get, set does not expose compiler-generated v symbol`` () =
        let _, checkResults = getParseAndCheckResults """
namespace Foo

type Foo =
    member val AutoPropGetSet = 0 with get, set
"""
        let allSymbols = checkResults.GetAllUsesOfAllSymbolsInFile()
        let allMfvs = allSymbols |> Seq.choose (fun su -> match su.Symbol with :? FSharpMemberOrFunctionOrValue as mfv -> Some mfv | _ -> None) |> Seq.toList
        // The compiler-generated `v` setter parameter should NOT appear in symbol uses
        let vSymbols = allMfvs |> List.filter (fun mfv -> mfv.DisplayName = "v")
        Assert.True(vSymbols.IsEmpty, $"Compiler-generated 'v' symbol should not be exposed via GetAllUsesOfAllSymbolsInFile, but found {vSymbols.Length} occurrences")
        // The compiler-generated backing field should also not appear
        let backingFieldSymbols = allMfvs |> List.filter (fun mfv -> mfv.DisplayName.Contains("@"))
        Assert.True(backingFieldSymbols.IsEmpty, $"Compiler-generated backing field should not appear, but found: {backingFieldSymbols |> List.map (fun m -> m.DisplayName)}")

    let private selfIdentifierRanges (checkResults: FSharpCheckFileResults) =
        checkResults.GetAllUsesOfAllSymbolsInFile()
        |> Seq.filter (fun su -> chooseMemberOrFunctionOrValue su |> Option.exists _.IsMemberThisValue)
        |> Seq.map (fun su -> getRangeCoords su.Range)
        |> Seq.sort
        |> Seq.toArray

    [<Theory>]
    [<InlineData "this">]
    [<InlineData "self">]
    [<InlineData "__">]
    let ``Self identifier is reported at its declaration and at its uses`` (selfId: string) =
        let _, checkResults = getParseAndCheckResults $"""
namespace Foo

type Foo() =
    member {selfId}.M() = {selfId}.N()
    member {selfId}.N() = 1
"""
        let n = selfId.Length

        Assert.Equal<((int * int) * (int * int)) array>(
            [| (5, 11), (5, 11 + n); (5, 18 + n), (5, 18 + 2 * n); (6, 11), (6, 11 + n) |],
            selfIdentifierRanges checkResults
        )

    [<Fact>]
    let ``Synthesized auto-property self identifier does not shadow the property range`` () =
        let _, checkResults = getParseAndCheckResults """
namespace Foo

type Foo =
    member val AutoPropGetSet = 0 with get, set
"""
        Assert.Empty(selfIdentifierRanges checkResults)

    [<Fact>]
    let ``Property symbol is resolved for property`` () =
        let symbols = Checker.getSymbolUses """
type X(y: string) =
    member val Y{caret} = y with get, set
"""
        let propSymbol, _ = symbols |> List.pick pickPropertySymbol
        Assert.True propSymbol.IsProperty
        Assert.True propSymbol.HasGetterMethod
        Assert.True propSymbol.HasSetterMethod
        assertRange (3, 15) (3, 16) propSymbol.SignatureLocation.Value

    [<Fact>]
    let ``Multiple relevant symbols for type name`` () =
        let context, checkResults = Checker.getCheckedResolveContext """
// This is a generated file; the original input is 'FSInteractiveSettings.txt'
namespace FSInteractiveSettings

type internal SR{caret} () =

    static let mutable swallowResourceText = false

    /// If set to true, then all error messages will just return the filled 'holes' delimited by ',,,'s - this is for language-neutral testing (e.g. localization-invariant baselines).
    static member SwallowResourceText with get () = swallowResourceText
                                        and set (b) = swallowResourceText <- b
    // END BOILERPLATE
"""
        let context = { context with Names = [""] } // Override the context to get the extra symbols
        let symbols = checkResults.GetSymbolUses(context) |> List.map _.Symbol
        match symbols with
        | [ :? FSharpMemberOrFunctionOrValue as cctor
            :? FSharpMemberOrFunctionOrValue as ctor
            :? FSharpEntity as entity  ] ->
            Assert.Equal(".cctor", cctor.CompiledName)
            Assert.Equal(".ctor", ctor.CompiledName)
            Assert.Equal("SR", entity.DisplayName)
        | _ -> failwith "Expected symbols"

    [<Fact>]
    let ``AutoProperty with get has get symbol attached to property name`` () =
        let symbolUse = Checker.getSymbolUse """
namespace Foo

type Foo() =
    member val B{caret}ar = 0 with get
"""
        match symbolUse.Symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            Assert.True mfv.IsPropertyGetterMethod
            assertRange (5, 15) (5, 18) mfv.SignatureLocation.Value
        | symbols -> failwith $"Unexpected symbols, got %A{symbols}"

    [<Fact>]
    let ``Property with get has symbol attached to property name`` () =
        let symbolUse = Checker.getSymbolUse """
namespace F

type Foo() =
    let mutable b = 0
    member this.Coun{caret}t with get () = b
"""
        match symbolUse.Symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            Assert.True mfv.IsPropertyGetterMethod
            assertRange (6, 16) (6, 21) mfv.SignatureLocation.Value
        | symbols -> failwith $"Unexpected symbols, got %A{symbols}"

    [<Fact>]
    let ``Property with set has symbol attached to property name`` () =
        let symbolUse = Checker.getSymbolUse """
namespace F

type Foo() =
    let mutable b = 0
    member this.Coun{caret}t with set (v:int) = b <- v
"""
        match symbolUse.Symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            Assert.True mfv.IsPropertySetterMethod
            assertRange (6, 16) (6, 21) mfv.SignatureLocation.Value
        | symbols -> failwith $"Unexpected symbols, got %A{symbols}"

    [<Fact>]
    let ``Property with set/get has property symbol`` () =
        let symbolUses = Checker.getSymbolUses """
namespace F

type Foo() =
    let mutable b = 0
    member this.Coun{caret}t with set (v:int) = b <- v and get () = b
"""
        let propSymbol, _ = symbolUses |> List.pick pickPropertySymbol
        Assert.True propSymbol.IsProperty
        Assert.True propSymbol.HasGetterMethod
        Assert.True propSymbol.HasSetterMethod
        assertRange (6, 16) (6, 21) propSymbol.SignatureLocation.Value

    [<Fact>]
    let ``Property usage is reported properly`` () =
        let context, checkResults = Checker.getCheckedResolveContext """
module X

type Foo() =
    let mutable b = 0
    member x.Nam{caret}e
        with get() = 0
        and set (v: int) = ()

ignore (Foo().Name)
"""
        let propertySymbolUse, _ = checkResults.GetSymbolUses(context) |> List.pick pickPropertySymbol
        let usages =  checkResults.GetUsesOfSymbolInFile(propertySymbolUse)
        Assert.Equal(2, usages.Length)
        Assert.True usages.[0].IsFromDefinition
        Assert.True usages.[1].IsFromUse

    [<Fact>]
    let ``Property symbol is present after critical error`` () =
        let context, checkResults = Checker.getCheckedResolveContext """
module X

let _ = UnresolvedName

type X() =
    member val Y{caret} = 1 with get, set
"""
        let _propertySymbolUse, _ = checkResults.GetSymbolUses(context) |> List.pick pickPropertySymbol
        Assert.False(Array.isEmpty checkResults.Diagnostics)

    [<Fact>]
    let ``Property symbol is present after critical error in property`` () =
        let context, checkResults = Checker.getCheckedResolveContext """
module Z

type X() =
    member val Y{caret} = UnresolvedName with get, set
"""
        let _propertySymbolUse, _ = checkResults.GetSymbolUses(context) |> List.pick pickPropertySymbol
        Assert.False (Array.isEmpty checkResults.Diagnostics)

    [<Fact>]
    let ``Property symbol on interface implementation`` () =
        let context, checkResults = Checker.getCheckedResolveContext """
module Z

type I =
    abstract P: int with get, set

type T() =
    interface I with
        member val P{caret} = 1 with get, set
"""
        let _propertySymbolUse, mProp = checkResults.GetSymbolUses(context) |> List.pick pickPropertySymbol
        assertRange (9, 19) (9, 20) mProp


    [<Fact>]
    let ``Repr info 01`` () =
        let _, checkResults =
            getParseAndCheckResults """
module Module

let f x = ()
"""
        let mfv = findSymbolByName "f" checkResults :?> FSharpMemberOrFunctionOrValue
        let param = mfv.CurriedParameterGroups[0][0]
        param.Name.Value |> shouldEqual "x"

    [<Fact>]
    let ``Repr info 02`` () =
        let _, checkResults =
            getParseAndCheckResults """
module Module

do
    let f x = ()
    ()
"""
        let mfv = findSymbolByName "f" checkResults :?> FSharpMemberOrFunctionOrValue
        let param = mfv.CurriedParameterGroups[0][0]
        param.Name.Value |> shouldEqual "x"

    [<Fact>]
    let ``Repr info 03`` () =
        let _, checkResults =
            getParseAndCheckResults """
module Module

type T() =
    let f x = ()
"""
        let mfv = findSymbolByName "f" checkResults :?> FSharpMemberOrFunctionOrValue
        let param = mfv.CurriedParameterGroups[0][0]
        param.Name.Value |> shouldEqual "x"

    // https://github.com/dotnet/fsharp/issues/16056
    [<Fact>]
    let ``Auto property DeclarationLocation points to property name, not get accessor`` () =
        let _, checkResults =
            getParseAndCheckResults """
module Module

type T() =
    member val Prop : int = 1 with get, set

let _ = T().Prop
"""
        let propUsageOpt =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Seq.tryFind (fun su ->
                match su.Symbol with
                | :? FSharpMemberOrFunctionOrValue as mfv ->
                    mfv.IsProperty && mfv.LogicalName = "Prop" && not su.IsFromDefinition
                | _ -> false)

        match propUsageOpt with
        | None -> failwith "Expected to find Prop usage symbol"
        | Some symbolUse ->
            match symbolUse.Symbol with
            | :? FSharpMemberOrFunctionOrValue as mfv ->
                let loc = mfv.DeclarationLocation
                // "    member val Prop" - 'P' in 'Prop' starts at column 15 (0-indexed)
                // Should NOT point to `get` accessor (which is at column 35)
                Assert.Equal(5, loc.StartLine)
                Assert.Equal(15, loc.StartColumn)
            | _ -> failwith "Expected FSharpMemberOrFunctionOrValue"

    [<Fact>]
    let ``IsPropertyAccessor true for getter`` () =
        let _, checkResults = getParseAndCheckResults """
module M
type MyClass() =
    member _.Prop with get() = 42
"""
        let mfv =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Seq.choose (fun s ->
                match s.Symbol with
                | :? FSharpMemberOrFunctionOrValue as m when m.LogicalName = "get_Prop" -> Some m
                | _ -> None)
            |> Seq.head
        Assert.True(mfv.IsPropertyAccessor)

    [<Fact>]
    let ``IsPropertyAccessor true for setter`` () =
        let _, checkResults = getParseAndCheckResults """
module M
type MyClass() =
    member val Prop = 0 with get, set
"""
        let setter =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Seq.tryPick (fun s ->
                match s.Symbol with
                | :? FSharpMemberOrFunctionOrValue as m when m.LogicalName = "set_Prop" -> Some m
                | _ -> None)
        match setter with
        | Some mfv -> Assert.True(mfv.IsPropertyAccessor)
        | None -> Assert.Fail("set_Prop not found")

    [<Fact>]
    let ``IsPropertyAccessor false for regular method`` () =
        let _, checkResults = getParseAndCheckResults """
module M
type MyClass() =
    member _.DoStuff() = 42
"""
        let mfv =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Seq.choose (fun s ->
                match s.Symbol with
                | :? FSharpMemberOrFunctionOrValue as m when m.LogicalName = "DoStuff" -> Some m
                | _ -> None)
            |> Seq.head
        Assert.False(mfv.IsPropertyAccessor)

    [<Fact>]
    let ``IsPropertyAccessor false for function`` () =
        let _, checkResults = getParseAndCheckResults """
module M
let myFunc x = x + 1
"""
        let mfv =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Seq.choose (fun s ->
                match s.Symbol with
                | :? FSharpMemberOrFunctionOrValue as m when m.LogicalName = "myFunc" -> Some m
                | _ -> None)
            |> Seq.head
        Assert.False(mfv.IsPropertyAccessor)

    [<Fact>]
    let ``Fable query pattern: filter accessor properties`` () =
        let _, checkResults = getParseAndCheckResults """
module M
type MyClass() =
    member _.Prop with get() = 42
    member _.Method() = 42
"""
        let members =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Seq.choose (fun s ->
                match s.Symbol with
                | :? FSharpMemberOrFunctionOrValue as m when m.IsPropertyAccessor -> Some m
                | _ -> None)
            |> List.ofSeq
        Assert.True(members.Length >= 1)
        Assert.True(
            members
            |> List.forall (fun m ->
                m.LogicalName.StartsWith("get_") || m.LogicalName.StartsWith("set_")))

module GetValSignatureText =
    let private assertSignature (expected:string) source (lineNumber, column, line, identifier) =
        let _, checkResults = getParseAndCheckResults source
        let symbolUseOpt = checkResults.GetSymbolUseAtLocation(lineNumber, column, line, [ identifier ])
        match symbolUseOpt with
        | None -> failwith "Expected symbol"
        | Some symbolUse ->
            match symbolUse.Symbol with
            | :? FSharpMemberOrFunctionOrValue as mfv ->
                let expected = expected.Replace("\r", "")
                let signature = mfv.GetValSignatureText(symbolUse.DisplayContext, symbolUse.Range)
                if expected <> signature.Value then
                    printfn $"Expected:\n{expected}\n\n\nActual:\n{signature.Value}"
                Assert.Equal(expected, signature.Value)
            | symbol -> failwith $"Expected FSharpMemberOrFunctionOrValue, got %A{symbol}"

    [<Fact>]
    let ``Signature text for let binding`` () =
        assertSignature
            "val a: b: int -> c: int -> int"
            "let a b c = b + c"
            (1, 4, "let a b c = b + c", "a")

    [<Fact>]
    let ``Signature text for member binding`` () =
        assertSignature
            "member Bar: a: int -> b: int -> int"
            """
type Foo() =
    member this.Bar (a:int) (b:int) : int = 0
"""
            (3, 19, "    member this.Bar (a:int) (b:int) : int = 0", "Bar")

#if NETCOREAPP
    [<Fact>]
    let ``Signature text for type with generic parameter in path`` () =
        assertSignature
            "new: builder: ImmutableArray<'T>.Builder -> ImmutableArrayViaBuilder<'T>"
            """
module Telplin

open System
open System.Collections.Generic
open System.Collections.Immutable

type ImmutableArrayViaBuilder<'T>(builder: ImmutableArray<'T>.Builder) =
    class end
"""
            (8, 29, "type ImmutableArrayViaBuilder<'T>(builder: ImmutableArray<'T>.Builder) =", ".ctor")
#endif

    [<Fact>]
    let ``Includes attribute for parameter`` () =
        assertSignature
            "val a: [<B>] c: int -> int"
            """
module Telplin

type BAttribute() =
    inherit System.Attribute()

let a ([<B>] c: int) : int = 0
"""
            (7, 5, "let a ([<B>] c: int) : int = 0", "a")

    [<Fact>]
    let ``Signature text for auto property`` () =
        assertSignature
            "member AutoPropGetSet: int with get, set"
            """
module T

type Foo() =
    member val AutoPropGetSet = 0 with get, set
"""
            (5, 29, "    member val AutoPropGetSet = 0 with get, set", "AutoPropGetSet")

    [<Fact>]
    let ``Signature text for property`` () =
        assertSignature
            "member X: y: int -> string with get\nmember X: a: int -> float with set"
            """
module T

type Foo() =
    member _.X
            with get (y: int) : string = ""
            and set (a: int) (b: float) = ()
"""
            (5, 14, "    member _.X", "X")

    [<Fact>]
    let ``Signature text for inline property`` () =
        assertSignature
            "member inline Item: i: int * j: char -> string with get\nmember inline Item: i: int * j: char -> string with set"
            """
module Meh

type Foo =
    member inline this.Item
        with get (i:int,j: char) : string = ""
        and set (i:int,j: char) (x:string) = printfn "%i %c" i j
"""
            (5, 27, "    member inline this.Item", "Item")

module AnonymousRecord =
    [<Fact>]
    let ``Anonymous record copy-and-update symbols usage`` () =
        let _, checkResults = getParseAndCheckResults """
module X
let f (x: {| A: int |}) =
    { x with A = 1 }
"""
        let getSymbolUses =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Array.ofSeq
            |> Array.filter(fun su ->
                match su.Symbol with
                | :? FSharpField as f when f.IsAnonRecordField -> true
                | _ -> false)

        Assert.Equal(2, getSymbolUses.Length)

    [<Fact>]
    let ``Anonymous anon record copy-and-update symbols usage`` () =
        let _, checkResults = getParseAndCheckResults """
module X
let f (x: {| A: int |}) =
    {| x with A = 1 |}
"""
        let getSymbolUses =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Array.ofSeq
            |> Array.filter(fun su ->
                match su.Symbol with
                | :? FSharpField as f when f.IsAnonRecordField -> true
                | _ -> false)

        Assert.Equal(2, getSymbolUses.Length)

    [<Fact>]
    let ``Anonymous record copy-and-update symbols usages`` () =
        let _, checkResults = getParseAndCheckResults """
        
module X
let f (r: {| A: int; C: int |}) =
    { r with A = 1; B = 2; C = 3 }
"""

        let getSymbolUses =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Array.ofSeq
            |> Array.filter(fun su ->
                match su.Symbol with
                | :? FSharpField as f when f.IsAnonRecordField -> true
                | _ -> false)

        Assert.Equal(4, getSymbolUses.Length)

    [<Fact>]
    let ``Anonymous anon record copy-and-update symbols usages`` () =
        let _, checkResults = getParseAndCheckResults """
        
module X
let f (r: {| A: int; C: int |}) =
    {| r with A = 1; B = 2; C = 3 |}
"""

        let getSymbolUses =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Array.ofSeq
            |> Array.filter(fun su ->
                match su.Symbol with
                | :? FSharpField as f when f.IsAnonRecordField -> true
                | _ -> false)

        Assert.Equal(5, getSymbolUses.Length)

    let private checkFieldUsage name typeName range source =
        let fieldSymbolUse = Checker.getSymbolUse source
        match fieldSymbolUse.Symbol with
        | :? FSharpField as field ->
            Assert.Equal(name, field.Name)
            Assert.Equal(typeName, field.DeclaringEntity.Value.CompiledName)
            assertRange (fst range) (snd range) fieldSymbolUse.Range

        | _ -> failwith "Symbol was not FSharpField"

    [<Fact>]
    let ``Nested copy-and-update`` () =
        let cases =
            [ "Zoo", ((4, 44), (4, 47))
              "Foo", ((4, 48), (4, 51))
              "Zoo", ((4, 57), (4, 60))
              "Zoo", ((4, 61), (4, 64))
              "Bar", ((4, 65), (4, 68))
              "Zoo", ((4, 74), (4, 77))
              "Bar", ((4, 78), (4, 81))
              "Foo", ((4, 87), (4, 90)) ]

        """
type RecordA<'a> = { Foo: 'a; Bar: int; Zoo: RecordA<'a> }

let nestedFunc (a: RecordA<int>) = { a with Zo{caret1}o.Fo{caret2}o = 1; Z{caret3}oo.Zo{caret4}o.B{caret5}ar = 2; Z{caret6}oo.B{caret7}ar = 3; Fo{caret8}o = 4 }
"""
        |> SourceContext.extractOrderedMarkedSources
        |> List.iter2 (fun (name, range) source -> checkFieldUsage name "RecordA`1" range source) cases

module ComputationExpressions =
    [<Fact>]
    let ``IsFromComputationExpression only returns true for 'builder' in 'builder { … }'`` () =
        let _, checkResults = getParseAndCheckResults """
type Builder () =
    member _.Return x = x
    member _.Run x = x

let builder = Builder ()

let x = builder { return 3 }
let y = builder
let z = Builder () { return 3 }

type A () =
    let builder = Builder ()
    let _ = builder { return 3 }

    static member Builder = Builder ()

type System.Object with
    static member Builder = Builder ()

let c = A.Builder { return 3 }
let d = System.Object.Builder { return 3 }
"""
        shouldEqual checkResults.Diagnostics [||]

        shouldEqual
            [
                // type Builder () =
                (2, 5), false

                // let builder = …
                (6, 4), false

                // … = Builder ()
                (6, 14), false

                // let x = builder { return 3 }
                (8, 8), false   // Item.Value _
                (8, 8), true    // Item.CustomBuilder _

                // let y = builder
                (9, 8), false

                // let z = Builder () { return 3 }
                (10, 8), false

                // let builder = …
                (13, 8), false

                // … = Builder ()
                (13, 18), false

                // let x = builder { return 3 }
                (14, 12), false   // Item.Value _
                (14, 12), true    // Item.CustomBuilder _

                // static member Builder = …
                (16, 18), false

                // … = Builder ()
                (16, 28), false

                // static member Builder = …
                (19, 18), false

                // … = Builder ()
                (19, 28), false

                // A.Builder { return 3 }
                (21, 8), false

                // System.Object.Builder { return 3 }
                (22, 8), false
            ]
            [
                for symbolUse in checkResults.GetAllUsesOfAllSymbolsInFile() |> Seq.sortBy (fun x -> x.Range.StartLine, x.Range.StartColumn) do
                    match symbolUse.Symbol.DisplayName with
                    | "Builder" | "builder" -> (symbolUse.Range.StartLine, symbolUse.Range.StartColumn), symbolUse.IsFromComputationExpression
                    | _ -> ()
            ]

    [<Fact>]
    let ``IsFromComputationExpression only returns true for 'builder' in 'builder<…> { … }'`` () =
        let _, checkResults = getParseAndCheckResults """
type Builder<'T> () =
    member _.Return x = x
    member _.Run x = x

let builder<'T> = Builder<'T> ()

let x = builder { return 3 }
let y = builder<int> { return 3 }
let z = builder<_> { return 3 }
let p = builder<int>
let q<'T> = builder<'T>
"""

        shouldEqual
            [
                // let builder<'T> = Builder<'T> ()
                (6, 4), false

                // let x = builder { return 3 }
                (8, 8), false   // Item.Value _
                (8, 8), true    // Item.CustomBuilder _

                // let y = builder<int> { return 3 }
                (9, 8), false   // Item.Value _
                (9, 8), true    // Item.CustomBuilder _

                // let z = builder<_> { return 3 }
                (10, 8), false  // Item.Value _
                (10, 8), true   // Item.CustomBuilder _

                // let p = builder<int>
                (11, 8), false

                // let q<'T> = builder<'T>
                (12, 12), false
            ]
            [
                for symbolUse in checkResults.GetAllUsesOfAllSymbolsInFile() do
                    if symbolUse.Symbol.DisplayName = "builder" then
                        (symbolUse.Range.StartLine, symbolUse.Range.StartColumn), symbolUse.IsFromComputationExpression
            ]

    [<Fact>]
    let ``IsFromComputationExpression only returns true for 'builder' in 'builder () { … }'`` () =
        let _, checkResults = getParseAndCheckResults """
type Builder () =
    member _.Return x = x
    member _.Run x = x

let builder () = Builder ()

let x = builder () { return 3 }
let y = builder ()
let z = builder
"""

        shouldEqual
            [
                // let builder () = Builder ()
                (6, 4), false

                // let x = builder () { return 3 }
                (8, 8), false   // Item.Value _
                (8, 8), true    // Item.CustomBuilder _

                // let y = builder ()
                (9, 8), false

                // let z = builder
                (10, 8), false
            ]
            [
                for symbolUse in checkResults.GetAllUsesOfAllSymbolsInFile() do
                    if symbolUse.Symbol.DisplayName = "builder" then
                        (symbolUse.Range.StartLine, symbolUse.Range.StartColumn), symbolUse.IsFromComputationExpression
            ]

module Member =
    [<Fact>]
    let ``Inherit 01`` () =
        let _, checkResults = getParseAndCheckResults """
type T() =
    inherit Foo()

    let i = 1
"""
        assertHasSymbolUsages ["i"] checkResults

module Event =
    [<Fact>]
    let ``CLIEvent member does not produce additional property symbol`` () =
        let allSymbols = Checker.getSymbolUses """
type T() =
    [<CLIEvent>]
    member this.Ev{caret}ent = Event<int>().Publish
"""
        let hasPropertySymbols =
            allSymbols
            |> List.exists (fun su ->
                match su.Symbol with
                | :? FSharpMemberOrFunctionOrValue as mfv -> mfv.IsProperty
                | _ -> false
            )

        Assert.False hasPropertySymbols

    [<Fact>]
    let ``CLIEvent is recognized as event`` () =
        let symbolUse = Checker.getSymbolUse """
type T() =
    [<CLIEvent>]
    member this.Ev{caret}ent = Event<int>().Publish
"""
        match symbolUse.Symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            Assert.True mfv.IsEvent
            Assert.StartsWith("E:", mfv.XmlDocSig)
        | _ -> failwith "Expected FSharpMemberOrFunctionOrValue"

    [<Fact>]
    let ``CLIEvent 01 - Synthetic range`` () =
        let _, checkResults = getParseAndCheckResults """
type T() =
    [<CLIEvent>]
    member this.Event = Event<int>().Publish
"""
        checkResults.GetAllUsesOfAllSymbolsInFile()
        |> Seq.exists (fun symbolUse -> symbolUse.Symbol.DisplayNameCore = "handler")
        |> shouldEqual false


module Delegates =
    [<Fact>]
    let ``IL metadata`` () =
        let _, checkResults = getParseAndCheckResults """
    module Delegates
    open System

    typeof<Delegate>
    typeof<MulticastDelegate>
    typeof<EventHandler>
    typeof<Action>
    """

        let symbols =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Seq.choose (fun su -> match su.Symbol with :? FSharpEntity as entity -> Some entity | _ -> None)
            |> Seq.map (fun su -> su.DisplayName, su)
            |> dict

        let delegateType = symbols["Delegate"]
        delegateType.IsDelegate |> shouldEqual false
        delegateType.IsClass |> shouldEqual true

        let multicastDelegateType = symbols["MulticastDelegate"]
        multicastDelegateType.IsDelegate |> shouldEqual false
        multicastDelegateType.IsClass |> shouldEqual true

        symbols["EventHandler"].IsDelegate |> shouldEqual true
        symbols["Action"].IsDelegate |> shouldEqual true

module Parameters =
    [<Fact>]
    let ``Optional 01`` () =
        let _, checkResults = getParseAndCheckResults """
type T =
    static member M(?a) = ()
"""
        checkResults.GetAllUsesOfAllSymbolsInFile()
        |> Seq.filter (fun su -> su.Range.StartLine = 3)
        |> Seq.map _.Symbol.DisplayName
        |> Seq.toList
        |> shouldEqual [ "M"; "a" ]

module MetadataAsText =
    [<Fact>]
    let ``TryGetMetadataAsText returns metadata for external enum field`` () =
        let _, checkResults = getParseAndCheckResults """
let test = System.DateTimeKind.Utc
"""
        let symbolUse = checkResults |> findSymbolUseByName "DateTimeKind"
        match symbolUse.Symbol with
        | :? FSharpEntity as symbol ->
            match symbol.TryGetMetadataText() with
            | Some metadataText ->
                metadataText.ToString() |> shouldContain "The time represented is UTC"
            | None ->
                failwith "Expected metadata text, got None"
        | _ -> failwith "Expected FSharpEntity symbol"

module MetadataAsTextILField =

    let private getMetadataTextForEntity (entityName: string) (source: string) : string =
        let _, checkResults = getParseAndCheckResults source
        let symbolUse = checkResults |> findSymbolUseByName entityName
        match symbolUse.Symbol with
        | :? FSharpEntity as entity ->
            match entity.TryGetMetadataText() with
            | Some text -> text.ToString()
            | None -> failwithf "Expected metadata text for %s, got None" entityName
        | other -> failwithf "Expected FSharpEntity for %s, got %A" entityName other

    [<Theory>]
    [<InlineData("System.Int32", "MaxValue", "2147483647")>]
    [<InlineData("System.Int32", "MinValue", "-2147483648")>]
    [<InlineData("System.Int64", "MaxValue", "9223372036854775807L")>]
    [<InlineData("System.Byte",  "MaxValue", "255uy")>]
    [<InlineData("System.SByte", "MinValue", "-128y")>]
    let ``IL literal static field renders with [<Literal>] attribute and value``
        (typeName: string, fieldName: string, expectedValueText: string) =
        let source = $"let _ = typeof<{typeName}>"
        let shortName = typeName.Substring(typeName.LastIndexOf('.') + 1)
        let metadataText = getMetadataTextForEntity shortName source

        Assert.Contains(fieldName, metadataText)

        let line =
            metadataText.Split('\n')
            |> Array.tryFind (fun l -> l.Contains("val " + fieldName + ":"))
            |> Option.defaultWith (fun () -> failwithf "field declaration for %s not found in metadata text:\n%s" fieldName metadataText)

        Assert.Contains("[<Literal>]", metadataText)
        Assert.Contains("= " + expectedValueText, line)

    [<Fact>]
    let ``System.Char.MaxValue renders as a literal field`` () =
        let metadataText = getMetadataTextForEntity "Char" "let _ = typeof<System.Char>"

        Assert.Contains("[<Literal>]", metadataText)
        let line =
            metadataText.Split('\n')
            |> Array.tryFind (fun l -> l.Contains("val MaxValue:"))
            |> Option.defaultWith (fun () -> failwithf "MaxValue declaration not found:\n%s" metadataText)
        Assert.Contains("=", line)
        Assert.False(line.TrimEnd().EndsWith(": char"),
                    sprintf "MaxValue line is missing its literal value: %s" line)

    [<Fact>]
    let ``IL const string field renders with [<Literal>] and the quoted string value`` () =
        let metadataText =
            getMetadataTextForEntity "RuntimeFeature" "let _ = typeof<System.Runtime.CompilerServices.RuntimeFeature>"

        Assert.Contains("[<Literal>]", metadataText)
        let line =
            metadataText.Split('\n')
            |> Array.tryFind (fun l -> l.Contains("val PortablePdb:"))
            |> Option.defaultWith (fun () -> failwithf "PortablePdb declaration not found:\n%s" metadataText)
        Assert.Contains("= \"PortablePdb\"", line)
        Assert.DoesNotContain("value unavailable", line)

    [<Fact>]
    let ``System.String.Empty (initonly, non-literal) renders without [<Literal>] and without value`` () =
        let metadataText = getMetadataTextForEntity "String" "let _ = typeof<System.String>"

        let line =
            metadataText.Split('\n')
            |> Array.tryFind (fun l -> l.Contains("val Empty:"))
            |> Option.defaultWith (fun () -> failwithf "Empty not found:\n%s" metadataText)

        Assert.Contains("static val", line)
        Assert.DoesNotContain("=", line)

module IsByRef =
    // https://github.com/dotnet/fsharp/issues/3532
    [<Fact>]
    let ``FSharpEntity.IsByRef is true for byref return type of address-of operator`` () =
        let _, checkResults =
            getParseAndCheckResults
                """
let mutable x = 1
let y = &x
"""

        let symbolUse = findSymbolUseByName "op_AddressOf" checkResults

        match symbolUse.Symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            let retTy = mfv.ReturnParameter.Type

            Assert.True(
                retTy.HasTypeDefinition,
                $"Expected return type of op_AddressOf to have a TypeDefinition, got: %A{retTy}"
            )

            Assert.True(
                retTy.TypeDefinition.IsByRef,
                $"Expected return type TypeDefinition.IsByRef = true for op_AddressOf, got entity: %s{retTy.TypeDefinition.DisplayName}"
            )
        | symbol -> failwith $"Expected FSharpMemberOrFunctionOrValue but got %A{symbol}"

    [<Fact>]
    let ``FSharpEntity.IsByRef is true for byref type used explicitly`` () =
        let _, checkResults =
            getParseAndCheckResults
                """
let f (x: byref<int>) = x <- 42
"""

        let symbolUse = findSymbolUseByName "f" checkResults

        match symbolUse.Symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            let paramTy = mfv.CurriedParameterGroups.[0].[0].Type

            Assert.True(
                paramTy.HasTypeDefinition,
                $"Expected byref parameter type to have a TypeDefinition, got: %A{paramTy}"
            )

            Assert.True(
                paramTy.TypeDefinition.IsByRef,
                $"Expected parameter TypeDefinition.IsByRef = true for byref<int>, got entity: %s{paramTy.TypeDefinition.DisplayName}"
            )
        | symbol -> failwith $"Expected FSharpMemberOrFunctionOrValue but got %A{symbol}"

module OperatorsWithDots =
    // https://github.com/dotnet/fsharp/issues/14057
    [<Fact>]
    let ``Operator containing dot is resolved as single symbol`` () =
        let _, checkResults =
            getParseAndCheckResults
                """
let ( -.- ) x y = x - y
let result = 1 -.- 2
"""

        let symbolUse = findSymbolUseByName "op_MinusDotMinus" checkResults

        match symbolUse.Symbol with
        | :? FSharpMemberOrFunctionOrValue as mfv ->
            Assert.Equal("(-.-)", mfv.DisplayName)

            // Verify the operator is found at definition and usage sites
            let allUses = checkResults.GetUsesOfSymbolInFile(symbolUse.Symbol)
            Assert.True(allUses.Length >= 2, $"Expected at least 2 uses (def + use), got %d{allUses.Length}")
        | symbol -> failwith $"Expected FSharpMemberOrFunctionOrValue but got %A{symbol}"

    [<Fact>]
    let ``Operator with dot has correct symbol range at usage site`` () =
        let _, checkResults =
            getParseAndCheckResults
                """
let ( -.- ) x y = x - y
let result = 1 -.- 2
"""

        let usageSymbols =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Seq.filter (fun su ->
                match su.Symbol with
                | :? FSharpMemberOrFunctionOrValue as mfv ->
                    mfv.LogicalName = "op_MinusDotMinus" && su.Range.StartLine = 3
                | _ -> false)
            |> Seq.toArray

        Assert.True(usageSymbols.Length >= 1, $"Expected usage of -.- on line 3, got %d{usageSymbols.Length}")

        // Verify the range spans the full operator (3 chars: -.-), not just part after '.'
        let range = usageSymbols.[0].Range
        let rangeLength = range.EndColumn - range.StartColumn

        Assert.Equal(3, rangeLength)

module TupleTypeExtensions =
    /// Verifies that GetAllUsesOfAllSymbolsInFile returns only symbols from the original source,
    /// not synthetic AST nodes created for tuple type extensions like 'type ('T1 * 'T2) with ...'.
    [<Fact>]
    let ``Tuple type extension symbols match original source`` () =
        let _, checkResults =
            getParseAndCheckResults
                """
module Test

type ('T1 * 'T2) with
    member this.Swap() = (snd this, fst this)
"""

        let allSymbolUses = checkResults.GetAllUsesOfAllSymbolsInFile() |> Seq.toList

        // Get all symbol ranges - none should have synthetic ranges
        let symbolRanges =
            allSymbolUses
            |> List.map (fun su -> su.Symbol.DisplayName, su.Range)

        // Verify no symbols are reported from synthetic ranges
        for (name, range) in symbolRanges do
            Assert.False(range.IsSynthetic, $"Symbol '{name}' has synthetic range {range}")

    [<Fact>]
    let ``Struct tuple type extension symbols match original source`` () =
        let _, checkResults =
            getParseAndCheckResults
                """
module Test

type struct ('T1 * 'T2) with
    member this.Swap() = struct (snd this, fst this)
"""

        let allSymbolUses = checkResults.GetAllUsesOfAllSymbolsInFile() |> Seq.toList

        // Verify no symbols are reported from synthetic ranges
        for symbolUse in allSymbolUses do
            Assert.False(symbolUse.Range.IsSynthetic, $"Symbol '{symbolUse.Symbol.DisplayName}' has synthetic range {symbolUse.Range}")

    [<Fact>]
    let ``Tuple type extension does not leak tuple type symbol`` () =
        let _, checkResults =
            getParseAndCheckResults
                """
module Test

type ('T1 * 'T2) with
    member this.First = fst this
"""

        let typeSymbolUses =
            checkResults.GetAllUsesOfAllSymbolsInFile()
            |> Seq.filter (fun su -> su.Symbol :? FSharpEntity)
            |> Seq.map (fun su -> su.Symbol.DisplayName, su.Range.StartLine, su.Range.StartColumn)
            |> Seq.toList

        // Verify no synthetic tuple type symbols (containing '*') appear
        let syntheticTupleSymbols =
            typeSymbolUses
            |> List.filter (fun (name, _, _) -> name.Contains("*"))

        Assert.True(List.isEmpty syntheticTupleSymbols, $"Found unexpected synthetic tuple type symbols: {syntheticTupleSymbols}")

    [<Fact>]
    let ``Multiple tuple type extensions symbols are all non-synthetic`` () =
        let _, checkResults =
            getParseAndCheckResults
                """
module Test

type ('T1 * 'T2) with
    member this.Swap() = (snd this, fst this)

type struct ('A * 'B * 'C) with
    member this.First = let (a, _, _) = this in a
"""

        let allSymbolUses = checkResults.GetAllUsesOfAllSymbolsInFile() |> Seq.toList

        // All symbols should come from non-synthetic source locations
        let syntheticSymbols =
            allSymbolUses
            |> List.filter (fun su -> su.Range.IsSynthetic)
            |> List.map (fun su -> su.Symbol.DisplayName)

        Assert.True(List.isEmpty syntheticSymbols, $"Found symbols with synthetic ranges: {syntheticSymbols}")


module NestedCopyAndUpdateSink =

    /// Start columns of every classified use of `name` on `line` (1-based).
    let private useCols name line source =
        getSymbolUsesFromSource source
        |> Seq.filter (fun s -> s.Symbol.DisplayName = name && s.Range.StartLine = line)
        |> Seq.map (fun s -> s.Range.StartColumn)
        |> Seq.sort
        |> List.ofSeq

    /// Start columns of every literal `token` occurrence on `line` (1-based).
    let private tokenCols (token: string) line (source: string) =
        let text = source.Replace("\r\n", "\n").Split('\n').[line - 1]
        let rec go (i: int) acc =
            match text.IndexOf(token, i) with
            | -1 -> List.rev acc
            | j -> go (j + 1) (j :: acc)
        go 0 []

    // Each type qualifier must be classified exactly once, at its own source column.
    let private check name line source =
        Assert.Equal<int list>(tokenCols name line source, useCols name line source)

    [<Fact>]
    let ``Both type qualifiers in nested update are classified`` () =
        check "Person" 5 """
type Info = { X: int; Y: int }
type Person = { Info: Info }
let p = { Info = { X = 1; Y = 2 } }
let p2 = { p with Person.Info.X = 10; Person.Info.Y = 20 }
"""

    [<Fact>]
    let ``Three type qualifiers in nested update all classified`` () =
        check "Person" 5 """
type Info = { X: int; Y: int; Z: int }
type Person = { Info: Info }
let p = { Info = { X = 1; Y = 2; Z = 3 } }
let p2 = { p with Person.Info.X = 10; Person.Info.Y = 20; Person.Info.Z = 30 }
"""

    [<Fact>]
    let ``Single type qualifier in nested update classified once`` () =
        check "Person" 5 """
type Info = { X: int; Y: int }
type Person = { Info: Info }
let p = { Info = { X = 1; Y = 2 } }
let p2 = { p with Person.Info.X = 10 }
"""

    [<Fact>]
    let ``Mixed qualified and unqualified in nested update`` () =
        check "Person" 5 """
type Info = { X: int; Y: int }
type Person = { Name: string; Info: Info }
let p = { Name = "test"; Info = { X = 1; Y = 2 } }
let p2 = { p with Name = "new"; Person.Info.X = 10 }
"""

    [<Fact>]
    let ``Qualifier repeated across sibling fields each classified`` () =
        check "Outer" 6 """
type Inner1 = { A: int; B: int }
type Inner2 = { C: int }
type Outer = { I1: Inner1; I2: Inner2 }
let o = { I1 = { A = 1; B = 2 }; I2 = { C = 3 } }
let o2 = { o with Outer.I1.A = 10; Outer.I1.B = 20; Outer.I2.C = 30 }
"""

module SemanticClassification =
    open FSharp.Compiler.EditorServices

    // https://github.com/dotnet/fsharp/issues/12449
    [<Fact>]
    let ``Issue 12449 - for-to range does not override lexical classification`` () =
        let _, checkResults =
            getParseAndCheckResults """
module SyntaxHighlightingBug =
    let list1 = [ for x in [0;1] do yield x ]
    let list2 = [ for x = 0 to 1 do yield x ]
    let list3 = [ for x = 0 to 1 do yield x.ToString() ]
    let list4 =
        [ for x = 0 to 1 do // comment
            let x = x // comment
            yield x // comment
        ]
    let list5 =
        [ for x = 0 to 1 do // comment
            let x = x.ToString() // comment
            yield x // comment
        ]
"""

        checkResults.GetSemanticClassification(None, RelatedSymbolUseKind.AllInCode)
        |> Array.filter (fun item -> item.Type = SemanticClassificationType.Operator)
        |> shouldBeEmpty

module RecordSpreads =
    open FSharp.Compiler.EditorServices

    [<Fact>]
    let ``spread - spread operator is not classified as a record field`` () =
        let _, checkResults =
            getParseAndCheckResultsPreview """
type R1 = { A : int; B : int }
type R2 = { ...R1; C : int }
"""
        let items = checkResults.GetSemanticClassification(None, RelatedSymbolUseKind.AllInCode)
        let badItems =
            items
            |> Array.filter (fun i ->
                i.Type = SemanticClassificationType.RecordField
                && i.Range.StartLine = 3
                && i.Range.StartColumn < 15
                && i.Range.EndColumn > 12)
        if badItems.Length > 0 then
            failwith $"Expected the '...' spread operator to NOT be classified as RecordField, but found: %A{badItems |> Array.map (fun i -> getRangeCoords i.Range)}"

    [<Fact>]
    let ``spread - GetSymbolUseAtLocation range excludes leading spread operator`` () =
        let _, checkResults =
            getParseAndCheckResultsPreview """
type R1 = { A : int; B : int }
let r1 = { A = 1; B = 2 }
let r2 = { ...r1; C = 3 }
"""
        let line4 = "let r2 = { ...r1; C = 3 }"
        match checkResults.GetSymbolUseAtLocation(4, 16, line4, [ "r1" ]) with
        | None -> failwith "Expected to resolve symbol 'r1' inside the spread '...r1'."
        | Some su ->
            let spreadUse =
                checkResults.GetUsesOfSymbolInFile(su.Symbol)
                |> Array.find (fun u -> not u.IsFromDefinition)
            if getRangeCoords su.Range <> getRangeCoords spreadUse.Range then
                failwith $"GetSymbolUseAtLocation range %A{getRangeCoords su.Range} should match GetUsesOfSymbolInFile range %A{getRangeCoords spreadUse.Range} (no leading '...')."

    [<Fact>]
    let ``spread - GetSymbolUseAtLocation range excludes leading spread operator, anonymous`` () =
        let _, checkResults =
            getParseAndCheckResultsPreview """
type R1 = { A : int; B : int }
let r1 = { A = 1; B = 2 }
let r2 = {| ...r1; C = 3 |}
"""
        let line4 = "let r2 = {| ...r1; C = 3 |}"
        match checkResults.GetSymbolUseAtLocation(4, 17, line4, [ "r1" ]) with
        | None -> failwith "Expected to resolve symbol 'r1' inside the spread '...r1'."
        | Some su ->
            let spreadUse =
                checkResults.GetUsesOfSymbolInFile(su.Symbol)
                |> Array.find (fun u -> not u.IsFromDefinition)
            if getRangeCoords su.Range <> getRangeCoords spreadUse.Range then
                failwith $"GetSymbolUseAtLocation range %A{getRangeCoords su.Range} should match GetUsesOfSymbolInFile range %A{getRangeCoords spreadUse.Range} (no leading '...')."

module FileSignature =
    open FSharp.Compiler.NameResolution

    // Copies of definitions keep the name and range, only the stamp tells them apart
    let private stampOf (symbol: FSharpSymbol) =
        match symbol.Item with
        | Item.Value vref -> vref.Stamp
        | Item.UnqualifiedType [ tcref ]
        | Item.ModuleOrNamespaces [ tcref ] -> tcref.Stamp
        | item -> failwith $"Unexpected item %A{item}"

    let private projectFile (fileName: string) files =
        let options = createProjectOptionsFromNamedSources files []
        options, options.SourceFiles |> Array.find (fun path -> path.EndsWith fileName)

    let private check fileName files =
        let options, filePath = projectFile fileName files
        let _, checkResults = parseAndCheckFile filePath (System.IO.File.ReadAllText filePath) options
        checkResults

    let private names (symbols: seq<#FSharpSymbol>) =
        symbols |> Seq.map (fun symbol -> symbol.DisplayName) |> List.ofSeq |> List.sort

    let private find name (symbols: seq<#FSharpSymbol>) =
        symbols |> Seq.find (fun symbol -> symbol.DisplayName = name)

    let private members (entity: FSharpEntity) =
        Seq.append (Seq.cast<FSharpSymbol> entity.NestedEntities) (Seq.cast entity.MembersFunctionsAndValues)

    let private shouldMatchDefinitions (checkResults: FSharpCheckFileResults) (entity: FSharpEntity) =
        for symbol in members entity do
            let definition =
                checkResults |> findSymbolUse (fun u -> u.IsFromDefinition && u.Symbol.DisplayName = symbol.DisplayName)

            stampOf symbol |> shouldEqual (stampOf definition.Symbol)

    let private fsi = """
module Test

type Visible = class end

val f: int -> int
"""

    let private fs = """
module Test

type Visible = class end

type Hidden = class end

let g (x: int) = x + 1

let f x = g x
"""

    [<Fact>]
    let ``FileSignature contains the declarations of the checked file only`` () =
        let firstSource = """
module First

let x = 1
"""
        let secondSource = """
module Second

type U = class end

let y = First.x
"""
        let checkResults = check "Second.fs" [ "First.fs", firstSource; "Second.fs", secondSource ]

        names checkResults.PartialAssemblySignature.Entities |> shouldEqual [ "First"; "Second" ]
        names checkResults.FileSignature.Entities |> shouldEqual [ "Second" ]

        let second = checkResults.FileSignature.FindEntityByPath [ "Second" ] |> Option.get
        names (members second) |> shouldEqual [ "U"; "y" ]
        shouldMatchDefinitions checkResults second

        // The partial assembly signature is built from a copy
        let secondCopy = checkResults.PartialAssemblySignature.FindEntityByPath [ "Second" ] |> Option.get
        Assert.NotEqual(stampOf (find "y" (members secondCopy)), stampOf (find "y" (members second)))

    [<Fact>]
    let ``FileSignature of an implementation file hidden by a signature file`` () =
        let checkResults = check "Test.fs" [ "Test.fsi", fsi; "Test.fs", fs ]

        let visible = checkResults.PartialAssemblySignature.FindEntityByPath [ "Test" ] |> Option.get
        names (members visible) |> shouldEqual [ "Visible"; "f" ]

        let test = checkResults.FileSignature.FindEntityByPath [ "Test" ] |> Option.get
        names (members test) |> shouldEqual [ "Hidden"; "Visible"; "f"; "g" ]
        shouldMatchDefinitions checkResults test
        Assert.NotEqual(stampOf (find "f" (members visible)), stampOf (find "f" (members test)))

    [<Fact>]
    let ``FileSignature of a signature file`` () =
        let checkResults = check "Test.fsi" [ "Test.fsi", fsi; "Test.fs", fs ]

        let test = checkResults.FileSignature.FindEntityByPath [ "Test" ] |> Option.get
        names (members test) |> shouldEqual [ "Visible"; "f" ]
        shouldMatchDefinitions checkResults test

    [<Fact>]
    let ``FileSignature of a background check with the incremental builder`` () =
        let checker = FSharpChecker.Create(useTransparentCompiler = false)
        let options, filePath = projectFile "Test.fs" [ "Test.fsi", fsi; "Test.fs", fs ]
        let _, checkResults = checker.GetBackgroundCheckResultsForFileInProject(filePath, options) |> Async.RunSynchronouslyImmediate

        let test = checkResults.FileSignature.FindEntityByPath [ "Test" ] |> Option.get
        names (members test) |> shouldEqual [ "Hidden"; "Visible"; "f"; "g" ]
        shouldMatchDefinitions checkResults test

    [<Fact>]
    let ``Entities in FileSignature are declared in its entities`` () =
        let fsi = """
module Test

val visible: int
"""
        let fs = """
module Test

let visible = 1

module Hidden =
    type Secret = class end
"""
        for files in [ [ "Test.fs", fs ]; [ "Test.fsi", fsi; "Test.fs", fs ] ] do
            let checkResults = check "Test.fs" files
            let test = checkResults.FileSignature.FindEntityByPath [ "Test" ] |> Option.get
            let hidden = test.NestedEntities |> Seq.exactlyOne
            let secret = hidden.NestedEntities |> Seq.exactlyOne
            stampOf (Option.get hidden.DeclaringEntity) |> shouldEqual (stampOf test)
            stampOf (Option.get secret.DeclaringEntity) |> shouldEqual (stampOf hidden)
