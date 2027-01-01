// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module Analyzers.ProjectFactsTests

open System
open Xunit
open FSharp.Test
open FSharp.Test.Compiler

let private facts =
    lazy (compileAnalyzerModule "ProjectFactsAnalyzer" """
[<AnalyzerExport>]
let register () = analyzer [ rule "FACT0001" {
    onProject (fun (c: Context<IFSharpProject>) ->
        let entry =
            match c.Node.EntryPoint with
            | None -> "none"
            | Some entry when entry.IsImplicit -> $"implicit:{entry.Symbol.IsNone}"
            | Some entry -> entry.Symbol.Value.CompiledName
        c.Report $"{c.Project.OutputKind}/{c.Node.OutputKind}/{entry}")
} ]
""")

let private check (analyzer: string) (source: string) (flags: string list) =
    let (diagnostics, _, _), _ =
        CompilerAssert.CompileRaw(
            Compilation.Create(source, Library, outputDirectory = TestFramework.createTemporaryDirectory(),
                               options = [| yield "--analyzer:" + analyzer; yield! flags |]), true)
    [ for diagnostic in diagnostics do
          if diagnostic.ErrorNumberPrefix <> "FS" then diagnostic.Message ]

[<Theory>]
[<InlineData("library", false, "Library/Library/none")>]
[<InlineData("module", false, "Module/Module/none")>]
[<InlineData("exe", false, "Exe/Exe/implicit:True")>]
[<InlineData("winexe", false, "WinExe/WinExe/implicit:True")>]
[<InlineData("exe", true, "Exe/Exe/main")>]
[<InlineData("winexe", true, "WinExe/WinExe/main")>]
let ``Project output kind and entry point are compiler facts`` target explicitEntry expected =
    let source = if explicitEntry then "module M\n[<EntryPoint>]\nlet main (_: string[]) = 0" else "module M\nlet value = 1"
    Assert.Equal<string list>([expected], check facts.Value source ["--target:" + target])

let private identities =
    lazy (compileAnalyzerModule "TypeIdentityAnalyzer" """
[<AnalyzerExport>]
let register () = analyzer [ rule "TYPE0001" {
    onProject (fun (c: Context<IFSharpProject>) ->
        let value = c.Node.Assembly.Entities.Head.MembersFunctionsAndValues |> List.find (fun value -> value.CompiledName = "value")
        let t = value.TryFullType.Value
        let name = Types.fullName t |> Option.defaultValue "none"
        c.Report $"{name}/{Types.specialType t}")
} ]
""")

[<Theory>]
[<InlineData("string", "System.String/System_String")>]
[<InlineData("Alias", "System.String/System_String")>]
[<InlineData("int", "System.Int32/System_Int32")>]
[<InlineData("char", "System.Char/System_Char")>]
[<InlineData("bool", "System.Boolean/System_Boolean")>]
[<InlineData("System.IDisposable", "System.IDisposable/System_IDisposable")>]
[<InlineData("System.Collections.IEnumerable", "System.Collections.IEnumerable/System_Collections_IEnumerable")>]
[<InlineData("int list", "Microsoft.FSharp.Collections.FSharpList`1/None")>]
[<InlineData("seq<int>", "System.Collections.Generic.IEnumerable`1/None")>]
[<InlineData("int -> string", "none/None")>]
[<InlineData("int * string", "none/None")>]
[<InlineData("int[]", "none/None")>]
let ``Type identity unwraps abbreviations without confusing constructed or structural types`` typeName expected =
    let source = $"module M\ntype Alias = string\nlet value : {typeName} = Unchecked.defaultof<{typeName}>"
    Assert.Equal<string list>([expected], check identities.Value source [])

[<Fact>]
let ``A same-named user type is not a special runtime type`` () =
    let source = "module M\ntype String() = class end\nlet value : String = Unchecked.defaultof<String>"
    Assert.Equal<string list>(["M+String/None"], check identities.Value source [])

let private lookup =
    lazy (compileAnalyzerModule "MetadataLookupAnalyzer" """
[<AnalyzerExport>]
let register () = analyzer [ rule "LOOK0001" {
    onProject (fun (c: Context<IFSharpProject>) ->
        for name in ["System.String"; "System.Collections.Generic.List`1"; "System.Environment+SpecialFolder"; "System.Environment.SpecialFolder"; "system.String"; "N.Duplicate"; "N.Own"; "Missing"] do
            let first = c.Node.GetTypeByMetadataName name
            let second = c.Node.GetTypeByMetadataName name
            let result =
                match first, second with
                | Some a, Some b when obj.ReferenceEquals(a,b) -> a.Assembly.SimpleName
                | None, None -> "none"
                | _ -> "not cached"
            c.Report $"{name}:{result}")
} ]
""")

[<Fact>]
let ``Metadata lookup handles BCL nested generic missing ambiguous and own types`` () =
    let references =
        [ for name in ["ReferenceOne"; "ReferenceTwo"] ->
            "-r:" + compileLibrary name [] "namespace N\ntype Duplicate() = class end" ]
    let actual = check lookup.Value "namespace N\ntype Own() = class end" references
    Assert.Equal(8, actual.Length)
    Assert.All(actual |> List.take 3, fun finding -> Assert.DoesNotContain(":none", finding); Assert.DoesNotContain("not cached", finding))
    Assert.Contains("system.String:none", actual)
    Assert.Contains("System.Environment.SpecialFolder:none", actual)
    Assert.Contains("N.Duplicate:none", actual)
    Assert.Contains("Missing:none", actual)
    Assert.Contains(actual, fun finding -> finding.StartsWith("N.Own:", StringComparison.Ordinal) && not (finding.EndsWith(":none", StringComparison.Ordinal)))
    let own = check lookup.Value "namespace N\ntype Own() = class end\ntype Duplicate() = class end" references
    Assert.DoesNotContain("N.Duplicate:none", own)
