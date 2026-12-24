// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module HotReload.MethodBodyDeltaTests

open System
open System.Buffers.Binary
open System.Collections.Immutable
open System.IO
open System.Reflection
open System.Reflection.Metadata
open System.Reflection.Metadata.Ecma335
open System.Reflection.PortableExecutable
open Xunit

open FSharp.Compiler
open FSharp.Compiler.AbstractIL.BinaryConstants
open FSharp.Compiler.EditAndContinue
open FSharp.Compiler.IlxDeltaEmitter
open FSharp.Test
open FSharp.Test.Compiler

type private Image = { Assembly: byte[]; Pdb: byte[] }

let private compileImage (assemblyName: string) (source: string) =
    let output =
        FSharp source
        |> withName assemblyName
        |> asLibrary
        |> withPortablePdb
        |> withNoOptimize
        |> withOutputDirectory (Some(TestFramework.createTemporaryDirectory ()))
        |> compile
        |> shouldSucceed

    let assemblyPath = Option.get output.OutputPath

    {
        Assembly = File.ReadAllBytes assemblyPath
        Pdb = File.ReadAllBytes(Path.ChangeExtension(assemblyPath, ".pdb"))
    }

let private baselineOf (image: Image) =
    HotReloadBaseline.readFromAssemblyAndPdbBytes image.Assembly (Some image.Pdb)

let private withImageReader (assembly: byte[]) (read: MetadataReader -> 'T) =
    use pe = new PEReader(ImmutableArray.Create<byte>(assembly))
    read (pe.GetMetadataReader())

let private findMethod (reader: MetadataReader) (name: string) =
    reader.MethodDefinitions
    |> Seq.filter (fun handle -> reader.GetString(reader.GetMethodDefinition(handle).Name) = name)
    |> Seq.exactlyOne

let private methodKey (image: Image) (name: string) =
    withImageReader image.Assembly (fun reader -> HotReloadMetadataIdentity.methodDefinitionKey reader (findMethod reader name))

let private baselineToken (baseline: HotReloadBaseline.FSharpEmitBaseline) image name =
    baseline.Definitions.Methods[methodKey image name]

let private emitWith pdb (baseline: HotReloadBaseline.FSharpEmitBaseline) (image: Image) (methods: string list) =
    emitMethodBodyDelta
        {
            Baseline = baseline
            UpdatedMethods = methods |> List.map (methodKey image)
            Image = image.Assembly
            Pdb = pdb
            ProvenClosureClasses = Map.empty
        }

let private emit baseline (image: Image) methods = emitWith (Some image.Pdb) baseline image methods

let private emitted baseline image methods =
    match emit baseline image methods with
    | Ok(ValueSome delta) -> delta
    | Ok ValueNone -> failwith "The request produced no delta."
    | Result.Error(refusal: BodyEditRefusal) -> failwith refusal.Message

let private refused baseline image methods =
    match emit baseline image methods with
    | Result.Error refusal -> refusal
    | Ok _ -> failwith "The emitter accepted an edit that it must refuse."

let private loggedRows (table: TableName) (delta: IlxDelta) =
    delta.EncLog
    |> Array.choose (fun (logged, row, _) -> if logged = table then Some row else None)
    |> Array.toList

let private withDeltaReader (metadata: byte[]) (read: MetadataReader -> 'T) =
    use provider =
        MetadataReaderProvider.FromMetadataImage(ImmutableArray.Create<byte>(metadata))

    read (provider.GetMetadataReader())

type private DeltaBody =
    {
        Rva: int
        LocalSignatureToken: int
        Code: byte[]
    }

/// The method bodies of the delta, in the row order of its MethodDef table.
let private deltaBodies (delta: IlxDelta) =
    withDeltaReader delta.Metadata (fun reader ->
        [
            for handle in reader.MethodDefinitions do
                let rva = reader.GetMethodDefinition(handle).RelativeVirtualAddress
                let header = delta.IL[rva]

                if header &&& 3uy = 2uy then
                    {
                        Rva = rva
                        LocalSignatureToken = 0
                        Code = delta.IL[rva + 1 .. rva + int (header >>> 2)]
                    }
                else
                    let codeSize = BinaryPrimitives.ReadInt32LittleEndian(ReadOnlySpan(delta.IL, rva + 4, 4))

                    {
                        Rva = rva
                        LocalSignatureToken = BinaryPrimitives.ReadInt32LittleEndian(ReadOnlySpan(delta.IL, rva + 8, 4))
                        Code = delta.IL[rva + 12 .. rva + 11 + codeSize]
                    }
        ])

let private hasInstruction (opCode: byte) (token: int) (code: byte[]) =
    let instruction = Array.append [| opCode |] (BitConverter.GetBytes token)
    code |> Array.windowed instruction.Length |> Array.contains instruction

let private callOperands (code: byte[]) =
    code
    |> Array.windowed 5
    |> Array.filter (fun window -> window[0] = 0x28uy && window[4] = 0x0Auy)
    |> Array.map (fun window -> BitConverter.ToInt32(window, 1))
    |> Array.distinct
    |> Array.toList

let private memberReferenceToken (image: Image) (name: string) =
    withImageReader image.Assembly (fun reader ->
        reader.MemberReferences
        |> Seq.filter (fun handle -> reader.GetString(reader.GetMemberReference(handle).Name) = name)
        |> Seq.map (fun handle -> MetadataTokens.GetToken(MemberReferenceHandle.op_Implicit handle: EntityHandle))
        |> Seq.exactlyOne)

#if NETCOREAPP
let private requireRuntimeUpdates () =
    Assert.SkipUnless(MetadataUpdater.IsSupported, "Set DOTNET_MODIFIABLE_ASSEMBLIES=debug to enable runtime updates.")

let private invoke (assembly: Assembly) (name: string) =
    assembly.GetType("Sample").GetMethod(name).Invoke(null, [||])

let private apply (assembly: Assembly) (delta: IlxDelta) =
    MetadataUpdater.ApplyUpdate(assembly, ReadOnlySpan delta.Metadata, ReadOnlySpan delta.IL, ReadOnlySpan(Option.defaultValue [||] delta.Pdb))
#endif

let private concatSource (value: int) =
    $"""
module Sample

let getValue () =
    let prefix = "v"
    System.String.Concat(prefix, "%d{value}")
"""

let private maxSource (body: string) =
    $"""
module Sample

let getValue () = {body}
"""

#if NETCOREAPP
[<FactForNETCOREAPP>]
let ``A body edit applies through the runtime for two generations`` () =
    requireRuntimeUpdates ()
    let original = compileImage "BodyEditRuntime" (concatSource 42)

    let first =
        emitted (baselineOf original) (compileImage "BodyEditRuntime" (concatSource 43)) [ "getValue" ]

    let second =
        emitted first.NextBaseline (compileImage "BodyEditRuntime" (concatSource 44)) [ "getValue" ]

    let assembly = Assembly.Load original.Assembly
    Assert.Equal(box "v42", invoke assembly "getValue")
    apply assembly first
    Assert.Equal(box "v43", invoke assembly "getValue")
    apply assembly second
    Assert.Equal(box "v44", invoke assembly "getValue")
#endif

[<Fact>]
let ``The PDB delta preserves local scopes and imports for the updated method`` () =
    let source value = (concatSource value).Replace("module Sample", "module Sample\nopen System\nlet other () = 0")
    let original = compileImage "BodyEditScopes" (source 42)
    let updated = compileImage "BodyEditScopes" (source 43)
    let baseline = baselineOf original
    let delta = emitted baseline updated [ "getValue" ]
    let methodRow = baselineToken baseline original "getValue" &&& 0xFFFFFF
    let methodHandle = MetadataTokens.MethodDefinitionHandle methodRow

    let scopes (reader: MetadataReader) =
        [
            for handle in reader.GetLocalScopes methodHandle do
                let scope = reader.GetLocalScope handle
                let variables =
                    [
                        for variableHandle in scope.GetLocalVariables() do
                            let variable = reader.GetLocalVariable variableHandle
                            reader.GetString variable.Name, variable.Index, variable.Attributes
                    ]

                let imports = reader.GetImportScope scope.ImportScope
                let targets =
                    [
                        for import in imports.GetImports() do
                            match import.Kind with
                            | ImportDefinitionKind.ImportNamespace -> yield System.Text.Encoding.UTF8.GetString(reader.GetBlobBytes import.TargetNamespace)
                            | ImportDefinitionKind.ImportType -> yield string (MetadataTokens.GetToken import.TargetType)
                            | kind -> failwith $"Unexpected import {kind}"
                    ]

                scope.StartOffset, scope.Length, variables, targets
        ]

    use fresh = MetadataReaderProvider.FromPortablePdbImage(ImmutableArray.Create<byte>(updated.Pdb))
    use provider = MetadataReaderProvider.FromPortablePdbImage(ImmutableArray.Create<byte>(Option.get delta.Pdb))
    let reader = provider.GetMetadataReader()
    let expected = scopes (fresh.GetMetadataReader())
    Assert.NotEmpty expected
    Assert.True(methodRow > 1)
    Assert.True((expected = scopes reader))
    Assert.Equal<int list>([ 0x31000000 ||| methodRow ], reader.GetEditAndContinueMapEntries() |> Seq.map MetadataTokens.GetToken |> Seq.toList)

[<Fact>]
let ``A body edit keeps the method token and chains rows and generations`` () =
    let original = compileImage "BodyEditLayout" (concatSource 42)
    let baseline = baselineOf original
    let firstImage = compileImage "BodyEditLayout" (concatSource 43)
    let first = emitted baseline firstImage [ "getValue" ]
    let second = emitted first.NextBaseline (compileImage "BodyEditLayout" (concatSource 44)) [ "getValue" ]
    let methodToken = baselineToken baseline original "getValue"

    for delta in [ first; second ] do
        Assert.Equal<int list>([ methodToken ], delta.UpdatedMethodTokens)
        Assert.Equal<int list>([ baseline.Definitions.Types["Sample"] ], delta.UpdatedTypeTokens)
        Assert.Equal<EditAndContinueCapability list>([ EditAndContinueCapability.Baseline ], delta.RequiredCapabilities)
        Assert.Empty(loggedRows TableNames.MemberRef delta)
        Assert.Empty(loggedRows TableNames.TypeRef delta)
        Assert.Empty(loggedRows TableNames.AssemblyRef delta)

        let body = Assert.Single(deltaBodies delta)
        Assert.True(hasInstruction 0x28uy (memberReferenceToken original "Concat") body.Code)

    Assert.Equal(Guid.Empty, first.BaseGenerationId)
    Assert.Equal(first.GenerationId, second.BaseGenerationId)

    // The locals did not change, but each generation appends a StandAloneSig row with the same blob.
    let localSignatureRows = baseline.Metadata.TableRowCounts[TableNames.StandAloneSig.Index]
    Assert.Equal<int list>([ localSignatureRows + 1 ], loggedRows TableNames.StandAloneSig first)
    Assert.Equal<int list>([ localSignatureRows + 2 ], loggedRows TableNames.StandAloneSig second)
    Assert.Equal(0x11000000 ||| (localSignatureRows + 1), (Assert.Single(deltaBodies first)).LocalSignatureToken)

    let originalBlob, originalModuleName =
        withImageReader original.Assembly (fun reader ->
            let signature =
                reader.GetStandaloneSignature(MetadataTokens.StandaloneSignatureHandle localSignatureRows).Signature

            reader.GetBlobBytes signature, MetadataTokens.GetHeapOffset(reader.GetModuleDefinition().Name))

    // Delta heap handles continue the offsets of the heaps they extend.
    withDeltaReader first.Metadata (fun reader ->
        let signature =
            reader.GetStandaloneSignature(MetadataTokens.StandaloneSignatureHandle 1).Signature

        let localSignature =
            MetadataTokens.BlobHandle(MetadataTokens.GetHeapOffset signature - baseline.Metadata.HeapSizes.BlobHeapSize)

        Assert.Equal<byte list>(List.ofArray originalBlob, List.ofArray (reader.GetBlobBytes localSignature))
        let moduleDef = reader.GetModuleDefinition()
        Assert.Equal(originalModuleName, MetadataTokens.GetHeapOffset moduleDef.Name)
        Assert.Equal(baseline.ModuleId, reader.GetGuid moduleDef.Mvid)
        Assert.Equal(first.GenerationId, reader.GetGuid moduleDef.GenerationId)
        Assert.Equal(0, reader.GetTableRowCount TableIndex.Param))

    Assert.Equal<int list>([ 4 ], deltaBodies first |> List.map _.Rva)
    Assert.Equal<byte list>([ 0uy; 0uy; 0uy; 0uy ], List.ofArray first.IL[0..3])

    let (_, literalToken, _) =
        first.UserStringUpdates |> List.find (fun (_, _, literal) -> literal = "43")

    Assert.Equal<string list>([ "v"; "43" ], first.UserStringUpdates |> List.map (fun (_, _, literal) -> literal))
    Assert.True(hasInstruction 0x72uy literalToken (Assert.Single(deltaBodies first)).Code)

#if NETCOREAPP
[<FactForNETCOREAPP>]
let ``A body edit appends a new member reference once and reuses it in the next generation`` () =
    requireRuntimeUpdates ()
    let original = compileImage "BodyEditReferences" (maxSource "0")
    let baseline = baselineOf original

    let first =
        emitted baseline (compileImage "BodyEditReferences" (maxSource "System.Math.Max(System.Math.Max(1, 2), 3)")) [ "getValue" ]

    let second =
        emitted first.NextBaseline (compileImage "BodyEditReferences" (maxSource "System.Math.Max(System.Math.Max(1, 2), 4)")) [ "getValue" ]

    let rowCount (table: TableName) =
        baseline.Metadata.TableRowCounts[table.Index]

    Assert.Equal<int list>([ rowCount TableNames.TypeRef + 1 ], loggedRows TableNames.TypeRef first)
    Assert.Equal<int list>([ rowCount TableNames.MemberRef + 1 ], loggedRows TableNames.MemberRef first)
    Assert.Empty(loggedRows TableNames.AssemblyRef first)
    Assert.Empty(loggedRows TableNames.TypeRef second)
    Assert.Empty(loggedRows TableNames.MemberRef second)

    let maxToken = 0x0A000000 ||| (rowCount TableNames.MemberRef + 1)
    Assert.Equal<int list>([ maxToken ], callOperands (Assert.Single(deltaBodies first)).Code)
    Assert.Equal<int list>([ maxToken ], callOperands (Assert.Single(deltaBodies second)).Code)

    let assembly = Assembly.Load original.Assembly
    Assert.Equal(box 0, invoke assembly "getValue")
    apply assembly first
    Assert.Equal(box 3, invoke assembly "getValue")
    apply assembly second
    Assert.Equal(box 4, invoke assembly "getValue")
#endif

[<Theory>]
[<InlineData(false)>]
[<InlineData(true)>]
let ``A body edit without the portable PDB of the fresh image is refused`` (useBaselinePdb: bool) =
    let original = compileImage "BodyEditPdbMismatch" (concatSource 42)
    let updated = compileImage "BodyEditPdbMismatch" (concatSource 43)
    let pdb = if useBaselinePdb then Some original.Pdb else None

    match emitWith pdb (baselineOf original) updated [ "getValue" ] with
    | Result.Error(BodyEditRefusal.DebugInformationMismatch _) -> ()
    | result -> failwith $"Unexpected result {result}"

[<Fact>]
let ``An empty edit produces no generation`` () =
    let image = compileImage "BodyEditEmpty" (concatSource 42)

    let result =
        emitMethodBodyDelta
            {
                Baseline = baselineOf image
                UpdatedMethods = []
                Image = image.Assembly
                Pdb = Some image.Pdb
                ProvenClosureClasses = Map.empty
            }

    Assert.Equal(Ok ValueNone, result)

[<Fact>]
let ``An update of a method that the running module does not hold is refused`` () =
    let baseline = baselineOf (compileImage "BodyEditMissing" (maxSource "0"))

    let updated =
        compileImage "BodyEditMissing" (maxSource "0\nlet added () = 1")

    match refused baseline updated [ "added" ] with
    | BodyEditRefusal.MethodNotFound "Sample::added" -> ()
    | refusal -> failwith refusal.Message
