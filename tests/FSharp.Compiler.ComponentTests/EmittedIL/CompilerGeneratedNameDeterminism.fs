namespace EmittedIL

open System
open System.IO
open System.Reflection
open System.Reflection.Metadata
open System.Reflection.PortableExecutable
open Xunit

open FSharp.Test.Compiler

module CompilerGeneratedNameDeterminismTests =

    let private source =
        """
module GeneratedNameDeterminismSample

open System.Threading.Tasks

let makeAdder x =
    let inner y = x + y
    inner

let asyncValue () =
    async {
        let! value = async { return 1 }
        return value + 1
    }

let taskValue () =
    task {
        let! value = Task.FromResult 1
        return value + 1
    }

type Builder() =
    member _.Bind(x, f) = f x
    member _.Return(x) = x

let builder = Builder()

let computed value =
    builder {
        let! x = value
        return x + 1
    }
"""

    let private getOutputPath = function
        | CompilationResult.Success success ->
            match success.OutputPath with
            | Some path -> path
            | None -> failwith "Compilation did not produce an output path."
        | CompilationResult.Failure failure ->
            failwithf "Compilation was expected to succeed, but failed with: %A" failure.Diagnostics

    let private compileLibraryWith options outputDirectory cUnit =
        cUnit
        |> withOutputDirectory (Some(DirectoryInfo outputDirectory))
        |> withOptions options
        |> asLibrary
        |> compile
        |> shouldSucceed
        |> getOutputPath

    let private compileLibrary outputDirectory =
        FSharp source |> compileLibraryWith [ "--debug:portable"; "--deterministic"; "--optimize-" ] outputDirectory

    let private withTempRoot f =
        let tempRoot =
            Path.Combine(Path.GetTempPath(), "fsharp-generated-name-determinism-" + Guid.NewGuid().ToString("N"))

        try
            f tempRoot
        finally
            if Directory.Exists tempRoot then
                Directory.Delete(tempRoot, true)

    let private optimizationData (assemblyBytes: byte[]) =
        use peReader = new PEReader(new MemoryStream(assemblyBytes))
        let reader = peReader.GetMetadataReader()

        let resource =
            reader.ManifestResources
            |> Seq.map reader.GetManifestResource
            |> Seq.find (fun r -> (reader.GetString r.Name).StartsWith("FSharpOptimizationCompressedData", StringComparison.Ordinal))

        let resources =
            peReader.GetSectionData(peReader.PEHeaders.CorHeader.ResourcesDirectory.RelativeVirtualAddress)

        let mutable blob = resources.GetReader(int resource.Offset, resources.Length - int resource.Offset)
        blob.ReadBytes(blob.ReadInt32())

    let private typeName (reader: MetadataReader) (handle: TypeDefinitionHandle) =
        let rec buildName (handle: TypeDefinitionHandle) =
            let typeDef = reader.GetTypeDefinition handle
            let name = reader.GetString typeDef.Name

            let visibility = typeDef.Attributes &&& TypeAttributes.VisibilityMask

            let isNested =
                match visibility with
                | TypeAttributes.NestedPublic
                | TypeAttributes.NestedPrivate
                | TypeAttributes.NestedFamily
                | TypeAttributes.NestedAssembly
                | TypeAttributes.NestedFamORAssem
                | TypeAttributes.NestedFamANDAssem -> true
                | _ -> false

            if isNested then
                let declaringTypeHandle = typeDef.GetDeclaringType()
                $"{buildName declaringTypeHandle}+{name}"
            else
                let namespaceName =
                    if typeDef.Namespace.IsNil then
                        ""
                    else
                        reader.GetString typeDef.Namespace

                if String.IsNullOrEmpty namespaceName then
                    name
                else
                    $"{namespaceName}.{name}"

        buildName handle

    let private emittedGeneratedNames assemblyPath =
        use stream = File.OpenRead assemblyPath
        use peReader = new PEReader(stream)
        let reader = peReader.GetMetadataReader()

        let names =
            [ for typeHandle in reader.TypeDefinitions do
                  yield typeName reader typeHandle

                  let typeDef = reader.GetTypeDefinition typeHandle

                  for methodHandle in typeDef.GetMethods() do
                      let methodDef = reader.GetMethodDefinition methodHandle
                      yield reader.GetString methodDef.Name ]

        names
        |> List.filter (fun name -> name.IndexOf('@') >= 0)
        |> List.sort

    [<Fact>]
    let ``normal compilation emits identical generated names across two compiles`` () =
        withTempRoot (fun tempRoot ->
            let firstOutput = Path.Combine(tempRoot, "first")
            let secondOutput = Path.Combine(tempRoot, "second")

            let firstNames = compileLibrary firstOutput |> emittedGeneratedNames
            let secondNames = compileLibrary secondOutput |> emittedGeneratedNames

            Assert.True(not firstNames.IsEmpty, "Expected at least one compiler-generated name in emitted metadata.")
            Assert.DoesNotContain(firstNames, fun name -> name.Contains("@hotreload"))
            Assert.Equal<string list>(firstNames, secondNames))

    // https://github.com/dotnet/fsharp/issues/21137
    [<Theory>]
    [<InlineData("let (|Even|Odd|) n = if n % 2 = 0 then Even else Odd", "match n with Even -> 0 | Odd -> 1", "")>]
    [<InlineData("let (|Even|Odd|) n = if n % 2 = 0 then Even else Odd", "match n with Even -> 0 | Odd -> 1", "--parallelcompilation-")>]
    [<InlineData("let (|Even|Odd|) n = if n % 2 = 0 then Even else Odd", "match n with Even -> 0 | Odd -> 1", "--parallelcompilation- --test:GraphBasedChecking")>]
    [<InlineData("let (|DivBy|_|) d n = if n % d = 0 then Some () else None", "match n with DivBy 3 -> 3 | _ -> 0", "")>]
    let ``Issue 21137 - active pattern result names are identical across two optimized compiles`` (patterns: string, body: string, options: string) =
        let files =
            [ for i in 1..16 -> FsSourceWithFileName $"M{i}.fs" $"module M{i}\n\n{patterns}\n\nlet describe n = {body}\n" ]

        let cUnit =
            FSharp "module Root"
            |> withName "ActivePatternDeterminism"
            |> withAdditionalSourceFiles files

        let options =
            [ "--optimize+"; "--deterministic"; "--debug-"; "--nowarn:75"; yield! options.Split([| ' ' |], StringSplitOptions.RemoveEmptyEntries) ]

        withTempRoot (fun tempRoot ->
            let compileOnce () = compileLibraryWith options tempRoot cUnit |> File.ReadAllBytes
            let first = compileOnce ()
            let second = compileOnce ()

            Assert.True((optimizationData first = optimizationData second), "Optimization data differs between compiles.")
            Assert.True((first = second), "Assembly bytes differ between compiles."))

    [<Fact>]
    let ``Issue 21137 - active pattern results stay distinct and visible in quotations`` () =
        FSharp
            """
module Program

open System.Text.RegularExpressions
open Microsoft.FSharp.Quotations.Patterns

let (|Twice|) x = x * 2
let (Twice a) = 3
let (Twice b) = 4

let (|Even|Odd|) n = if n % 2 = 0 then Even else Odd

let classify x y =
    match x, y with
    | Even, Even when x > y -> 1
    | Even, Odd -> 2
    | Odd, _ -> 3
    | _ -> 4

let quotedName q =
    match q with
    | Let(_, _, Let(v, _, _)) -> v.Name
    | e -> failwithf "unexpected quotation %A" e

let quotedNames =
    [ quotedName <@ match 3 with Even -> 1 | Odd -> 2 @>
      quotedName <@ match 4 with Even -> 3 | Odd -> 4 @> ]

[<EntryPoint>]
let main _ =
    if (a, b) <> (6, 8) then failwithf "module bindings: %d %d" a b
    if [ classify 4 2; classify 2 4; classify 2 3; classify 3 0 ] <> [ 1; 4; 2; 3 ] then failwith "classify"
    for name in quotedNames do
        if not (Regex.IsMatch(name, "^activePatternResult\\d+$")) then failwithf "quoted name %s" name
    if List.distinct quotedNames <> quotedNames then failwithf "quoted names not distinct %A" quotedNames
    0
"""
        |> compileExeAndRun
        |> shouldSucceed

    [<Fact>]
    let ``Issue 21137 - active pattern matches inlined from two files of a referenced assembly`` () =
        let library =
            FSharp "module Root"
            |> withName "ActivePatternInlineLibrary"
            |> withAdditionalSourceFiles
                [ FsSourceWithFileName "M1.fs" "module M1\n\nlet (|Even|Odd|) n = if n % 2 = 0 then Even else Odd\n\nlet inline describe n = match n with Even -> 0 | Odd -> 1\n"
                  FsSourceWithFileName "M2.fs" "module M2\n\nlet (|DivBy|_|) d n = if n % d = 0 then Some () else None\n\nlet inline describe n = match n with DivBy 3 -> 3 | _ -> 0\n" ]
            |> withOptions [ "--optimize+"; "--nowarn:75" ]
            |> asLibrary

        FSharp
            """
module Program

let combine n = M1.describe n * 10 + M2.describe n

[<EntryPoint>]
let main _ =
    let results = [ combine 3; combine 4; combine 6; combine 7 ]
    if results <> [ 13; 0; 3; 10 ] then failwithf "combine: %A" results
    0
"""
        |> withReferences [ library ]
        |> withOptions [ "--optimize+" ]
        |> compileExeAndRun
        |> shouldSucceed
