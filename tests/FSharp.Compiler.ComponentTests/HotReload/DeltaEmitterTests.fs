namespace FSharp.Compiler.ComponentTests.HotReload

open System
open System.Collections.Immutable
open System.Reflection
open Xunit
open FSharp.Compiler.IlxDeltaEmitter
open FSharp.Compiler.EditAndContinue
open FSharp.Compiler.HotReload
open FSharp.Compiler.HotReload.SymbolChanges
open FSharp.Compiler.HotReloadBaseline
open Internal.Utilities
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.AbstractIL.ILBinaryWriter
open FSharp.Compiler.AbstractIL.ILPdbWriter
open FSharp.Compiler.AbstractIL.BinaryConstants
open FSharp.Compiler.AbstractIL.ILDeltaHandles
open FSharp.Compiler.AbstractIL.IlxDeltaStreams
open FSharp.Compiler.AbstractIL.BinaryConstants
open FSharp.Compiler.AbstractIL.DeltaMetadataTables
open System.Diagnostics
open System.IO
open System.Reflection.Metadata
open System.Reflection.Metadata.Ecma335
open System.Reflection.PortableExecutable
open System.Buffers.Binary
open Xunit.Sdk
open FSharp.Test
open FSharp.Compiler.HotReload.SymbolMatcher
open FSharp.Compiler.SynthesizedTypeMaps
open FSharp.Compiler.TypedTreeDiff
open FSharp.Compiler.ComponentTests.HotReload.TestHelpers

// Use our custom EditAndContinueOperation, not System.Reflection.Metadata.Ecma335's
type internal EditAndContinueOperation = FSharp.Compiler.AbstractIL.ILDeltaHandles.EditAndContinueOperation

[<Collection(nameof NotThreadSafeResourceCollection)>]
module DeltaEmitterTests =

    [<Theory>]
    [<InlineData(false, false)>]
    [<InlineData(false, true)>]
    [<InlineData(true, false)>]
    [<InlineData(true, true)>]
    let ``Metadata capture preserves deterministic in-memory DLL and PDB bytes`` useSha1 emitPdb =
        let moduleDef = TestHelpers.createMethodModule "same bytes"
        let options =
            { defaultWriterOptionsForTests testIlGlobals with
                checksumAlgorithm = if useSha1 then HashAlgorithm.Sha1 else HashAlgorithm.Sha256
                pdbfile = if emitPdb then Some "Sample.pdb" else None }

        let ordinaryAssembly, ordinaryPdb = WriteILBinaryInMemory(options, moduleDef, id)
        let capturedAssembly, capturedPdb, _, snapshot = WriteILBinaryInMemoryWithArtifacts(options, moduleDef, id)
        let repeatedAssembly, repeatedPdb = WriteILBinaryInMemory(options, moduleDef, id)
        Assert.Equal<byte>(ordinaryAssembly, capturedAssembly)
        Assert.Equal<byte>(ordinaryAssembly, repeatedAssembly)
        Assert.True(snapshot.HeapSizes.StringHeapSize > 0)

        match emitPdb, ordinaryPdb, capturedPdb, repeatedPdb with
        | true, Some ordinary, Some captured, Some repeated ->
            Assert.NotEmpty ordinary
            Assert.Equal<byte>(ordinary, captured)
            Assert.Equal<byte>(ordinary, repeated)
            use provider = MetadataReaderProvider.FromPortablePdbImage(ImmutableArray.CreateRange ordinary)
            let reader = provider.GetMetadataReader()
            Assert.Contains(reader.MethodDebugInformation, fun handle ->
                reader.GetMethodDebugInformation(handle).GetSequencePoints() |> Seq.isEmpty |> not)
        | false, None, None, None -> ()
        | _ -> failwith "Unexpected portable PDB result from in-memory emission."

    // Helper to convert int table index to SRM TableIndex enum for boundary calls
    let inline private toTableIndex (table: TableName) : TableIndex =
        LanguagePrimitives.EnumOfValue<byte, TableIndex>(byte table.Index)

    let private tryRunMdv args =
        try
            let startInfo = ProcessStartInfo()
            startInfo.FileName <- "mdv"
            startInfo.Arguments <- args
            startInfo.RedirectStandardOutput <- true
            startInfo.RedirectStandardError <- true
            startInfo.UseShellExecute <- false
            // The test host uses the repository SDK, which can be newer than the global tool target.
            startInfo.EnvironmentVariables["DOTNET_ROLL_FORWARD"] <- "LatestMajor"

            use proc = new Process(StartInfo = startInfo)
            if not (proc.Start()) then
                ValueNone
            else
                // Read both streams before the wait so a complete metadata dump cannot block on a full pipe.
                let stdout = proc.StandardOutput.ReadToEndAsync()
                let stderr = proc.StandardError.ReadToEndAsync()
                proc.WaitForExit()
                ValueSome (proc.ExitCode, stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult())
        with
        | :? System.ComponentModel.Win32Exception as error when error.NativeErrorCode = 2 -> ValueNone

    let private createMethod (ilg: ILGlobals) name returnValue =
        let methodBody =
            mkMethodBody (false, [], 2, nonBranchingInstrsToCode [ AI_ldc(DT_I4, ILConst.I4 returnValue); I_ret ], None, None)

        mkILNonGenericStaticMethod (
            name,
            ILMemberAccess.Public,
            [],
            mkILReturn ilg.typ_Int32,
            methodBody
        )

    let private createModule returnValue =
        let ilg = PrimaryAssemblyILGlobals
        let methodDef = createMethod ilg "GetValue" returnValue

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.Type",
                    ILTypeDefAccess.Public,
                    mkILMethods [ methodDef ],
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
            )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private createModuleWithSpuriousAddedType returnValue =
        let moduleDef = createModule returnValue
        let ilg = PrimaryAssemblyILGlobals

        let spuriousType =
            mkILSimpleClass
                ilg
                (
                    "Noise@hotreload#g1_o0",
                    ILTypeDefAccess.Private,
                    mkILMethods [],
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        { moduleDef with
            TypeDefs = mkILTypeDefs(moduleDef.TypeDefs.AsList() @ [ spuriousType ])
        }

    let private createModuleWithMethods (methods: (string * int) list) =
        let ilg = PrimaryAssemblyILGlobals
        let ilMethods = methods |> List.map (fun (name, value) -> createMethod ilg name value)

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.Multi",
                    ILTypeDefAccess.Public,
                    mkILMethods ilMethods,
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    // Instance-field additions on classes are supported (struct layouts
    // stay immutable), as are static-field additions.
    let private createModuleWithOptionalField includeField =
        let ilg = PrimaryAssemblyILGlobals
        let methodDef = createMethod ilg "GetValue" 1

        let fields =
            if includeField then
                mkILFields [ mkILInstanceField("trackedField", ilg.typ_Int32, None, ILMemberAccess.Private) ]
            else
                mkILFields []

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.FieldHolder",
                    ILTypeDefAccess.Public,
                    mkILMethods [ methodDef ],
                    fields,
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private mscorlibRef =
        ILAssemblyRef.Create(
            "mscorlib",
            None,
            Some(
                PublicKeyToken
                    [|
                        0xb7uy
                        0x7auy
                        0x5cuy
                        0x56uy
                        0x19uy
                        0x34uy
                        0xe0uy
                        0x89uy
                    |]
            ),
            false,
            Some(ILVersionInfo(4us, 0us, 0us, 0us)),
            None)

    let private createConsoleCallModule useIntOverload =
        let ilg = PrimaryAssemblyILGlobals
        let consoleTypeRef = mkILTyRef(ILScopeRef.Assembly mscorlibRef, "System.Console")

        let bodyInstrs =
            let consoleType = mkILNamedTy ILBoxity.AsObject consoleTypeRef []

            if useIntOverload then
                let methodSpec =
                    mkILNonGenericMethSpecInTy(consoleType, ILCallingConv.Static, "WriteLine", [ ilg.typ_Int32 ], ILType.Void)

                nonBranchingInstrsToCode [ AI_ldc(DT_I4, ILConst.I4 123); mkNormalCall methodSpec; I_ret ]
            else
                let methodSpec =
                    mkILNonGenericMethSpecInTy(consoleType, ILCallingConv.Static, "WriteLine", [ ilg.typ_String ], ILType.Void)

                nonBranchingInstrsToCode [ I_ldstr "hello"; mkNormalCall methodSpec; I_ret ]

        let methodDef =
            mkILNonGenericStaticMethod(
                "Log",
                ILMemberAccess.Public,
                [],
                mkILReturn ILType.Void,
                mkMethodBody (false, [], 2, bodyInstrs, None, None)
            )

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.ConsoleDemo",
                    ILTypeDefAccess.Public,
                    mkILMethods [ methodDef ],
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private createModuleWithOptionalExternalCall includeExternalCall =
        let ilg = PrimaryAssemblyILGlobals

        let bodyInstrs =
            if includeExternalCall then
                let externalAssembly =
                    ILAssemblyRef.Create("External.Library", None, None, false, Some(ILVersionInfo(1us, 0us, 0us, 0us)), None)

                let externalTypeRef =
                    mkILTyRef(ILScopeRef.Assembly externalAssembly, "External.Widget")

                let externalType = mkILNamedTy ILBoxity.AsObject externalTypeRef []

                let methodSpec =
                    mkILNonGenericMethSpecInTy(externalType, ILCallingConv.Static, "GetValue", [], ilg.typ_Int32)

                nonBranchingInstrsToCode [ mkNormalCall methodSpec; I_ret ]
            else
                nonBranchingInstrsToCode [ AI_ldc(DT_I4, ILConst.I4 1); I_ret ]

        let methodDef =
            mkILNonGenericStaticMethod(
                "ReadExternal",
                ILMemberAccess.Public,
                [],
                mkILReturn ilg.typ_Int32,
                mkMethodBody(false, [], 1, bodyInstrs, None, None)
            )

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.ExternalDemo",
                    ILTypeDefAccess.Public,
                    mkILMethods [ methodDef ],
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private createModuleWithDuplicateNamedAssemblyRefs () =
        let ilg = PrimaryAssemblyILGlobals

        let createExternalMethod name majorVersion =
            let externalAssembly =
                ILAssemblyRef.Create(
                    "External.Library",
                    None,
                    None,
                    false,
                    Some(ILVersionInfo(majorVersion, 0us, 0us, 0us)),
                    None
                )

            let externalTypeRef =
                mkILTyRef(ILScopeRef.Assembly externalAssembly, $"External.WidgetV{majorVersion}")

            let externalType = mkILNamedTy ILBoxity.AsObject externalTypeRef []
            let methodSpec =
                mkILNonGenericMethSpecInTy(externalType, ILCallingConv.Static, "GetValue", [], ilg.typ_Int32)

            mkILNonGenericStaticMethod(
                name,
                ILMemberAccess.Public,
                [],
                mkILReturn ilg.typ_Int32,
                mkMethodBody(false, [], 1, nonBranchingInstrsToCode [ mkNormalCall methodSpec; I_ret ], None, None)
            )

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.DuplicateAssemblyRefs",
                    ILTypeDefAccess.Public,
                    mkILMethods [ createExternalMethod "ReadV1" 1us; createExternalMethod "ReadV2" 2us ],
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private readCallOperand (bytes: ReadOnlySpan<byte>) =
        let mutable offset = 0
        let mutable found = ValueNone

        while offset < bytes.Length && found.IsNone do
            match bytes[offset] with
            | 0x72uy -> // ldstr token (4 bytes)
                offset <- offset + 1 + 4
            | 0x28uy ->
                let token = BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(offset + 1, 4))
                found <- ValueSome token
                offset <- bytes.Length
            | 0x2Auy -> // ret
                offset <- offset + 1
            | opcode -> failwithf "Unexpected opcode 0x%02X while reading call operand" opcode

        match found with
        | ValueSome token -> token
        | ValueNone -> failwith "No call opcode found in method body"

    let private createModuleWithOptionalCalli useCalli =
        let ilg = PrimaryAssemblyILGlobals

        let body =
            if useCalli then
                let signature =
                    {
                        ILCallingSignature.CallingConv = ILCallingConv.Static
                        ArgTypes = []
                        ReturnType = ilg.typ_Int32
                    }

                mkMethodBody(
                    false,
                    [],
                    2,
                    nonBranchingInstrsToCode [ AI_ldnull; I_calli(Normalcall, signature, None); I_ret ],
                    None,
                    None
                )
            else
                mkMethodBody(
                    false,
                    [],
                    1,
                    nonBranchingInstrsToCode [ AI_ldc(DT_I4, ILConst.I4 1); I_ret ],
                    None,
                    None
                )

        let methodDef =
            mkILNonGenericStaticMethod(
                "InvokePointer",
                ILMemberAccess.Public,
                [],
                mkILReturn ilg.typ_Int32,
                body
            )

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.CalliDemo",
                    ILTypeDefAccess.Public,
                    mkILMethods [ methodDef ],
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private createModuleWithParameterizedMethod resultOffset includeParameterAttribute =
        let ilg = PrimaryAssemblyILGlobals
        let baseMethod = createMethod ilg "GetValue" 1

        let leftParameter =
            let parameter = mkILParamNamed("left", ilg.typ_Int32)

            if includeParameterAttribute then
                let obsoleteAttributeRef =
                    mkILTyRef(ILScopeRef.Assembly mscorlibRef, "System.ObsoleteAttribute")

                let attribute = mkILCustomAttribute(obsoleteAttributeRef, [], [], [])

                { parameter with
                    CustomAttrsStored = storeILCustomAttrs (mkILCustomAttrs [ attribute ])
                }
            else
                parameter

        let paramBody =
            mkMethodBody (
                false,
                [],
                2,
                nonBranchingInstrsToCode
                    [ I_ldarg 0us
                      I_ldarg 1us
                      AI_add
                      AI_ldc(DT_I4, ILConst.I4 resultOffset)
                      AI_add
                      I_ret ],
                None,
                None)

        let paramMethod =
            mkILNonGenericStaticMethod(
                "SumValues",
                ILMemberAccess.Public,
                [ leftParameter; mkILParamNamed("right", ilg.typ_Int32) ],
                mkILReturn ilg.typ_Int32,
                paramBody)

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.Multi",
                    ILTypeDefAccess.Public,
                    mkILMethods [ baseMethod; paramMethod ],
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private createModuleWithProperties (propertyNames: string list) =
        let ilg = PrimaryAssemblyILGlobals
        let typeName = "Sample.PropertyDemo"
        let typeRef = mkILTyRef(ILScopeRef.Local, typeName)
        let stringType = ilg.typ_String

        let getters, properties =
            propertyNames
            |> List.map (fun propertyName ->
                let getterName = $"get_{propertyName}"
                let getterBody =
                    mkMethodBody(
                        false,
                        [],
                        2,
                        nonBranchingInstrsToCode [ I_ldstr $"Property {propertyName}"; I_ret ],
                        None,
                        None)

                let getter =
                    mkILNonGenericInstanceMethod(
                        getterName,
                        ILMemberAccess.Public,
                        [],
                        mkILReturn stringType,
                        getterBody)
                    |> fun methodDef -> methodDef.WithSpecialName.WithHideBySig(true)

                let propertyDef =
                    ILPropertyDef(
                        propertyName,
                        PropertyAttributes.None,
                        None,
                        Some(mkILMethRef(typeRef, ILCallingConv.Instance, getterName, 0, [], stringType)),
                        ILThisConvention.Instance,
                        stringType,
                        None,
                        [],
                        emptyILCustomAttrs)

                getter, propertyDef)
            |> List.unzip

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    typeName,
                    ILTypeDefAccess.Public,
                    mkILMethods getters,
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties properties,
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private createModuleWithEvents (eventNames: string list) =
        let ilg = PrimaryAssemblyILGlobals
        let typeName = "Sample.EventDemo"
        let typeRef = mkILTyRef(ILScopeRef.Local, typeName)
        let handlerType = ilg.typ_Object
        let voidType = ILType.Void

        let methods, events =
            eventNames
            |> List.map (fun eventName ->
                let addName = $"add_{eventName}"
                let removeName = $"remove_{eventName}"
                let param = mkILParamNamed("handler", handlerType)

                let addMethod =
                    mkILNonGenericInstanceMethod(
                        addName,
                        ILMemberAccess.Public,
                        [ param ],
                        mkILReturn voidType,
                        mkMethodBody(false, [], 1, nonBranchingInstrsToCode [ I_ret ], None, None))
                    |> fun methodDef -> methodDef.WithSpecialName.WithHideBySig(true)

                let removeMethod =
                    mkILNonGenericInstanceMethod(
                        removeName,
                        ILMemberAccess.Public,
                        [ param ],
                        mkILReturn voidType,
                        mkMethodBody(false, [], 1, nonBranchingInstrsToCode [ I_ret ], None, None))
                    |> fun methodDef -> methodDef.WithSpecialName.WithHideBySig(true)

                let eventDef =
                    ILEventDef(
                        Some handlerType,
                        eventName,
                        EventAttributes.None,
                        mkILMethRef(typeRef, ILCallingConv.Instance, addName, 0, [ handlerType ], voidType),
                        mkILMethRef(typeRef, ILCallingConv.Instance, removeName, 0, [ handlerType ], voidType),
                        None,
                        [],
                        emptyILCustomAttrs)

                [ addMethod; removeMethod ], eventDef)
            |> List.unzip

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    typeName,
                    ILTypeDefAccess.Public,
                    mkILMethods (methods |> List.collect id),
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents events,
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private createStringModule (message: string) =
        let ilg = PrimaryAssemblyILGlobals
        let methodBody =
            mkMethodBody (false, [], 1, nonBranchingInstrsToCode [ I_ldstr message; I_ret ], None, None)

        let methodDef =
            mkILNonGenericStaticMethod (
                "GetMessage",
                ILMemberAccess.Public,
                [],
                mkILReturn ilg.typ_String,
                methodBody
            )

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.Message",
                    ILTypeDefAccess.Public,
                    mkILMethods [ methodDef ],
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private createFieldHolderBaseline includeField =
        let moduleDef = createModuleWithOptionalField includeField

        let tokenMappings : ILTokenMappings =
            {
                TypeDefTokenMap = fun (_, _) -> 0x02000001
                FieldDefTokenMap = fun (_, _) _ -> 0x04000001
                MethodDefTokenMap = fun (_, _) _ -> 0x06000001
                PropertyTokenMap = fun (_, _) _ -> 0x17000001
                EventTokenMap = fun (_, _) _ -> 0x14000001
            }

        let metadataSnapshot : MetadataSnapshot =
            {
                HeapSizes =
                    {
                        StringHeapSize = 64
                        UserStringHeapSize = 32
                        BlobHeapSize = 64
                        GuidHeapSize = 16
                    }
                TableRowCounts = Array.create 64 0
                GuidHeapStart = 0
            }

        let moduleId = System.Guid.Parse("55555555-6666-7777-8888-999999999999")
        moduleDef, FSharp.Compiler.HotReloadBaseline.create moduleDef tokenMappings metadataSnapshot moduleId None

    let private createBaseline () =
        let baselineModule = createModule 42

        let tokenMappings : ILTokenMappings =
            {
                TypeDefTokenMap = fun (_, _) -> 0x02000001
                FieldDefTokenMap = fun _ _ -> 0x04000001
                MethodDefTokenMap = fun _ _ -> 0x06000001
                PropertyTokenMap = fun _ _ -> 0x17000001
                EventTokenMap = fun _ _ -> 0x14000001
            }

        let metadataSnapshot : MetadataSnapshot =
            {
                HeapSizes =
                    {
                        StringHeapSize = 64
                        UserStringHeapSize = 32
                        BlobHeapSize = 64
                        GuidHeapSize = 16
                    }
                TableRowCounts = Array.create 64 0
                GuidHeapStart = 0
            }

        let moduleId = System.Guid.Parse("11111111-2222-3333-4444-555555555555")
        let baseline = FSharp.Compiler.HotReloadBaseline.create baselineModule tokenMappings metadataSnapshot moduleId None
        baselineModule, baseline

    let private createBaselineWithMethods (methods: (string * int) list) =
        let baselineModule = createModuleWithMethods methods

        let methodTokenMap =
            methods
            |> List.mapi (fun idx (name, _) -> name, 0x06000001 + idx)
            |> dict

        let tokenMappings : ILTokenMappings =
            {
                TypeDefTokenMap = fun (_, _) -> 0x02000001
                FieldDefTokenMap = fun (_, _) _ -> 0x04000001
                MethodDefTokenMap = fun (_, _) mdef -> methodTokenMap.[mdef.Name]
                PropertyTokenMap = fun (_, _) _ -> 0x17000001
                EventTokenMap = fun (_, _) _ -> 0x14000001
            }

        let metadataSnapshot : MetadataSnapshot =
            {
                HeapSizes =
                    {
                        StringHeapSize = 64
                        UserStringHeapSize = 32
                        BlobHeapSize = 64
                        GuidHeapSize = 16
                    }
                TableRowCounts = Array.create 64 0
                GuidHeapStart = 0
            }

        let moduleId = System.Guid.Parse("22222222-3333-4444-5555-666666666666")
        let baseline = FSharp.Compiler.HotReloadBaseline.create baselineModule tokenMappings metadataSnapshot moduleId None
        baselineModule, baseline

    let private createStringBaseline (message: string) =
        let moduleDef = createStringModule message

        let tokenMappings : ILTokenMappings =
            {
                TypeDefTokenMap = fun (_, _) -> 0x02000001
                FieldDefTokenMap = fun (_, _) _ -> 0x04000001
                MethodDefTokenMap = fun (_, _) _ -> 0x06000001
                PropertyTokenMap = fun (_, _) _ -> 0x17000001
                EventTokenMap = fun (_, _) _ -> 0x14000001
            }

        let metadataSnapshot : MetadataSnapshot =
            {
                HeapSizes =
                    {
                        StringHeapSize = 256
                        UserStringHeapSize = 256
                        BlobHeapSize = 128
                        GuidHeapSize = 16
                    }
                TableRowCounts = Array.create 64 0
                GuidHeapStart = 0
            }

        let moduleId = System.Guid.Parse("33333333-4444-5555-6666-777777777777")
        moduleDef, FSharp.Compiler.HotReloadBaseline.create moduleDef tokenMappings metadataSnapshot moduleId None

    let private createLocalsModule (locals: ILType list) (bodyInstrs: ILInstr[]) : ILModuleDef =
        let ilg = PrimaryAssemblyILGlobals

        let methodBody =
            mkMethodBody (
                false,
                locals |> List.map (fun ty -> mkILLocal ty None),
                4,
                nonBranchingInstrsToCode (Array.toList bodyInstrs),
                None,
                None)

        let methodDef =
            mkILNonGenericStaticMethod(
                "Compute",
                ILMemberAccess.Public,
                [],
                mkILReturn ilg.typ_Int32,
                methodBody)

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.LocalsDemo",
                    ILTypeDefAccess.Public,
                    mkILMethods [ methodDef ],
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private methodKey (baseline: FSharpEmitBaseline) name =
        baseline.MethodTokens
        |> Map.toSeq
        |> Seq.map fst
        |> Seq.find (fun key -> key.Name = name)

    [<Fact>]
    let ``closure allocation preserves persisted nested identities and assignment order`` () =
        let symbol =
            { Path = [ "Sample" ]
              LogicalName = "member"
              Stamp = 0L
              Kind = SymbolKind.Value
              MemberKind = Some SymbolMemberKind.Method
              IsSynthesized = false
              CompiledName = Some "member"
              TotalArgCount = None
              GenericArity = None
              ParameterTypeIdentities = None
              ReturnTypeIdentity = None }

        let occurrence ordinal =
            { Id = { MemberSymbol = symbol; Ordinal = ordinal; ParentChain = [ 0 ] }
              CurriedArity = 1
              ParameterTypes = []
              Captures = []
              ReturnTypeIdentity = RuntimeTypeIdentity.VoidType
              BodyHash = ordinal
              RootExprStamp = int64 ordinal
              Range = FSharp.Compiler.Text.Range.range0 }

        let allocation =
            FSharp.Compiler.ClosureNameAllocator.allocateMemberClosureNames
                []
                (Map.ofList [ ([ 0; 1 ], "persisted1"); ([ 0; 3 ], "persisted3") ])
                [ occurrence 3; occurrence 1; occurrence 2 ]
                "member"
                2

        let names = allocation.Assignments |> Seq.map (fun struct (_, assignment) -> assignment.Name) |> Seq.toArray
        Assert.Equal<string array>([| "persisted3"; "persisted1"; "member@hotreload#g2_o0_2" |], names)
        Assert.Equal("persisted1", allocation.RefreshedNamesByOccurrenceChain[List.ofArray [| 0; 1 |]])
        Assert.Equal("member@hotreload#g2_o0_2", allocation.RefreshedNamesByOccurrenceChain[[ 0; 2 ]])

        let nextAllocation =
            FSharp.Compiler.ClosureNameAllocator.allocateMemberClosureNames
                [ occurrence 3; occurrence 1; occurrence 2 ]
                allocation.RefreshedNamesByOccurrenceChain
                [ occurrence 3; occurrence 1; occurrence 2 ]
                "member"
                3

        let nextNames = nextAllocation.Assignments |> Seq.map (fun struct (_, assignment) -> assignment.Name) |> Seq.toArray
        Assert.Equal<string array>(names, nextNames)
        Assert.All(nextAllocation.Assignments, fun struct (_, assignment) ->
            match assignment with
            | FSharp.Compiler.ClosureNameAllocator.ClosureNameAssignment.Reused _ -> ()
            | FSharp.Compiler.ClosureNameAllocator.ClosureNameAssignment.Fresh _ -> failwith "Expected the previous generation's closure name.")

    [<Fact>]
    let ``symbol matcher locates existing methods`` () =
        let moduleDef, baseline = createBaseline ()
        let matcher = FSharpSymbolMatcher.create moduleDef
        let key = methodKey baseline "GetValue"
        match FSharpSymbolMatcher.tryGetMethodDef matcher key with
        | ValueSome matchInfo -> Assert.Equal("GetValue", matchInfo.MethodDef.Name)
        | ValueNone -> Assert.True(false, "Expected method to be located by symbol matcher.")

    [<Theory>]
    [<InlineData(false)>]
    [<InlineData(true)>]
    let ``symbol matcher expands only reconstructed synthesized aliases`` usesRecordedSnapshot =
        let moduleDef = createModuleWithSpuriousAddedType 1
        let emittedName = "Noise@hotreload#g1_o0"
        let aliasName = "Noise@hotreload#g1_o1"
        let names = FSharpSynthesizedTypeMaps()
        let snapshot = [| struct ("Noise", [| emittedName; aliasName |]) |]

        if usesRecordedSnapshot then
            names.LoadRecordedSnapshot snapshot
        else
            names.LoadSnapshot snapshot

        let matcher = FSharpSymbolMatcher.createWithSynthesizedNames moduleDef names
        let emittedMatch = FSharpSymbolMatcher.tryGetTypeDef matcher emittedName
        Assert.True(emittedMatch.IsSome)

        match FSharpSymbolMatcher.tryGetTypeDef matcher aliasName with
        | ValueSome matchInfo ->
            Assert.False(usesRecordedSnapshot)
            Assert.Equal(emittedName, matchInfo.TypeDef.Name)
        | ValueNone -> Assert.True(usesRecordedSnapshot)

        let methodMatch = Assert.Single(matcher.MethodMatches.Values)
        Assert.Equal("GetValue", methodMatch.MethodDef.Name)

    [<Fact>]
    let ``synthesized type matching rejects ambiguous recorded candidates`` () =
        Assert.Equal(Some("only", 1), tryGetUniqueSynthesizedTypeMatch [| ("only", 1) |])
        Assert.True((tryGetUniqueSynthesizedTypeMatch [| ("first", 1); ("second", 2) |]).IsNone)

    [<Fact>]
    let ``no-edit emit discards unmatched synthesized type registrations`` () =
        let baselineArtifacts = TestHelpers.createBaselineFromModule (createModule 1)

        let delta =
            emitDelta
                {
                    IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
                    UpdatedTypes = []
                    UpdatedMethods = []
                    UpdatedAccessors = []
                    Module = createModuleWithSpuriousAddedType 1 |> TestHelpers.withDebuggableAttribute
                    SymbolChanges = None
                    CurrentGeneration = 1
                    PreviousGenerationId = None
                    SynthesizedNames = None
                    EmittedArtifacts = None
                }

        Assert.Empty delta.Metadata
        Assert.Empty delta.IL
        Assert.Empty delta.UpdatedTypeTokens
        Assert.True(delta.UpdatedBaseline.IsNone)

    [<Fact>]
    let ``emitDelta records updated user strings`` () =
        let _, baseline = createStringBaseline "Message version 1 (invocation #%d)"
        let updatedModule = createStringModule "Message version 2 (invocation #%d)" |> TestHelpers.withDebuggableAttribute
        let key = methodKey baseline "GetMessage"
        let symbolChanges: FSharpSymbolChanges =
            { Added = []
              Updated = []
              Deleted = []
              Synthesized = []
              RudeEdits = []
              RequiredCapabilities =
                [
                    EditAndContinueCapability.Baseline
                    EditAndContinueCapability.ChangeCustomAttributes
                ] }

        let request : IlxDeltaRequest =
            { Baseline = baseline
              UpdatedTypes = [ key.DeclaringType ]
              UpdatedMethods = [ key ]
              UpdatedAccessors = []
              Module = updatedModule
              SymbolChanges = Some symbolChanges
              CurrentGeneration = 1
              PreviousGenerationId = None
              SynthesizedNames = None
              EmittedArtifacts = None }

        let delta = emitDelta request

        Assert.NotEmpty(delta.UserStringUpdates)
        Assert.Equal<string list>([ "Baseline"; "ChangeCustomAttributes" ], delta.RequiredCapabilities)
        let baselineUserStringStart = baseline.Metadata.HeapSizes.UserStringHeapSize

        let updatedLiteral =
            delta.UserStringUpdates
            |> List.tryPick (fun (_, updatedToken, text) ->
                if text.StartsWith("Message version", StringComparison.Ordinal) then
                    Some(updatedToken, text)
                else
                    None)

        match updatedLiteral with
        | Some(updatedToken, text) ->
            Assert.Equal("Message version 2 (invocation #%d)", text)
            let updatedOffset = updatedToken &&& 0x00FFFFFF
            Assert.True(
                updatedOffset > baselineUserStringStart,
                $"Expected new #US token offset ({updatedOffset}) to be greater than baseline start ({baselineUserStringStart}).")
        | None -> Assert.True(false, "Expected updated user string literal in delta metadata.")

    [<Fact>]
    let ``emitDelta projects known tokens`` () =
        let _, baseline = createBaseline ()
        let updatedModule = createModule 43 |> TestHelpers.withDebuggableAttribute
        let request =
            {
                IlxDeltaRequest.Baseline = baseline
                UpdatedTypes = [ "Sample.Type" ]
                UpdatedMethods = [ methodKey baseline "GetValue" ]
                UpdatedAccessors = []
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let delta = emitDelta request

        Assert.Equal<int list>([ 0x02000001 ], delta.UpdatedTypeTokens)
        Assert.Equal<int list>([ 0x06000001 ], delta.UpdatedMethodTokens)
        // Debug hook to observe method body count when assertions fail.
        if delta.MethodBodies.Length <> 1 then
            printfn "MethodBodies count = %d" delta.MethodBodies.Length
        Assert.NotEmpty(delta.Metadata)
        Assert.NotEmpty(delta.IL)
        let bodyInfo = Assert.Single(delta.MethodBodies)
        Assert.Equal(0x06000001, bodyInfo.MethodToken)
        Assert.True(bodyInfo.CodeLength > 0)
        Assert.NotEqual(System.Guid.Empty, delta.GenerationId)
        Assert.Equal(System.Guid.Empty, delta.BaseGenerationId)
        // Updated methods do NOT emit Param rows - baseline already has them (matches Roslyn)
        let expectedEncLog =
            [|
                (TableNames.Module, 0x00000001, EditAndContinueOperation.Default)
                (TableNames.Method, 0x00000001, EditAndContinueOperation.Default)
            |]

        Assert.Equal<(TableName * int * EditAndContinueOperation) seq>(expectedEncLog, delta.EncLog)

        let expectedEncMap =
            [|
                (TableNames.Module, 0x00000001)
                (TableNames.Method, 0x00000001)
            |]

        Assert.Equal<(TableName * int) seq>(expectedEncMap, delta.EncMap)

    [<Fact>]
    let ``emitDelta sets generation 1 base id to Guid.Empty`` () =
        let _, baseline = createBaseline ()
        let updatedModule = createModule 99 |> TestHelpers.withDebuggableAttribute

        let request =
            {
                IlxDeltaRequest.Baseline = baseline
                UpdatedTypes = [ "Sample.Type" ]
                UpdatedMethods = [ methodKey baseline "GetValue" ]
                UpdatedAccessors = []
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let delta = emitDelta request

        Assert.NotEqual(System.Guid.Empty, delta.GenerationId)
        Assert.Equal(System.Guid.Empty, delta.BaseGenerationId)

    [<Fact>]
    let ``emitDelta chains BaseGenerationId across generations`` () =
        let _, baseline = createBaseline ()

        let requestGen1 =
            { IlxDeltaRequest.Baseline = baseline
              UpdatedTypes = [ "Sample.Type" ]
              UpdatedMethods = [ methodKey baseline "GetValue" ]
              UpdatedAccessors = []
              Module = createModule 101 |> TestHelpers.withDebuggableAttribute
              SymbolChanges = None
              CurrentGeneration = 1
              PreviousGenerationId = None
              SynthesizedNames = None
              EmittedArtifacts = None }

        let delta1 = emitDelta requestGen1
        Assert.NotEqual(System.Guid.Empty, delta1.GenerationId)
        Assert.Equal(System.Guid.Empty, delta1.BaseGenerationId)

        let guidHeapSize (delta: IlxDelta) =
            use provider =
                MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange delta.Metadata)

            provider.GetMetadataReader().GetHeapSize HeapIndex.Guid

        let originalGuidHeapSize = baseline.Metadata.HeapSizes.GuidHeapSize
        let generation1GuidHeapSize = guidHeapSize delta1

        let baseline2 =
            match delta1.UpdatedBaseline with
            | Some b -> b
            | None -> failwith "Generation 1 delta did not return an updated baseline."

        Assert.Equal(generation1GuidHeapSize, baseline2.GuidStreamLengthAdded)
        Assert.Equal(originalGuidHeapSize + generation1GuidHeapSize, baseline2.Metadata.HeapSizes.GuidHeapSize)

        let requestGen2 =
            { IlxDeltaRequest.Baseline = baseline2
              UpdatedTypes = [ "Sample.Type" ]
              UpdatedMethods = [ methodKey baseline "GetValue" ]
              UpdatedAccessors = []
              Module = createModule 102 |> TestHelpers.withDebuggableAttribute
              SymbolChanges = None
              CurrentGeneration = 2
              PreviousGenerationId = Some delta1.GenerationId
              SynthesizedNames = None
              EmittedArtifacts = None }

        let delta2 = emitDelta requestGen2

        Assert.NotEqual(System.Guid.Empty, delta2.GenerationId)
        Assert.Equal(delta1.GenerationId, delta2.BaseGenerationId)

        let generation2GuidHeapSize = guidHeapSize delta2
        let baseline3 = delta2.UpdatedBaseline |> Option.get
        Assert.Equal(generation2GuidHeapSize, baseline3.GuidStreamLengthAdded)
        Assert.Equal(originalGuidHeapSize + generation2GuidHeapSize, baseline3.Metadata.HeapSizes.GuidHeapSize)

    [<Fact>]
    let ``emitDelta fails closed on unresolved user methods`` () =
        let _, baseline = createBaseline ()
        let updatedModule = createModule 43 |> TestHelpers.withDebuggableAttribute
        let unknownMethod: MethodDefinitionKey =
            {
                DeclaringType = "Sample.Type"
                Name = "Missing"
                GenericArity = 0
                ParameterTypes = []
                ReturnType = ILType.Void
            }

        let request =
            {
                IlxDeltaRequest.Baseline = baseline
                UpdatedTypes = [ "Does.NotExist" ]
                UpdatedMethods = [ unknownMethod ]
                UpdatedAccessors = []
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        // A genuinely-requested user method that cannot be resolved in the fresh compilation is a
        // fail-closed condition: emitting a partial delta would advance the baseline while the
        // runtime keeps stale code. (Compiler-generated companions, whose names are generation
        // specific, are tolerated instead - see the unresolved-method handling in IlxDeltaEmitter.)
        let ex = Assert.Throws<HotReloadUnsupportedEditException>(fun () -> emitDelta request |> ignore)
        Assert.Contains("Sample.Type::Missing", ex.Message)

    [<Fact>]
    let ``emitDelta fails closed on calli signatures instead of passing through fresh tokens`` () =
        let baselineArtifacts =
            TestHelpers.createBaselineFromModule (createModuleWithOptionalCalli false)

        let updatedMethod = methodKey baselineArtifacts.Baseline "InvokePointer"

        let request =
            {
                IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
                UpdatedTypes = []
                UpdatedMethods = [ updatedMethod ]
                UpdatedAccessors = []
                Module = createModuleWithOptionalCalli true |> TestHelpers.withDebuggableAttribute
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let error =
            Assert.Throws<HotReloadUnsupportedEditException>(fun () -> emitDelta request |> ignore)

        Assert.Contains("calli signature", error.Message)

    [<Fact>]
    let ``emitDelta emits added instance fields`` () =
        // An instance field added to a baseline CLASS is appended to the Field
        // table with the same (TypeDef, AddField) + (Field, Default) EncLog pairing as the
        // static path (validated against the Roslyn csharp_enc_reference field_add
        // template; the CLR appends the field and existing instances read default(T)).
        let _, baseline = createFieldHolderBaseline false
        let updatedModule = createModuleWithOptionalField true |> TestHelpers.withDebuggableAttribute
        let request =
            {
                IlxDeltaRequest.Baseline = baseline
                UpdatedTypes = [ "Sample.FieldHolder" ]
                UpdatedMethods = [ methodKey baseline "GetValue" ]
                UpdatedAccessors = []
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let delta = emitDelta request

        let parentTypeDefRowId =
            match baseline.TypeTokens |> Map.tryFind "Sample.FieldHolder" with
            | Some token -> token &&& 0x00FFFFFF
            | None -> failwith "Baseline missing Sample.FieldHolder type token."

        let expectedFieldRowId =
            baseline.Metadata.TableRowCounts.[TableNames.Field.Index] + 1

        let addFieldIndex =
            delta.EncLog
            |> Array.tryFindIndex (fun (table, rowId, op) ->
                table = TableNames.TypeDef
                && rowId = parentTypeDefRowId
                && op = EditAndContinueOperation.AddField)

        match addFieldIndex with
        | None -> failwithf "Expected (TypeDef, AddField) EncLog entry; got %A" delta.EncLog
        | Some index ->
            let table, rowId, op = delta.EncLog.[index + 1]
            Assert.Equal(TableNames.Field, table)
            Assert.Equal(expectedFieldRowId, rowId)
            Assert.Equal(EditAndContinueOperation.Default, op)

        Assert.Contains((TableNames.Field, expectedFieldRowId), delta.EncMap)

        match delta.UpdatedBaseline with
        | None -> failwith "Expected an updated baseline after instance field addition."
        | Some updatedBaseline ->
            let containsField =
                updatedBaseline.FieldTokens
                |> Map.exists (fun key token ->
                    key.DeclaringType = "Sample.FieldHolder"
                    && key.Name = "trackedField"
                    && token = (0x04000000 ||| expectedFieldRowId))

            Assert.True(containsField, "Updated baseline missing the added instance field token.")

    [<Fact>]
    let ``emitDelta rejects added instance fields on structs`` () =
        // Struct layouts cannot grow under hot reload (runtime restriction, identical for
        // C#): the emitter fails closed when the declaring fresh TypeDef is a value type.
        let _, baseline = createFieldHolderBaseline false

        let updatedModule =
            let asStruct (typeDef: ILTypeDef) =
                if typeDef.Name = "Sample.FieldHolder" then
                    typeDef.With(newAdditionalFlags = ILTypeDefAdditionalFlags.ValueType)
                else
                    typeDef

            let baseModule = createModuleWithOptionalField true |> TestHelpers.withDebuggableAttribute
            { baseModule with
                TypeDefs = mkILTypeDefs (baseModule.TypeDefs.AsList() |> List.map asStruct) }

        let request =
            {
                IlxDeltaRequest.Baseline = baseline
                UpdatedTypes = [ "Sample.FieldHolder" ]
                UpdatedMethods = [ methodKey baseline "GetValue" ]
                UpdatedAccessors = []
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let ex = Assert.Throws<HotReloadUnsupportedEditException>(fun () -> emitDelta request |> ignore)
        Assert.Contains("Sample.FieldHolder::trackedField", ex.Message)
        Assert.Contains("struct", ex.Message)

    let private createModuleWithStaticField () =
        let ilg = PrimaryAssemblyILGlobals
        let methodDef = createMethod ilg "GetValue" 1

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.FieldHolder",
                    ILTypeDefAccess.Public,
                    mkILMethods [ methodDef ],
                    mkILFields [ mkILStaticField("trackedField", ilg.typ_Int32, None, None, ILMemberAccess.Private) ],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    [<Fact>]
    let ``emitDelta emits added static fields`` () =
        // A static field added to a baseline type is appended to the Field table
        // with the Roslyn EncLog shape (parent TypeDef tagged AddField immediately followed
        // by the Field row), and the delta token is chained into the updated baseline.
        let _, baseline = createFieldHolderBaseline false
        let updatedModule = createModuleWithStaticField () |> TestHelpers.withDebuggableAttribute
        let request =
            {
                IlxDeltaRequest.Baseline = baseline
                UpdatedTypes = [ "Sample.FieldHolder" ]
                UpdatedMethods = [ methodKey baseline "GetValue" ]
                UpdatedAccessors = []
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let delta = emitDelta request

        let parentTypeDefRowId =
            match baseline.TypeTokens |> Map.tryFind "Sample.FieldHolder" with
            | Some token -> token &&& 0x00FFFFFF
            | None -> failwith "Baseline missing Sample.FieldHolder type token."

        let baselineFieldRowCount =
            baseline.Metadata.TableRowCounts.[TableNames.Field.Index]

        let expectedFieldRowId = baselineFieldRowCount + 1

        // The AddField parent entry must be immediately followed by the Field row.
        let encLog = delta.EncLog

        let addFieldIndex =
            encLog
            |> Array.tryFindIndex (fun (table, rowId, op) ->
                table = TableNames.TypeDef
                && rowId = parentTypeDefRowId
                && op = EditAndContinueOperation.AddField)

        match addFieldIndex with
        | None -> failwithf "Expected (TypeDef, AddField) EncLog entry; got %A" encLog
        | Some index ->
            let table, rowId, op = encLog.[index + 1]
            Assert.Equal(TableNames.Field, table)
            Assert.Equal(expectedFieldRowId, rowId)
            Assert.Equal(EditAndContinueOperation.Default, op)

        Assert.Contains(
            (TableNames.Field, expectedFieldRowId),
            delta.EncMap)

        // The added field token must chain into the next-generation baseline.
        match delta.UpdatedBaseline with
        | None -> failwith "Expected an updated baseline after static field addition."
        | Some updatedBaseline ->
            let containsField =
                updatedBaseline.FieldTokens
                |> Map.exists (fun key token ->
                    key.DeclaringType = "Sample.FieldHolder"
                    && key.Name = "trackedField"
                    && token = (0x04000000 ||| expectedFieldRowId))

            Assert.True(containsField, "Updated baseline missing the added field token.")

    /// Builds a type whose GetValue method loads a static data field, as a constant array does.
    /// An image read returns the declared bytes of a field followed by the bytes up to the next data item.
    let private createStaticDataModule (fields: (string * byte[]) list) (bytesAfterData: byte[]) referencedField returnValue =
        let ilg = PrimaryAssemblyILGlobals
        let holderName = "Sample.DataHolder"

        let dataType (data: byte[]) =
            mkILNonGenericValueTy (mkILNestedTyRef (ILScopeRef.Local, [ holderName ], $"T_{data.Length}Bytes@"))

        let referencedData = fields |> List.find (fun (name, _) -> name = referencedField) |> snd

        let fieldSpec =
            mkILFieldSpecInTy (mkILNonGenericBoxedTy (mkILTyRef (ILScopeRef.Local, holderName)), referencedField, dataType referencedData)

        let methodBody =
            mkMethodBody (
                false,
                [],
                2,
                nonBranchingInstrsToCode [ I_ldtoken(ILToken.ILField fieldSpec); AI_pop; AI_ldc(DT_I4, ILConst.I4 returnValue); I_ret ],
                None,
                None
            )

        let typeDef =
            mkILSimpleClass
                ilg
                (
                    holderName,
                    ILTypeDefAccess.Public,
                    mkILMethods [ mkILNonGenericStaticMethod ("GetValue", ILMemberAccess.Public, [], mkILReturn ilg.typ_Int32, methodBody) ],
                    mkILFields
                        [ for name, data in fields ->
                              mkILStaticField (name, dataType data, None, Some(Array.append data bytesAfterData), ILMemberAccess.Assembly) ],
                    mkILTypeDefs
                        [ for size in fields |> List.map (fun (_, data) -> data.Length) |> List.distinct ->
                              mkRawDataValueTypeDef
                                  (mkILNonGenericBoxedTy (mkILTyRef (ILScopeRef.Assembly mscorlibRef, "System.ValueType")))
                                  ($"T_{size}Bytes@", size, 0us) ],
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ typeDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private staticDataRequest (baseline: FSharpEmitBaseline) updatedModule =
        {
            IlxDeltaRequest.Baseline = baseline
            UpdatedTypes = [ "Sample.DataHolder" ]
            UpdatedMethods = [ TestHelpers.methodKeyByName baseline "Sample.DataHolder" "GetValue" ]
            UpdatedAccessors = []
            Module = updatedModule |> TestHelpers.withDebuggableAttribute
            SymbolChanges = None
            CurrentGeneration = 1
            PreviousGenerationId = None
            SynthesizedNames = None
            EmittedArtifacts = None
        }

    [<Fact>]
    let ``emitDelta pairs a static data field with the baseline field that holds the same data`` () =
        // A line shift renames the field and moves its row. The data still selects the baseline row,
        // and the bytes that follow the data in each image do not take part.
        let data = [| 1uy; 2uy; 3uy; 4uy; 5uy; 6uy; 7uy; 8uy |]

        let baselineModule =
            createStaticDataModule [ "field3_1@", Array.create 8 9uy; "field5_1@", data ] [| 0xAAuy; 0xBBuy |] "field5_1@" 1

        let baseline = (TestHelpers.createBaselineFromModule baselineModule).Baseline

        let delta =
            emitDelta (staticDataRequest baseline (createStaticDataModule [ "field9_1@", data ] [| 0xCCuy |] "field9_1@" 2))

        let baselineFieldToken =
            baseline.FieldTokens
            |> Map.pick (fun key token -> if key.Name = "field5_1@" then Some token else None)

        let bodyInfo = Assert.Single delta.MethodBodies
        let deltaIl = delta.IL.AsSpan().Slice(bodyInfo.CodeOffset + 12, bodyInfo.CodeLength)
        Assert.Equal(0xD0uy, deltaIl[0])
        Assert.Equal(baselineFieldToken, BinaryPrimitives.ReadInt32LittleEndian(deltaIl.Slice(1, 4)))
        Assert.DoesNotContain(delta.EncLog, fun (table, _, _) -> table = TableNames.Field)

    [<Theory>]
    [<InlineData(8, "FieldRVA")>]
    [<InlineData(16, "constant data of a new size")>]
    let ``emitDelta rejects static data that the baseline does not hold`` (updatedLength: int) (expectedMessage: string) =
        // The field keeps its name, so only its data shows that the baseline row is stale.
        let baseline =
            (TestHelpers.createBaselineFromModule (createStaticDataModule [ "field5_1@", Array.create 8 1uy ] [||] "field5_1@" 1))
                .Baseline

        let request =
            staticDataRequest baseline (createStaticDataModule [ "field5_1@", Array.create updatedLength 2uy ] [||] "field5_1@" 2)

        let error =
            Assert.Throws<HotReloadUnsupportedEditException>(fun () -> emitDelta request |> ignore)

        Assert.Contains(expectedMessage, error.Message)

    /// A change to a compiler-generated class that the runtime cannot apply to the baseline class.
    type private GeneratedClassChange =
        | NewConstructorParameter
        | NewInterface
        | NewBaseType

    /// Builds a compiler-generated class and a user method that constructs it.
    let private createModuleWithGeneratedClass (change: GeneratedClassChange option) =
        let ilg = PrimaryAssemblyILGlobals
        let generatedName = "make@2"
        let systemType name = mkILNonGenericBoxedTy (mkILTyRef (ILScopeRef.Assembly mscorlibRef, name))

        let captureTypes =
            match change with
            | Some NewConstructorParameter -> [ ilg.typ_Int32 ]
            | _ -> []

        let baseType =
            match change with
            | Some NewBaseType -> systemType "System.Exception"
            | _ -> ilg.typ_Object

        let interfaces =
            match change with
            | Some NewInterface -> [ InterfaceImpl.Create(systemType "System.IDisposable") ]
            | _ -> []

        let constructorBody =
            mkMethodBody (
                false,
                [],
                2,
                nonBranchingInstrsToCode [ mkLdarg0; mkNormalCall (mkILCtorMethSpecForTy (baseType, [])); I_ret ],
                None,
                None
            )

        let generatedDef =
            mkILGenericClass (
                generatedName,
                ILTypeDefAccess.Private,
                [],
                baseType,
                interfaces,
                mkILMethods
                    [ mkILCtor (ILMemberAccess.Public, captureTypes |> List.map (fun ty -> mkILParamNamed ("capture", ty)), constructorBody) ],
                mkILFields [],
                emptyILTypeDefs,
                mkILProperties [],
                mkILEvents [],
                emptyILCustomAttrs,
                ILTypeInit.BeforeField
            )

        let createBody =
            mkMethodBody (
                false,
                [],
                2,
                nonBranchingInstrsToCode
                    [ for _ in captureTypes do
                          yield AI_ldc(DT_I4, ILConst.I4 5)
                      yield
                          mkNormalNewobj (
                              mkILCtorMethSpecForTy (mkILNonGenericBoxedTy (mkILTyRef (ILScopeRef.Local, generatedName)), captureTypes)
                          )
                      yield I_ret ],
                None,
                None
            )

        let userDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.Type",
                    ILTypeDefAccess.Public,
                    mkILMethods [ mkILNonGenericStaticMethod ("Create", ILMemberAccess.Public, [], mkILReturn ilg.typ_Object, createBody) ],
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs [ userDef; generatedDef ])
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private generatedClassRequest (baseline: FSharpEmitBaseline) updatedMethods change =
        {
            IlxDeltaRequest.Baseline = baseline
            UpdatedTypes = [ "Sample.Type" ]
            UpdatedMethods = updatedMethods
            UpdatedAccessors = []
            Module = createModuleWithGeneratedClass change |> TestHelpers.withDebuggableAttribute
            SymbolChanges = None
            CurrentGeneration = 1
            PreviousGenerationId = None
            SynthesizedNames = Some(FSharpSynthesizedTypeMaps())
            EmittedArtifacts = None
        }

    let private assertGeneratedClassChangeRejected change (expectedMessage: string) =
        let baseline =
            (TestHelpers.createBaselineFromModule (createModuleWithGeneratedClass None)).Baseline

        let request =
            generatedClassRequest baseline [ TestHelpers.methodKeyByName baseline "Sample.Type" "Create" ] (Some change)

        let error =
            Assert.Throws<HotReloadUnsupportedEditException>(fun () -> emitDelta request |> ignore)

        Assert.Contains(expectedMessage, error.Message)

    [<Fact>]
    let ``emitDelta rejects a call to a compiler-generated constructor that the baseline class does not have`` () =
        // An object expression that gains a capture gets a new constructor signature.
        assertGeneratedClassChangeRejected NewConstructorParameter "make@2::.ctor"

    [<Fact>]
    let ``emitDelta rejects IL that uses a compiler-generated class with a new interface`` () =
        assertGeneratedClassChangeRejected NewInterface "interface set changed"

    [<Fact>]
    let ``emitDelta rejects IL that uses a compiler-generated class with a new base type`` () =
        // A closure whose function type changed has another FSharpFunc base type.
        assertGeneratedClassChangeRejected NewBaseType "base type changed"

    [<Fact>]
    let ``emitDelta accepts a changed compiler-generated class that the delta does not use`` () =
        // A class that an earlier generation replaced stays in the fresh module under its baseline name.
        let baseline =
            (TestHelpers.createBaselineFromModule (createModuleWithGeneratedClass None)).Baseline

        let delta = emitDelta (generatedClassRequest baseline [] (Some NewBaseType))

        Assert.Empty delta.MethodBodies

    /// Builds classes named after source lines, as a compile without hot reload names names its
    /// closures, and a user method that constructs each class and returns a value.
    let private createModuleWithLineNamedClasses (lines: int list) (value: int) =
        let ilg = PrimaryAssemblyILGlobals
        let classNames = lines |> List.map (fun line -> $"make@{line}")

        let constructorBody =
            mkMethodBody (
                false,
                [],
                2,
                nonBranchingInstrsToCode [ mkLdarg0; mkNormalCall (mkILCtorMethSpecForTy (ilg.typ_Object, [])); I_ret ],
                None,
                None
            )

        let classDef name =
            mkILGenericClass (
                name,
                ILTypeDefAccess.Private,
                [],
                ilg.typ_Object,
                [],
                mkILMethods [ mkILCtor (ILMemberAccess.Public, [], constructorBody) ],
                mkILFields [],
                emptyILTypeDefs,
                mkILProperties [],
                mkILEvents [],
                emptyILCustomAttrs,
                ILTypeInit.BeforeField
            )

        let createBody =
            mkMethodBody (
                false,
                [],
                2,
                nonBranchingInstrsToCode
                    [ for name in classNames do
                          yield mkNormalNewobj (mkILCtorMethSpecForTy (mkILNonGenericBoxedTy (mkILTyRef (ILScopeRef.Local, name)), []))
                          yield AI_pop
                      yield AI_ldc(DT_I4, ILConst.I4 value)
                      yield I_ret ],
                None,
                None
            )

        let userDef =
            mkILSimpleClass
                ilg
                (
                    "Sample.Type",
                    ILTypeDefAccess.Public,
                    mkILMethods [ mkILNonGenericStaticMethod ("Create", ILMemberAccess.Public, [], mkILReturn ilg.typ_Int32, createBody) ],
                    mkILFields [],
                    emptyILTypeDefs,
                    mkILProperties [],
                    mkILEvents [],
                    emptyILCustomAttrs,
                    ILTypeInit.BeforeField
                )

        mkILSimpleModule
            "SampleAssembly"
            "SampleModule"
            true
            (4, 0)
            false
            (mkILTypeDefs (userDef :: List.map classDef classNames))
            None
            None
            0
            (mkILExportedTypes [])
            "v4.0.30319"

    let private lineNamedClassRequest (baseline: FSharpEmitBaseline) lines value =
        {
            IlxDeltaRequest.Baseline = baseline
            UpdatedTypes = [ "Sample.Type" ]
            UpdatedMethods = [ TestHelpers.methodKeyByName baseline "Sample.Type" "Create" ]
            UpdatedAccessors = []
            Module = createModuleWithLineNamedClasses lines value |> TestHelpers.withDebuggableAttribute
            SymbolChanges = None
            CurrentGeneration = 1
            PreviousGenerationId = None
            SynthesizedNames = Some(FSharpSynthesizedTypeMaps())
            EmittedArtifacts = None
        }

    [<Fact>]
    let ``a baseline proves the order of its synthesized names only through recorded or hot reload names`` () =
        let baseline =
            (TestHelpers.createBaselineFromModule (createModuleWithLineNamedClasses [ 2; 4 ] 1)).Baseline

        // The snapshot is rebuilt from IL that has only line names.
        Assert.Equal(SynthesizedNameSnapshotSource.Reconstructed, baseline.SynthesizedNameSnapshotSource)
        Assert.False(provesSynthesizedNameOrder baseline)

        Assert.True(
            provesSynthesizedNameOrder
                { baseline with
                    SynthesizedNameSnapshotSource = SynthesizedNameSnapshotSource.Recorded
                }
        )

        Assert.True(
            provesSynthesizedNameOrder
                { baseline with
                    EncClosureNames = Map.ofList [ 1, Map.ofList [ [ 0 ], "make@hotreload" ] ]
                }
        )

        Assert.True(
            provesSynthesizedNameOrder
                { baseline with
                    SynthesizedNameSnapshot = Map.ofList [ "make", [| "make@hotreload"; "make@hotreload-1" |] ]
                }
        )

    [<Theory>]
    [<InlineData(3, 5)>]
    [<InlineData(2, 5)>]
    let ``emitDelta requires a restart when line-named classes of a baseline without hot reload names move`` (first: int, second: int) =
        // Without hot reload names, the source line is the only identity of a closure class.
        // Pairing moved classes by position could give a class the body of another one.
        let baseline =
            (TestHelpers.createBaselineFromModule (createModuleWithLineNamedClasses [ 2; 4 ] 1)).Baseline

        Assert.False(provesSynthesizedNameOrder baseline)

        let error =
            Assert.Throws<HotReloadUnsupportedEditException>(fun () ->
                emitDelta (lineNamedClassRequest baseline [ first; second ] 2) |> ignore)

        Assert.Contains("compiled without hot reload names", error.Message)
        Assert.Contains("'make'", error.Message)

    [<FactForNETCOREAPP>]
    let ``emitDelta applies a body edit beside line-named classes that keep their lines`` () =
#if NETCOREAPP
        let artifacts = TestHelpers.createBaselineFromModule (createModuleWithLineNamedClasses [ 2; 4 ] 1)
        Assert.False(provesSynthesizedNameOrder artifacts.Baseline)
        let delta = emitDelta (lineNamedClassRequest artifacts.Baseline [ 2; 4 ] 2)
        // Only the user method changes. The classes keep their baseline rows.
        Assert.Single delta.MethodBodies |> ignore

        Assert.SkipUnless(MetadataUpdater.IsSupported, "Set DOTNET_MODIFIABLE_ASSEMBLIES=debug to enable runtime updates.")
        let assembly = Assembly.Load(File.ReadAllBytes artifacts.AssemblyPath)
        let create = assembly.GetType("Sample.Type").GetMethod("Create")
        Assert.Equal(1, create.Invoke(null, [||]) :?> int)
        let pdb = delta.Pdb |> Option.defaultValue [||]
        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata, delta.IL, pdb)
        Assert.Equal(2, create.Invoke(null, [||]) :?> int)
#else
        ()
#endif

    [<Fact>]
    let ``emitDelta updates multiple methods`` () =
        let methods = [ "GetValue" , 1; "GetOther", 2 ]
        let _, baseline = createBaselineWithMethods methods
        let updatedModule = createModuleWithMethods [ "GetValue", 10; "GetOther", 20 ] |> TestHelpers.withDebuggableAttribute

        let methodKeys = baseline.MethodTokens |> Map.toList |> List.map fst

        let request =
            {
                IlxDeltaRequest.Baseline = baseline
                UpdatedTypes = [ "Sample.Multi" ]
                // Repeated requests still emit one body and one metadata row per method.
                UpdatedMethods = methodKeys @ List.rev methodKeys @ methodKeys
                UpdatedAccessors = []
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let delta = emitDelta request

        Assert.Equal(2, List.length delta.MethodBodies)
        Assert.Equal(2, List.length delta.UpdatedMethodTokens)
        Assert.Equal<int Set>(Set.ofList [0x06000001; 0x06000002], delta.UpdatedMethodTokens |> Set.ofList)
        Assert.True(delta.MethodBodies |> List.forall (fun body -> body.CodeLength > 0))
        // Updated methods do NOT emit Param rows (matches Roslyn)
        let expectedLog =
            [|
                (TableNames.Module, 0x00000001, EditAndContinueOperation.Default)
                (TableNames.Method, 0x00000001, EditAndContinueOperation.Default)
                (TableNames.Method, 0x00000002, EditAndContinueOperation.Default)
            |]
        Assert.Equal<(TableName * int * EditAndContinueOperation) seq>(expectedLog, delta.EncLog)

        let expectedMap =
            [|
                (TableNames.Module, 0x00000001)
                (TableNames.Method, 0x00000001)
                (TableNames.Method, 0x00000002)
            |]
        Assert.Equal<(TableName * int) seq>(expectedMap, delta.EncMap)

    [<Fact>]
    let ``emitDelta preserves portable PDB documents and sequence points`` () =
        let artifacts = TestHelpers.createBaselineFromModule (TestHelpers.createMethodModule "before")

        try
            let baseline = artifacts.Baseline
            let key = methodKeyByName baseline "Sample.MethodDemo" "GetMessage"
            let request =
                { IlxDeltaRequest.Baseline = baseline
                  UpdatedTypes = [ "Sample.MethodDemo" ]
                  UpdatedMethods = [ key ]
                  UpdatedAccessors = []
                  Module = TestHelpers.createMethodModule "after" |> TestHelpers.withDebuggableAttribute
                  SymbolChanges = None
                  CurrentGeneration = 1
                  PreviousGenerationId = None
                  SynthesizedNames = None
                  EmittedArtifacts = None }

            let delta = emitDelta request
            let pdb = delta.Pdb |> Option.defaultWith (fun () -> failwith "Expected a portable PDB delta.")
            let repeated = (emitDelta request).Pdb |> Option.defaultWith (fun () -> failwith "Expected a repeated portable PDB delta.")
            Assert.Equal<byte>(pdb, repeated)
            use provider = MetadataReaderProvider.FromPortablePdbImage(ImmutableArray.CreateRange pdb)
            let reader = provider.GetMetadataReader()
            let documentHandle = Assert.Single reader.Documents
            let document = reader.GetDocument documentHandle
            Assert.Equal("MethodDemo.fs", reader.GetString document.Name)
            Assert.InRange(MetadataTokens.GetHeapOffset document.Name, 1, reader.GetHeapSize(HeapIndex.Blob) - 1)

            let info = reader.GetMethodDebugInformation(Assert.Single reader.MethodDebugInformation)
            Assert.InRange(MetadataTokens.GetHeapOffset info.SequencePointsBlob, 1, reader.GetHeapSize(HeapIndex.Blob) - 1)
            let point = info.GetSequencePoints() |> Seq.toArray |> Assert.Single
            Assert.Equal(documentHandle, point.Document)
            Assert.Equal(1, point.StartLine)
            Assert.Equal(20, point.EndColumn)
            let expectedToken = 0x31000000 ||| (baseline.MethodTokens[key] &&& 0x00FFFFFF)
            Assert.Equal(expectedToken, MetadataTokens.GetToken(Assert.Single(reader.GetEditAndContinueMapEntries())))
        finally
            File.Delete artifacts.AssemblyPath
            artifacts.PdbPath |> Option.iter File.Delete

    /// Sample.MethodDemo.GetMessage with one debug point in each document, in order.
    let private createMultiDocumentMethodModule (documents: string list) (message: string) =
        let ilg = PrimaryAssemblyILGlobals

        let points =
            documents
            |> List.mapi (fun i name ->
                let line = 10 * (i + 1)
                ILDebugPoint.Create(ILSourceDocument.Create(None, None, None, name), line, 1, line, 20))

        let instrs =
            [
                for i, point in List.indexed points do
                    I_seqpoint point
                    I_ldstr message

                    if i < points.Length - 1 then AI_pop else I_ret
            ]

        let body =
            mkMethodBody (false, [], 2, nonBranchingInstrsToCode instrs, Some points.Head, None)

        let methodDef =
            mkILNonGenericStaticMethod ("GetMessage", ILMemberAccess.Public, [], mkILReturn ilg.typ_String, body)

        let typeDef =
            mkILSimpleClass
                ilg
                ("Sample.MethodDemo",
                 ILTypeDefAccess.Public,
                 mkILMethods [ methodDef ],
                 mkILFields [],
                 emptyILTypeDefs,
                 mkILProperties [],
                 mkILEvents [],
                 emptyILCustomAttrs,
                 ILTypeInit.BeforeField)

        mkILSimpleModule "SampleAssembly" "SampleModule" true (4, 0) false (mkILTypeDefs [ typeDef ]) None None 0 (mkILExportedTypes []) "v4.0.30319"

    /// Each sequence point of a method, as (IL offset, span, document name), resolving document rows
    /// against the reader's own Document table. A row that the table lacks reads as "<no row N>".
    let private documentedPoints (reader: MetadataReader) (info: MethodDebugInformation) =
        [
            for point in info.GetSequencePoints() do
                let row = MetadataTokens.GetRowNumber(DocumentHandle.op_Implicit point.Document)

                let name =
                    if row >= 1 && row <= reader.Documents.Count then
                        reader.GetString (reader.GetDocument point.Document).Name
                    else
                        $"<no row {row}>"

                point.Offset, (point.StartLine, point.StartColumn, point.EndLine, point.EndColumn), name
        ]

    [<Fact>]
    let ``emitDelta writes the documents of a multi-document method into the delta PDB`` () =
        // The edit adds a point in AAA.fs, which sorts before both baseline documents, so the fresh PDB
        // numbers its Document rows differently from the baseline.
        let artifacts =
            TestHelpers.createBaselineFromModule (createMultiDocumentMethodModule [ "MethodDemo.fs"; "Other.fs" ] "before")

        let updated =
            createMultiDocumentMethodModule [ "AAA.fs"; "MethodDemo.fs"; "Other.fs" ] "after"
            |> TestHelpers.withDebuggableAttribute

        // The fresh full compile of the edited module is what the delta must match.
        let fresh = TestHelpers.createBaselineFromModule updated

        try
            let baseline = artifacts.Baseline
            let key = methodKeyByName baseline "Sample.MethodDemo" "GetMessage"

            let request =
                { IlxDeltaRequest.Baseline = baseline
                  UpdatedTypes = [ "Sample.MethodDemo" ]
                  UpdatedMethods = [ key ]
                  UpdatedAccessors = []
                  Module = updated
                  SymbolChanges = None
                  CurrentGeneration = 1
                  PreviousGenerationId = None
                  SynthesizedNames = None
                  EmittedArtifacts = None }

            let pdb = (emitDelta request).Pdb |> Option.defaultWith (fun () -> failwith "Expected a portable PDB delta.")
            use provider = MetadataReaderProvider.FromPortablePdbImage(ImmutableArray.CreateRange pdb)
            let reader = provider.GetMetadataReader()
            let info = reader.GetMethodDebugInformation(Assert.Single reader.MethodDebugInformation)
            Assert.True(info.Document.IsNil, "A method with points in more than one document has a nil Document column.")

            let freshPdb = File.ReadAllBytes(Option.get fresh.PdbPath)
            use freshProvider = MetadataReaderProvider.FromPortablePdbImage(ImmutableArray.CreateRange freshPdb)
            let freshReader = freshProvider.GetMetadataReader()
            let freshRow = MetadataTokens.GetRowNumber(MetadataTokens.EntityHandle(fresh.Baseline.MethodTokens[key]))
            let expected = documentedPoints freshReader (freshReader.GetMethodDebugInformation(MetadataTokens.MethodDebugInformationHandle freshRow))

            Assert.Equal<(int * (int * int * int * int) * string) seq>(expected, documentedPoints reader info)
        finally
            for path in [ artifacts.AssemblyPath; fresh.AssemblyPath ] do
                File.Delete path

            for path in [ artifacts.PdbPath; fresh.PdbPath ] do
                path |> Option.iter File.Delete

    [<Fact>]
    let ``emitDelta adds method metadata rows for new method`` () =
        let baselineArtifacts =
            TestHelpers.createBaselineFromModule (createModuleWithMethods [ "GetValue", 1 ])
        let updatedModule = createModuleWithMethods [ "GetValue", 1; "GetExtra", 5 ] |> TestHelpers.withDebuggableAttribute

        let request =
            {
                IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
                UpdatedTypes = [ "Sample.Multi" ]
                UpdatedMethods = []
                UpdatedAccessors = []
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let delta = emitDelta request

        Assert.Equal(1, List.length delta.MethodBodies)
        let addedToken = Assert.Single(delta.UpdatedMethodTokens)

        let expectedRowId =
            baselineArtifacts.Baseline.Metadata.TableRowCounts.[TableNames.Method.Index] + 1

        Assert.Equal(0x06000000 ||| expectedRowId, addedToken)

        // Roslyn/CLR shape: the AddMethod entry carries the parent TypeDef token and is
        // immediately followed by the new Method row with the Default operation.
        let addMethodIndex =
            delta.EncLog
            |> Array.tryFindIndex (fun (table, _, op) ->
                table = TableNames.TypeDef && op = EditAndContinueOperation.AddMethod)

        match addMethodIndex with
        | None -> failwith "Expected (TypeDef, AddMethod) parent entry in EncLog."
        | Some index ->
            let table, row, op = delta.EncLog.[index + 1]
            Assert.Equal(TableNames.Method, table)
            Assert.Equal(expectedRowId, row)
            Assert.Equal(EditAndContinueOperation.Default, op)

        match delta.UpdatedBaseline with
        | Some updatedBaseline ->
            let addedKey: MethodDefinitionKey =
                { MethodDefinitionKey.DeclaringType = "Sample.Multi"
                  Name = "GetExtra"
                  GenericArity = 0
                  ParameterTypes = []
                  ReturnType = PrimaryAssemblyILGlobals.typ_Int32 }

            Assert.True(updatedBaseline.MethodTokens.ContainsKey addedKey, "Updated baseline missing added method token.")
            Assert.Equal(addedToken, updatedBaseline.MethodTokens[addedKey])
        | None ->
            Assert.True(false, "Updated baseline missing.")

    [<Fact>]
    let ``emitDelta adds parameter metadata rows for new method`` () =
        let baselineArtifacts =
            TestHelpers.createBaselineFromModule (createModuleWithMethods [ "GetValue", 1 ])
        let updatedModule = createModuleWithParameterizedMethod 0 false |> TestHelpers.withDebuggableAttribute

        let request =
            {
                IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
                UpdatedTypes = [ "Sample.Multi" ]
                UpdatedMethods = []
                UpdatedAccessors = []
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let delta = emitDelta request

        Assert.Equal(1, List.length delta.MethodBodies)
        let addedToken = Assert.Single(delta.UpdatedMethodTokens)
        Assert.True(addedToken <> 0, "Added method token missing.")

        // Roslyn/CLR shape: each added parameter logs the PARENT MethodDef tagged
        // AddParameter immediately followed by the Param row with Default. Return-parameter
        // rows are NOT synthesized (Roslyn parity): only real parameters get rows.
        let paramRows =
            delta.EncLog
            |> Array.filter (fun (table, _, _) -> table = TableNames.Param)

        Assert.Equal(2, paramRows.Length)

        let baselineParamCount = baselineArtifacts.Baseline.Metadata.TableRowCounts.[TableNames.Param.Index]
        let expectedParamRows = [ baselineParamCount + 1; baselineParamCount + 2 ]

        let actualRows =
            paramRows
            |> Array.map (fun (_, row, op) ->
                Assert.Equal(EditAndContinueOperation.Default, op)
                row)
            |> Array.sort
            |> Array.toList

        Assert.Equal<int list>(expectedParamRows, actualRows)

        let addParameterParents =
            delta.EncLog
            |> Array.filter (fun (table, _, op) ->
                table = TableNames.Method && op = EditAndContinueOperation.AddParameter)

        Assert.Equal(2, addParameterParents.Length)

    [<Fact>]
    let ``emitDelta chains added method parameter rows into generation 2`` () =
        let baselineArtifacts =
            TestHelpers.createBaselineFromModule (createModuleWithMethods [ "GetValue", 1 ])

        let generation1 =
            emitDelta
                {
                    IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
                    UpdatedTypes = [ "Sample.Multi" ]
                    UpdatedMethods = []
                    UpdatedAccessors = []
                    Module = createModuleWithParameterizedMethod 0 false |> TestHelpers.withDebuggableAttribute
                    SymbolChanges = None
                    CurrentGeneration = 1
                    PreviousGenerationId = None
                    SynthesizedNames = None
                    EmittedArtifacts = None
                }

        let baseline2 = generation1.UpdatedBaseline |> Option.get
        let addedMethodKey =
            baseline2.MethodTokens
            |> Map.toSeq
            |> Seq.map fst
            |> Seq.find (fun key -> key.Name = "SumValues")

        let addedParameterRows =
            baseline2.MetadataHandles.ParameterHandles
            |> Map.toSeq
            |> Seq.filter (fun (key, _) -> key.Method = addedMethodKey)
            |> Seq.map (fun (key, handles) -> key.SequenceNumber, handles.RowId)
            |> Seq.sortBy fst
            |> Seq.toList

        let baselineParamCount =
            baselineArtifacts.Baseline.Metadata.TableRowCounts.[TableNames.Param.Index]

        Assert.Equal<(int * int option) list>(
            [ 1, Some(baselineParamCount + 1); 2, Some(baselineParamCount + 2) ],
            addedParameterRows
        )

        let generation2 =
            emitDelta
                {
                    IlxDeltaRequest.Baseline = baseline2
                    UpdatedTypes = []
                    UpdatedMethods = [ addedMethodKey ]
                    UpdatedAccessors = []
                    Module = createModuleWithParameterizedMethod 1 false |> TestHelpers.withDebuggableAttribute
                    SymbolChanges = None
                    CurrentGeneration = 2
                    PreviousGenerationId = Some generation1.GenerationId
                    SynthesizedNames = None
                    EmittedArtifacts = None
                }

        Assert.DoesNotContain(generation2.EncMap, fun (table, _) -> table = TableNames.Param)

        let baseline3 = generation2.UpdatedBaseline |> Option.get
        let chainedParameterRows =
            baseline3.MetadataHandles.ParameterHandles
            |> Map.toSeq
            |> Seq.filter (fun (key, _) -> key.Method = addedMethodKey)
            |> Seq.map (fun (key, handles) -> key.SequenceNumber, handles.RowId)
            |> Seq.sortBy fst
            |> Seq.toList

        Assert.Equal<(int * int option) list>(addedParameterRows, chainedParameterRows)

    [<Fact>]
    let ``emitDelta fails closed when an added parameter needs unsupported metadata rows`` () =
        let baselineArtifacts =
            TestHelpers.createBaselineFromModule (createModuleWithMethods [ "GetValue", 1 ])

        let request =
            {
                IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
                UpdatedTypes = [ "Sample.Multi" ]
                UpdatedMethods = []
                UpdatedAccessors = []
                Module = createModuleWithParameterizedMethod 0 true |> TestHelpers.withDebuggableAttribute
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let error =
            Assert.Throws<HotReloadUnsupportedEditException>(fun () -> emitDelta request |> ignore)

        Assert.Contains("parameter 1 has custom attributes", error.Message)

    /// Updated methods do NOT synthesize Param rows - baseline already has them (matches Roslyn)
    [<Fact>]
    let ``emitDelta does not add param row for updated parameterless method`` () =
        let originalMessage = "Hello baseline"
        let updatedMessage = "Hello updated"
        let baselineModule = TestHelpers.createMethodModule originalMessage
        let baselineArtifacts = TestHelpers.createBaselineFromModule baselineModule

        let updatedModule = TestHelpers.createMethodModule updatedMessage |> TestHelpers.withDebuggableAttribute

        let methodKey =
            TestHelpers.methodKey "Sample.MethodDemo" "GetMessage" [] PrimaryAssemblyILGlobals.typ_String

        let request =
            { IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
              UpdatedTypes = [ "Sample.MethodDemo" ]
              UpdatedMethods = [ methodKey ]
              UpdatedAccessors = []
              Module = updatedModule
              SymbolChanges = None
              CurrentGeneration = 1
              PreviousGenerationId = None
              SynthesizedNames = None
              EmittedArtifacts = None }

        let delta = emitDelta request

        use deltaProvider = MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange delta.Metadata)
        let reader = deltaProvider.GetMetadataReader()

        Assert.Equal(1, reader.GetTableRowCount(toTableIndex TableNames.Method))
        // Updated methods should NOT have Param rows in delta - baseline has them
        Assert.Equal(0, reader.GetTableRowCount(toTableIndex TableNames.Param))

        // EncLog/EncMap should NOT have Param entries for updated methods
        let hasParamAdd =
            delta.EncLog
            |> Array.exists (fun (table, _, _) -> table = TableNames.Param)
        Assert.False(hasParamAdd, "Updated method should not have Param EncLog entry.")

    /// Updated methods have no Param rows in delta - param table is empty
    [<Fact>]
    let ``emitDelta param table is empty for updated method`` () =
        let baselineArtifacts = TestHelpers.createBaselineFromModule (TestHelpers.createMethodModule "Hello baseline")
        let updatedModule = TestHelpers.createMethodModule "Hello updated" |> TestHelpers.withDebuggableAttribute

        let methodKey =
            TestHelpers.methodKey "Sample.MethodDemo" "GetMessage" [] PrimaryAssemblyILGlobals.typ_String

        let request =
            { IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
              UpdatedTypes = [ "Sample.MethodDemo" ]
              UpdatedMethods = [ methodKey ]
              UpdatedAccessors = []
              Module = updatedModule
              SymbolChanges = None
              CurrentGeneration = 1
              PreviousGenerationId = None
              SynthesizedNames = None
              EmittedArtifacts = None }

        let delta = emitDelta request

        use deltaProvider = MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange delta.Metadata)
        let reader = deltaProvider.GetMetadataReader()

        // Updated method should have no Param rows in delta (baseline has them)
        let paramTableCount = reader.GetTableRowCount(toTableIndex TableNames.Param)
        Assert.Equal(0, paramTableCount)

    [<Fact>]
    let ``emitDelta fails closed when an accessor has no property or event association`` () =
        let baselineArtifacts =
            TestHelpers.createBaselineFromModule (TestHelpers.createPropertyHostBaselineModule ())

        let methodKey =
            TestHelpers.methodKey "Sample.PropertyDemo" "GetBaseline" [] PrimaryAssemblyILGlobals.typ_String

        let accessorUpdate =
            TestHelpers.mkAccessorUpdate "Sample.PropertyDemo" (SymbolMemberKind.PropertyGet "Message") methodKey

        let request =
            {
                IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
                UpdatedTypes = [ "Sample.PropertyDemo" ]
                UpdatedMethods = []
                UpdatedAccessors = [ accessorUpdate ]
                Module = TestHelpers.createPropertyHostBaselineModule () |> TestHelpers.withDebuggableAttribute
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let error =
            Assert.Throws<HotReloadUnsupportedEditException>(fun () -> emitDelta request |> ignore)

        Assert.Contains("Unable to resolve updated accessor", error.Message)

    [<Fact>]
    let ``emitDelta adds property metadata rows for new property`` () =
        let baselineArtifacts =
            TestHelpers.createBaselineFromModule (TestHelpers.createPropertyHostBaselineModule ())
        let updatedModule = TestHelpers.createPropertyModule "Property addition message" |> TestHelpers.withDebuggableAttribute

        let getterKey =
            TestHelpers.methodKey "Sample.PropertyDemo" "get_Message" [] PrimaryAssemblyILGlobals.typ_String

        let accessorUpdate =
            TestHelpers.mkAccessorUpdate "Sample.PropertyDemo" (SymbolMemberKind.PropertyGet "Message") getterKey

        let request =
            {
                IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
                UpdatedTypes = [ "Sample.PropertyDemo" ]
                UpdatedMethods = []
                UpdatedAccessors = [ accessorUpdate ]
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let delta = emitDelta request

        let baselinePropertyCount = baselineArtifacts.Baseline.Metadata.TableRowCounts.[TableNames.Property.Index]

        let propertyAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.Property && op = EditAndContinueOperation.Default)

        let propertyMapAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.PropertyMap && op = EditAndContinueOperation.AddProperty)

        let semanticsAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.MethodSemantics && op = EditAndContinueOperation.Default)

        Assert.Single propertyAdds |> ignore
        Assert.Single propertyMapAdds |> ignore
        Assert.Single semanticsAdds |> ignore

        let propertyRowId =
            propertyAdds
            |> Array.exactlyOne
            |> fun (_, row, _) -> row

        Assert.Equal(baselinePropertyCount + 1, propertyRowId)

        match delta.UpdatedBaseline with
        | Some updatedBaseline ->
            let propertyKey: PropertyDefinitionKey =
                { PropertyDefinitionKey.DeclaringType = "Sample.PropertyDemo"
                  Name = "Message"
                  PropertyType = PrimaryAssemblyILGlobals.typ_String
                  IndexParameterTypes = [] }

            Assert.True(updatedBaseline.PropertyTokens.ContainsKey propertyKey, "Updated baseline missing property token.")
            Assert.True(updatedBaseline.PropertyMapEntries.ContainsKey "Sample.PropertyDemo", "Updated baseline missing property map entry.")
        | None ->
            Assert.True(false, "Updated baseline missing.")

    [<Fact>]
    let ``emitDelta adds event metadata rows for new event`` () =
        let baselineArtifacts =
            TestHelpers.createBaselineFromModule (TestHelpers.createEventHostBaselineModule ())
        let updatedModule = TestHelpers.createEventModule "Event addition payload" |> TestHelpers.withDebuggableAttribute

        let addKey =
            TestHelpers.methodKey "Sample.EventDemo" "add_OnChanged" [ PrimaryAssemblyILGlobals.typ_Object ] ILType.Void

        let accessorUpdate =
            TestHelpers.mkAccessorUpdate "Sample.EventDemo" (SymbolMemberKind.EventAdd "OnChanged") addKey

        let request =
            {
                IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
                UpdatedTypes = [ "Sample.EventDemo" ]
                UpdatedMethods = []
                UpdatedAccessors = [ accessorUpdate ]
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let delta = emitDelta request

        let baselineEventCount = baselineArtifacts.Baseline.Metadata.TableRowCounts.[TableNames.Event.Index]

        let eventAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.Event && op = EditAndContinueOperation.Default)

        let eventMapAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.EventMap && op = EditAndContinueOperation.AddEvent)

        let semanticsAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.MethodSemantics && op = EditAndContinueOperation.Default)

        Assert.Single eventAdds |> ignore
        Assert.Single eventMapAdds |> ignore
        // MethodSemantics rows are derived from the fresh compile's accessor
        // relationships: an event binds BOTH its adder and remover (C# parity).
        Assert.Equal(2, semanticsAdds.Length)

        let eventRowId =
            eventAdds
            |> Array.exactlyOne
            |> fun (_, row, _) -> row

        Assert.Equal(baselineEventCount + 1, eventRowId)

        match delta.UpdatedBaseline with
        | Some updatedBaseline ->
            let eventKey: EventDefinitionKey =
                { EventDefinitionKey.DeclaringType = "Sample.EventDemo"
                  Name = "OnChanged"
                  EventType = Some PrimaryAssemblyILGlobals.typ_Object }

            Assert.True(updatedBaseline.EventTokens.ContainsKey eventKey, "Updated baseline missing event token.")
            Assert.True(updatedBaseline.EventMapEntries.ContainsKey "Sample.EventDemo", "Updated baseline missing event map entry.")
        | None ->
            Assert.True(false, "Updated baseline missing.")

    [<Fact>]
    let ``emitDelta adds property method semantics when PropertyMap already exists`` () =
        let baselineArtifacts =
            TestHelpers.createBaselineFromModule (createModuleWithProperties [ "Message" ])

        let updatedModule =
            createModuleWithProperties [ "Message"; "Secondary" ]
            |> TestHelpers.withDebuggableAttribute

        let getterKey =
            TestHelpers.methodKey "Sample.PropertyDemo" "get_Secondary" [] PrimaryAssemblyILGlobals.typ_String

        let accessorUpdate =
            TestHelpers.mkAccessorUpdate "Sample.PropertyDemo" (SymbolMemberKind.PropertyGet "Secondary") getterKey

        let request =
            { IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
              UpdatedTypes = [ "Sample.PropertyDemo" ]
              UpdatedMethods = []
              UpdatedAccessors = [ accessorUpdate ]
              Module = updatedModule
              SymbolChanges = None
              CurrentGeneration = 1
              PreviousGenerationId = None
              SynthesizedNames = None
              EmittedArtifacts = None }

        let delta = emitDelta request

        let propertyAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.Property && op = EditAndContinueOperation.Default)

        // The AddProperty PARENT entry references the EXISTING baseline PropertyMap row;
        // no NEW PropertyMap row (Default entry) may be emitted when the map already exists.
        let propertyMapParentAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.PropertyMap && op = EditAndContinueOperation.AddProperty)

        let propertyMapRowAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.PropertyMap && op = EditAndContinueOperation.Default)

        let semanticsAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.MethodSemantics && op = EditAndContinueOperation.Default)

        Assert.Single propertyAdds |> ignore
        Assert.Single propertyMapParentAdds |> ignore
        Assert.Empty propertyMapRowAdds
        Assert.Single semanticsAdds |> ignore

    [<Fact>]
    let ``emitDelta adds event method semantics when EventMap already exists`` () =
        let baselineArtifacts =
            TestHelpers.createBaselineFromModule (createModuleWithEvents [ "OnChanged" ])

        let updatedModule =
            createModuleWithEvents [ "OnChanged"; "OnUpdated" ]
            |> TestHelpers.withDebuggableAttribute

        let addKey =
            TestHelpers.methodKey "Sample.EventDemo" "add_OnUpdated" [ PrimaryAssemblyILGlobals.typ_Object ] ILType.Void

        let accessorUpdate =
            TestHelpers.mkAccessorUpdate "Sample.EventDemo" (SymbolMemberKind.EventAdd "OnUpdated") addKey

        let request =
            { IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
              UpdatedTypes = [ "Sample.EventDemo" ]
              UpdatedMethods = []
              UpdatedAccessors = [ accessorUpdate ]
              Module = updatedModule
              SymbolChanges = None
              CurrentGeneration = 1
              PreviousGenerationId = None
              SynthesizedNames = None
              EmittedArtifacts = None }

        let delta = emitDelta request

        let eventAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.Event && op = EditAndContinueOperation.Default)

        // The AddEvent PARENT entry references the EXISTING baseline EventMap row; no NEW
        // EventMap row (Default entry) may be emitted when the map already exists.
        let eventMapParentAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.EventMap && op = EditAndContinueOperation.AddEvent)

        let eventMapRowAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.EventMap && op = EditAndContinueOperation.Default)

        let semanticsAdds =
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.MethodSemantics && op = EditAndContinueOperation.Default)

        Assert.Single eventAdds |> ignore
        Assert.Single eventMapParentAdds |> ignore
        Assert.Empty eventMapRowAdds
        // Adder + remover semantics rows, derived from the fresh accessor relationships.
        Assert.Equal(2, semanticsAdds.Length)

    [<Fact>]
    let ``emitDelta metadata validates with mdv`` () =
        let baselineArtifacts = TestHelpers.createBaselineFromModule (createModule 42)
        let baseline = baselineArtifacts.Baseline
        let updatedModule = createModule 43 |> TestHelpers.withDebuggableAttribute
        let request =
            {
                IlxDeltaRequest.Baseline = baseline
                UpdatedTypes = [ "Sample.Type" ]
                UpdatedMethods = [ methodKey baseline "GetValue" ]
                UpdatedAccessors = []
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let delta = emitDelta request

        Assert.NotEmpty(delta.Metadata)
        Assert.NotEmpty(delta.IL)
        Assert.Single(delta.MethodBodies) |> ignore
        Assert.NotEqual(System.Guid.Empty, delta.GenerationId)
        Assert.Equal(System.Guid.Empty, delta.BaseGenerationId)

        let tempMeta = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".meta")
        let tempIl = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".il")
        try
            File.WriteAllBytes(tempMeta, delta.Metadata)
            File.WriteAllBytes(tempIl, delta.IL)

            let arg = $"\"{baselineArtifacts.AssemblyPath}\" \"/g:{tempMeta};{tempIl}\" /stats+ /md+ /il+"
            match tryRunMdv arg with
            | ValueSome(0, stdout, stderr) ->
                printfn "%s" stdout
                Assert.DoesNotContain("<bad metadata>", stdout)
                Assert.True(String.IsNullOrWhiteSpace stderr, $"mdv reported errors: {stderr}")
            | ValueSome(code, _, stderr) ->
                Assert.True(false, $"mdv validation failed with exit code {code}. stderr: {stderr}")
            | ValueNone -> Assert.Skip("metadata-tools (mdv) CLI not found on PATH.")
        finally
            if File.Exists(tempMeta) then File.Delete(tempMeta)
            if File.Exists(tempIl) then File.Delete(tempIl)

    [<FactForNETCOREAPP>]
    let ``emitDelta applies an updated method through the runtime`` () =
#if NETCOREAPP
        Assert.SkipUnless(MetadataUpdater.IsSupported, "Set DOTNET_MODIFIABLE_ASSEMBLIES=debug to enable runtime updates.")
        let baselineArtifacts = TestHelpers.createBaselineFromModule (createModule 42)
        let baseline = baselineArtifacts.Baseline
        let request =
            {
                IlxDeltaRequest.Baseline = baseline
                UpdatedTypes = [ "Sample.Type" ]
                UpdatedMethods = [ methodKey baseline "GetValue" ]
                UpdatedAccessors = []
                Module = createModule 43 |> TestHelpers.withDebuggableAttribute
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let assembly = Assembly.Load(File.ReadAllBytes baselineArtifacts.AssemblyPath)
        let method = assembly.GetType("Sample.Type").GetMethod("GetValue")
        Assert.Equal(42, method.Invoke(null, [||]) :?> int)

        let delta = emitDelta request
        let pdb = delta.Pdb |> Option.defaultValue [||]
        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata, delta.IL, pdb)

        Assert.Equal(43, method.Invoke(null, [||]) :?> int)
#else
        ()
#endif

    /// Builds the distinct return conventions that share a Task<int> method signature.
    let private createRuntimeAsyncModule isAsync value =
        let ilg = PrimaryAssemblyILGlobals
        let taskRef = mkILTyRef(ilg.typ_Int32.TypeRef.Scope, "System.Threading.Tasks.Task`1")
        let taskType = mkILBoxedType (mkILTySpec(taskRef, [ ilg.typ_Int32 ]))
        let instructions =
            if isAsync then [ AI_ldc(DT_I4, ILConst.I4 value); I_ret ]
            else [ AI_ldnull; I_ret ]
        let body = mkMethodBody (false, [], 1, nonBranchingInstrsToCode instructions, None, None)
        let methodDef =
            mkILNonGenericStaticMethod ("GetValue", ILMemberAccess.Public, [], mkILReturn taskType, body)
            |> fun methodDef -> methodDef.WithAsync(isAsync)
        let moduleDef = createModule value
        { moduleDef with
            TypeDefs =
                moduleDef.TypeDefs.AsList()
                |> List.map (fun typeDef -> typeDef.With(methods = mkILMethods [ methodDef ]))
                |> mkILTypeDefs }

    /// Uses the same method identity for both return conventions.
    let private runtimeAsyncRequest (baseline: FSharpEmitBaseline) isAsync value =
        { IlxDeltaRequest.Baseline = baseline
          UpdatedTypes = [ "Sample.Type" ]
          UpdatedMethods = baseline.MethodTokens |> Map.toList |> List.map fst
          UpdatedAccessors = []
          Module = createRuntimeAsyncModule isAsync value |> TestHelpers.withDebuggableAttribute
          SymbolChanges = None
          CurrentGeneration = 1
          PreviousGenerationId = None
          SynthesizedNames = None
          EmittedArtifacts = None }

    [<Theory>]
    [<InlineData(false, true)>]
    [<InlineData(true, false)>]
    let ``emitDelta rejects runtime async implementation flag transitions`` (baselineAsync, updatedAsync) =
        let artifacts = TestHelpers.createBaselineFromModule (createRuntimeAsyncModule baselineAsync 42)
        let request = runtimeAsyncRequest artifacts.Baseline updatedAsync 43
        let error = Assert.Throws<HotReloadUnsupportedEditException>(fun () -> emitDelta request |> ignore)
        Assert.Contains("runtime-async", error.Message)
        Assert.Contains("GetValue", error.Message)

    [<Theory>]
    [<InlineData(false, true)>]
    [<InlineData(true, false)>]
    let ``emitDelta rejects runtime async transitions on delta-added methods`` (baselineAsync, updatedAsync) =
        let moduleDef = createRuntimeAsyncModule baselineAsync 42
        let emptyModule =
            { moduleDef with
                TypeDefs =
                    moduleDef.TypeDefs.AsList()
                    |> List.map (fun typeDef -> typeDef.With(methods = mkILMethods []))
                    |> mkILTypeDefs }
        let artifacts = TestHelpers.createBaselineFromModule emptyModule
        let firstDelta = emitDelta (runtimeAsyncRequest artifacts.Baseline baselineAsync 42)
        let nextBaseline = firstDelta.UpdatedBaseline.Value
        let request =
            { runtimeAsyncRequest nextBaseline updatedAsync 43 with
                CurrentGeneration = 2
                PreviousGenerationId = Some firstDelta.GenerationId }
        let error = Assert.Throws<HotReloadUnsupportedEditException>(fun () -> emitDelta request |> ignore)
        Assert.Contains("runtime-async", error.Message)

    [<Fact>]
    let ``emitDelta preserves runtime async flags in metadata`` () =
        let artifacts = TestHelpers.createBaselineFromModule (createRuntimeAsyncModule true 42)
        let delta = emitDelta (runtimeAsyncRequest artifacts.Baseline true 43)
        use provider = MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange delta.Metadata)
        let reader = provider.GetMetadataReader()
        let row = reader.GetMethodDefinition(Assert.Single(reader.MethodDefinitions))
        Assert.Equal(0x2000, int row.ImplAttributes &&& 0x2000)

    [<FactForNETCOREAPP>]
    let ``emitDelta preserves runtime async flags for body updates`` () =
#if NETCOREAPP
        Assert.SkipUnless(MetadataUpdater.IsSupported, "Set DOTNET_MODIFIABLE_ASSEMBLIES=debug to enable runtime updates.")
        Assert.SkipUnless(Enum.IsDefined(typeof<MethodImplAttributes>, "Async"), "The runtime must expose MethodImplAttributes.Async.")
        Assert.SkipUnless(isNull (Type.GetType("Mono.Runtime")), "This runtime-async update test requires CoreCLR.")
        let artifacts = TestHelpers.createBaselineFromModule (createRuntimeAsyncModule true 42)
        let assembly = Assembly.Load(File.ReadAllBytes artifacts.AssemblyPath)
        let method = assembly.GetType("Sample.Type").GetMethod("GetValue")
        let invoke () = (method.Invoke(null, [||]) :?> System.Threading.Tasks.Task<int>).GetAwaiter().GetResult()
        Assert.Equal(42, invoke ())

        let delta = emitDelta (runtimeAsyncRequest artifacts.Baseline true 43)
        let pdb = delta.Pdb |> Option.defaultValue [||]
        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata, delta.IL, pdb)
        Assert.Equal(43, invoke ())
#else
        ()
#endif

    [<Fact>]
    let ``emitDelta method body reflects updated IL`` () =
        let _, baseline = createBaseline ()
        let updatedModule = createModule 100 |> TestHelpers.withDebuggableAttribute
        let request =
            {
                IlxDeltaRequest.Baseline = baseline
                UpdatedTypes = [ "Sample.Type" ]
                UpdatedMethods = [ methodKey baseline "GetValue" ]
                UpdatedAccessors = []
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let delta = emitDelta request

        let bodyInfo = Assert.Single(delta.MethodBodies)
        let instructionStart = bodyInfo.CodeOffset + 12
        let ilBytes = delta.IL.AsSpan().Slice(instructionStart, bodyInfo.CodeLength).ToArray()
        Assert.Collection<byte>(
            ilBytes,
            (fun opcode -> Assert.Equal<byte>(0x1Fuy, opcode)),
            (fun operand -> Assert.Equal<byte>(0x64uy, operand)),
            (fun ret -> Assert.Equal<byte>(0x2Auy, ret))
        )

    [<Fact>]
    let ``emitDelta reuses MemberRef tokens for unchanged external call`` () =
        let baselineArtifacts = TestHelpers.createBaselineFromModule (createConsoleCallModule false)
        let updatedModule = createConsoleCallModule false |> TestHelpers.withDebuggableAttribute

        let methodKey = TestHelpers.methodKeyByName baselineArtifacts.Baseline "Sample.ConsoleDemo" "Log"

        let request : IlxDeltaRequest =
            {
                Baseline = baselineArtifacts.Baseline
                UpdatedTypes = [ "Sample.ConsoleDemo" ]
                UpdatedMethods = [ methodKey ]
                UpdatedAccessors = []
                Module = updatedModule
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let delta = emitDelta request

        use deltaProvider = MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange delta.Metadata)
        let deltaReader = deltaProvider.GetMetadataReader()

        Assert.Equal(0, deltaReader.GetTableRowCount(toTableIndex TableNames.MemberRef))
        Assert.Equal(0, deltaReader.GetTableRowCount(toTableIndex TableNames.TypeRef))

        // Read baseline call token directly from the emitted IL
        use peReader = new PEReader(File.OpenRead(baselineArtifacts.AssemblyPath))
        let baselineReader = peReader.GetMetadataReader()
        let baselineMethodToken = baselineArtifacts.Baseline.MethodTokens[methodKey]
        let baselineMethodHandle = MetadataTokens.MethodDefinitionHandle baselineMethodToken
        let baselineMethodDef = baselineReader.GetMethodDefinition baselineMethodHandle
        let baselineBody = peReader.GetMethodBody(baselineMethodDef.RelativeVirtualAddress)
        let baselineIl = baselineBody.GetILBytes()
        let baselineCallToken = readCallOperand (ReadOnlySpan<byte>(baselineIl))

        let bodyInfo = Assert.Single(delta.MethodBodies)
        let instructionStart = bodyInfo.CodeOffset + 12
        let deltaIl = delta.IL.AsSpan().Slice(instructionStart, bodyInfo.CodeLength).ToArray()
        let deltaCallToken = readCallOperand (ReadOnlySpan<byte>(deltaIl))

        if baselineCallToken <> deltaCallToken then
            printfn "[memberref-reuse-debug] baselinePath=%s" baselineArtifacts.AssemblyPath
            printfn "[memberref-reuse-debug] baselineCallToken=0x%08X deltaCallToken=0x%08X" baselineCallToken deltaCallToken
            printfn "[memberref-reuse-debug] delta IL bytes: %A" deltaIl
            let dumpDir = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-memberref-" + System.Guid.NewGuid().ToString("N"))
            Directory.CreateDirectory(dumpDir) |> ignore
            let mdPath = Path.Combine(dumpDir, "metadata.bin")
            let ilPath = Path.Combine(dumpDir, "il.bin")
            File.WriteAllBytes(mdPath, delta.Metadata)
            File.WriteAllBytes(ilPath, delta.IL)
            printfn "[memberref-reuse-debug] dumped delta to %s" dumpDir
            printfn "[memberref-reuse-debug] mdv command:"
            printfn "  cd metadata-tools && ../fsharp/.dotnet/dotnet run --project src/mdv/mdv.csproj --framework net10.0 -- %s \"/g:%s;%s\" /stats+ /md+ /il+" baselineArtifacts.AssemblyPath mdPath ilPath
        Assert.Equal(baselineCallToken, deltaCallToken)

    [<Fact>]
    let ``emitDelta chains added AssemblyRef and TypeRef tokens across generations`` () =
        let baselineArtifacts =
            TestHelpers.createBaselineFromModule (createModuleWithOptionalExternalCall false)

        let updatedMethod =
            TestHelpers.methodKeyByName baselineArtifacts.Baseline "Sample.ExternalDemo" "ReadExternal"

        let generation1 =
            emitDelta
                {
                    IlxDeltaRequest.Baseline = baselineArtifacts.Baseline
                    UpdatedTypes = []
                    UpdatedMethods = [ updatedMethod ]
                    UpdatedAccessors = []
                    Module = createModuleWithOptionalExternalCall true |> TestHelpers.withDebuggableAttribute
                    SymbolChanges = None
                    CurrentGeneration = 1
                    PreviousGenerationId = None
                    SynthesizedNames = None
                    EmittedArtifacts = None
                }

        use generation1Provider =
            MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange generation1.Metadata)

        let generation1Reader = generation1Provider.GetMetadataReader()
        Assert.Equal(1, generation1Reader.GetTableRowCount(toTableIndex TableNames.AssemblyRef))
        Assert.Equal(1, generation1Reader.GetTableRowCount(toTableIndex TableNames.TypeRef))

        let baseline2 = generation1.UpdatedBaseline |> Option.get
        let externalAssemblyKey =
            baseline2.AssemblyReferenceTokens
            |> Map.toSeq
            |> Seq.map fst
            |> Seq.find (fun key -> key.Name = "External.Library")

        Assert.True(baseline2.AssemblyReferenceTokens.ContainsKey externalAssemblyKey)

        let externalTypeKey =
            {
                TypeReferenceKey.Scope = TypeReferenceScope.Assembly externalAssemblyKey
                Namespace = "External"
                Name = "Widget"
            }

        Assert.True(baseline2.TypeReferenceTokens.ContainsKey externalTypeKey)

        let generation2 =
            emitDelta
                {
                    IlxDeltaRequest.Baseline = baseline2
                    UpdatedTypes = []
                    UpdatedMethods = [ updatedMethod ]
                    UpdatedAccessors = []
                    Module = createModuleWithOptionalExternalCall true |> TestHelpers.withDebuggableAttribute
                    SymbolChanges = None
                    CurrentGeneration = 2
                    PreviousGenerationId = Some generation1.GenerationId
                    SynthesizedNames = None
                    EmittedArtifacts = None
                }

        use generation2Provider =
            MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange generation2.Metadata)

        let generation2Reader = generation2Provider.GetMetadataReader()
        Assert.Equal(0, generation2Reader.GetTableRowCount(toTableIndex TableNames.AssemblyRef))
        Assert.Equal(0, generation2Reader.GetTableRowCount(toTableIndex TableNames.TypeRef))
        Assert.Equal(0, generation2Reader.GetTableRowCount(toTableIndex TableNames.MemberRef))

    [<Fact>]
    let ``baseline keeps duplicate simple assembly names with distinct identities`` () =
        let baselineArtifacts =
            TestHelpers.createBaselineFromModule (createModuleWithDuplicateNamedAssemblyRefs ())

        let matchingKeys =
            baselineArtifacts.Baseline.AssemblyReferenceTokens
            |> Map.toSeq
            |> Seq.map fst
            |> Seq.filter (fun key -> key.Name = "External.Library")
            |> Seq.toArray

        Assert.Equal(2, matchingKeys.Length)
        Assert.Equal<int list>([ 1; 2 ], matchingKeys |> Array.map (fun key -> key.MajorVersion) |> Array.sort |> Array.toList)

    [<Fact>]
    let ``emitDelta reuses StandAloneSig token when locals unchanged`` () =
        let baselineModule =
            createLocalsModule
                [ PrimaryAssemblyILGlobals.typ_Int32 ]
                [| AI_ldc(DT_I4, ILConst.I4 5); I_ret |]

        let updatedModule =
            createLocalsModule
                [ PrimaryAssemblyILGlobals.typ_Int32 ]
                [| AI_ldc(DT_I4, ILConst.I4 7); I_ret |]
            |> TestHelpers.withDebuggableAttribute

        let baselineArtifacts = TestHelpers.createBaselineFromModule baselineModule
        let methodKey = TestHelpers.methodKeyByName baselineArtifacts.Baseline "Sample.LocalsDemo" "Compute"

        let _baselineLocalSigToken, baselineSigBytes =
            use peReader = new PEReader(File.OpenRead(baselineArtifacts.AssemblyPath))
            let methodToken = baselineArtifacts.Baseline.MethodTokens[methodKey]
            let methodHandle = MetadataTokens.MethodDefinitionHandle methodToken
            let reader = peReader.GetMetadataReader()
            let methodDef = reader.GetMethodDefinition methodHandle
            let body = peReader.GetMethodBody(methodDef.RelativeVirtualAddress)
            let sigHandle = body.LocalSignature
            Assert.False(sigHandle.IsNil, "Baseline method is expected to carry a local signature.")
            let sigToken = MetadataTokens.GetToken(EntityHandle.op_Implicit sigHandle)
            let sigBytes =
                let standalone = reader.GetStandaloneSignature sigHandle
                reader.GetBlobBytes standalone.Signature
            sigToken, sigBytes

        let request : IlxDeltaRequest =
            { Baseline = baselineArtifacts.Baseline
              UpdatedTypes = [ "Sample.LocalsDemo" ]
              UpdatedMethods = [ methodKey ]
              UpdatedAccessors = []
              Module = updatedModule
              SymbolChanges = None
              CurrentGeneration = 1
              PreviousGenerationId = None
              SynthesizedNames = None
              EmittedArtifacts = None }

        let delta = emitDelta request

        use deltaProvider = MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange delta.Metadata)
        let deltaReader = deltaProvider.GetMetadataReader()

        Assert.Equal(1, deltaReader.GetTableRowCount(toTableIndex TableNames.StandAloneSig))
        let bodyInfo = Assert.Single(delta.MethodBodies)
        // Delta token should be baseline row count + 1 (cumulative numbering)
        let baselineStandAloneSigCount =
            baselineArtifacts.Baseline.Metadata.TableRowCounts.[TableNames.StandAloneSig.Index]
        let expectedRowId = baselineStandAloneSigCount + 1
        let expectedToken = 0x11000000 ||| expectedRowId
        Assert.Equal(expectedToken, bodyInfo.LocalSignatureToken)
        let signatureBlob = Assert.Single(delta.StandaloneSignatures)
        Assert.Equal<byte>(baselineSigBytes, signatureBlob.Blob)

    [<Fact>]
    let ``emitDelta adds new StandAloneSig and header token when locals change`` () =
        let baselineModule =
            createLocalsModule
                [ PrimaryAssemblyILGlobals.typ_Int32 ]
                [| AI_ldc(DT_I4, ILConst.I4 5); I_ret |]

        let updatedModule =
            createLocalsModule
                [ PrimaryAssemblyILGlobals.typ_Int32; PrimaryAssemblyILGlobals.typ_Int32 ]
                [| AI_ldc(DT_I4, ILConst.I4 1)
                   I_stloc 0us
                   AI_ldc(DT_I4, ILConst.I4 2)
                   I_stloc 1us
                   I_ldloc 0us
                   I_ldloc 1us
                   AI_add
                   I_ret |]
            |> TestHelpers.withDebuggableAttribute

        let baselineArtifacts = TestHelpers.createBaselineFromModule baselineModule
        let methodKey = TestHelpers.methodKeyByName baselineArtifacts.Baseline "Sample.LocalsDemo" "Compute"

        let _baselineStandaloneCount, baselineSigBytes =
            use peReader = new PEReader(File.OpenRead(baselineArtifacts.AssemblyPath))
            let reader = peReader.GetMetadataReader()
            let count = reader.GetTableRowCount(toTableIndex TableNames.StandAloneSig)
            let methodHandle = MetadataTokens.MethodDefinitionHandle(baselineArtifacts.Baseline.MethodTokens[methodKey])
            let methodDef = reader.GetMethodDefinition methodHandle
            let body = peReader.GetMethodBody(methodDef.RelativeVirtualAddress)
            let sigHandle = body.LocalSignature
            let sigBytes =
                let standalone = reader.GetStandaloneSignature sigHandle
                reader.GetBlobBytes standalone.Signature
            count, sigBytes

        let request : IlxDeltaRequest =
            { Baseline = baselineArtifacts.Baseline
              UpdatedTypes = [ "Sample.LocalsDemo" ]
              UpdatedMethods = [ methodKey ]
              UpdatedAccessors = []
              Module = updatedModule
              SymbolChanges = None
              CurrentGeneration = 1
              PreviousGenerationId = None
              SynthesizedNames = None
              EmittedArtifacts = None }

        let delta = emitDelta request

        use deltaProvider = MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange delta.Metadata)
        let deltaReader = deltaProvider.GetMetadataReader()

        Assert.Equal(1, deltaReader.GetTableRowCount(toTableIndex TableNames.StandAloneSig))
        // Delta token should be baseline row count + 1 (cumulative numbering)
        let baselineStandAloneSigCount =
            baselineArtifacts.Baseline.Metadata.TableRowCounts.[TableNames.StandAloneSig.Index]
        let expectedRowId = baselineStandAloneSigCount + 1
        let expectedToken = 0x11000000 ||| expectedRowId
        let bodyInfo = Assert.Single(delta.MethodBodies)
        Assert.Equal(expectedToken, bodyInfo.LocalSignatureToken)

        let signatureBlob = Assert.Single(delta.StandaloneSignatures)
        let expectedSig = [| 0x07uy; 0x02uy; 0x08uy; 0x08uy |] // locals: int32, int32
        Assert.Equal<byte>(expectedSig, signatureBlob.Blob)
        Assert.NotEqual<byte>(baselineSigBytes, signatureBlob.Blob)

    [<Fact>]
    let ``module row in delta has readable name and guid handles`` () =
        let _, baseline = createBaseline ()
        let methodKey = methodKey baseline "GetValue"

        let request : IlxDeltaRequest =
            { Baseline = baseline
              UpdatedTypes = [ "Sample.Type" ]
              UpdatedMethods = [ methodKey ]
              UpdatedAccessors = []
              Module = createModule 2 |> TestHelpers.withDebuggableAttribute
              SymbolChanges = None
              CurrentGeneration = 1
              PreviousGenerationId = None
              SynthesizedNames = None
              EmittedArtifacts = None }

        let delta = emitDelta request

        use provider = MetadataReaderProvider.FromMetadataImage(ImmutableArray.CreateRange delta.Metadata)
        let reader = provider.GetMetadataReader()
        let moduleDef = reader.GetModuleDefinition()

        // Verify handles are non-nil; actual string/GUID resolution happens against the aggregated (baseline + delta) heaps.
        Assert.False(moduleDef.Mvid.IsNil, "MVID handle should be present in delta metadata.")
        Assert.False(moduleDef.GenerationId.IsNil, "GenerationId handle should be present in delta metadata.")
        Assert.False(StringHandle.op_Implicit(moduleDef.Name).IsNil, "Module name handle should be present.")

        ()

    // -----------------------------------------------------------------------------
    // Framework types that the compiler embeds
    // -----------------------------------------------------------------------------

    let private dependencyAttributeName =
        "System.Diagnostics.CodeAnalysis.DynamicDependencyAttribute"

    /// createModule with a top-level class named DynamicDependencyAttribute. The compiler embeds it as
    /// an internal attribute marked CompilerGenerated. A source declares it as a public class.
    let private createModuleWithDependencyAttribute compilerShape returnValue =
        let ilg = PrimaryAssemblyILGlobals
        let moduleDef = createModule returnValue

        let compilerGenerated =
            mkILCustomAttribute (
                mkILTyRef (ilg.typ_Object.TypeRef.Scope, "System.Runtime.CompilerServices.CompilerGeneratedAttribute"),
                [],
                [],
                []
            )

        let attributeType =
            mkILGenericClass (
                dependencyAttributeName,
                (if compilerShape then ILTypeDefAccess.Private else ILTypeDefAccess.Public),
                ILGenericParameterDefs.Empty,
                ilg.typ_Attribute,
                [],
                mkILMethods [],
                mkILFields [],
                emptyILTypeDefs,
                mkILProperties [],
                mkILEvents [],
                (if compilerShape then mkILCustomAttrs [ compilerGenerated ] else emptyILCustomAttrs),
                ILTypeInit.BeforeField
            )

        { moduleDef with
            TypeDefs = mkILTypeDefs (moduleDef.TypeDefs.AsList() @ [ attributeType ])
        }

    let private addedType (path: string list) (name: string) : SymbolId =
        {
            Path = path
            LogicalName = name
            Stamp = 0L
            Kind = SymbolKind.Entity
            MemberKind = None
            IsSynthesized = false
            CompiledName = None
            TotalArgCount = None
            GenericArity = None
            ParameterTypeIdentities = None
            ReturnTypeIdentity = None
        }

    /// A request for an edit that updates one method and declares the added types.
    let private declaringRequest (baseline: FSharpEmitBaseline) (method: MethodDefinitionKey) moduleDef declared capabilities =
        {
            IlxDeltaRequest.Baseline = baseline
            UpdatedTypes = [ method.DeclaringType ]
            UpdatedMethods = [ method ]
            UpdatedAccessors = []
            Module = moduleDef
            SymbolChanges =
                Some
                    {
                        Added = declared
                        Updated = []
                        Deleted = []
                        Synthesized = []
                        RudeEdits = []
                        RequiredCapabilities = capabilities
                    }
            CurrentGeneration = 1
            PreviousGenerationId = None
            SynthesizedNames = None
            EmittedArtifacts = None
        }

    let private newTypeCapabilities =
        [
            EditAndContinueCapability.Baseline
            EditAndContinueCapability.AddMethodToExistingType
            EditAndContinueCapability.NewTypeDefinition
        ]

    let private addedTypeRows (delta: IlxDelta) =
        delta.EncMap |> Array.filter (fun (table, _) -> table = TableNames.TypeDef)

    [<Theory>]
    [<InlineData(true, false)>]
    [<InlineData(false, true)>]
    let ``emitDelta adds a type with an embeddable name that the compiler embedded or the edit declares`` (compilerShape: bool, declared: bool) =
        let baseline = (TestHelpers.createBaselineFromModule (createModule 42)).Baseline

        let declaredTypes =
            if declared then
                [ addedType [ "System"; "Diagnostics"; "CodeAnalysis" ] "DynamicDependencyAttribute" ]
            else
                []

        let moduleDef =
            createModuleWithDependencyAttribute compilerShape 43 |> TestHelpers.withDebuggableAttribute

        let delta =
            emitDelta (declaringRequest baseline (methodKey baseline "GetValue") moduleDef declaredTypes newTypeCapabilities)

        let row = baseline.Metadata.TableRowCounts.[TableNames.TypeDef.Index] + 1
        Assert.Equal<(TableName * int) array>([| TableNames.TypeDef, row |], addedTypeRows delta)
        Assert.Equal(0x02000000 ||| row, delta.UpdatedBaseline.Value.TypeTokens.[dependencyAttributeName])

    // The emitter refuses a type with an embeddable name that the edit does not declare, unless the
    // compiler embedded it and the edit already requires NewTypeDefinition. An edit that embeds a type
    // without adding a declared type stays unsupported even on a runtime that has NewTypeDefinition.
    [<Theory>]
    [<InlineData(false, true, "which the edit does not declare")>]
    [<InlineData(true, false, "adds no declared type")>]
    let ``emitDelta refuses an undeclared type with an embeddable name unless the compiler embedded it for an edit that adds types``
        (compilerShape: bool, requiresNewTypeDefinition: bool, reason: string)
        =
        let baseline = (TestHelpers.createBaselineFromModule (createModule 42)).Baseline

        let capabilities =
            if requiresNewTypeDefinition then
                newTypeCapabilities
            else
                [ EditAndContinueCapability.Baseline ]

        let moduleDef =
            createModuleWithDependencyAttribute compilerShape 43 |> TestHelpers.withDebuggableAttribute

        let request =
            declaringRequest baseline (methodKey baseline "GetValue") moduleDef [] capabilities

        let error =
            Assert.Throws<HotReloadUnsupportedEditException>(fun () -> emitDelta request |> ignore)

        Assert.Contains($"'{dependencyAttributeName}'", error.Message)
        Assert.Contains(reason, error.Message)

    /// Compiles one generation of a library against the netstandard2.0 references, which lack
    /// DynamicDependencyAttribute, and reads the image back as the module that a compile hands to the
    /// emitter.
    let private compileAgainstNetStandard20 (folder: string) (generation: int) (source: string) =
        let generationFolder = Path.Combine(folder, $"gen{generation}")
        Directory.CreateDirectory generationFolder |> ignore
        let sourcePath = Path.Combine(generationFolder, "Library.fs")
        let assemblyPath = Path.Combine(generationFolder, "Library.dll")
        File.WriteAllText(sourcePath, source)

        let diagnostics, _ =
            FSharp.Compiler.CodeAnalysis.FSharpChecker.Create().Compile
                [|
                    "fsc.exe"
                    "--target:library"
                    "--noframework"
                    "--targetprofile:netstandard"
                    "--optimize-"
                    "--debug:portable"
                    "--deterministic"
                    $"--out:{assemblyPath}"
                    $"-r:{typeof<unit>.Assembly.Location}"
                    for reference in FSharp.Test.Utilities.TargetFrameworkUtil.getFileReferences FSharp.Test.Utilities.TargetFramework.NetStandard20 do
                        $"-r:{reference}"
                    sourcePath
                |]
            |> Async.RunSynchronously

        Assert.Empty(
            diagnostics
            |> Array.filter (fun diagnostic -> diagnostic.Severity = FSharp.Compiler.Diagnostics.FSharpDiagnosticSeverity.Error)
        )

        let options: FSharp.Compiler.AbstractIL.ILBinaryReader.ILReaderOptions =
            {
                pdbDirPath = None
                reduceMemoryUsage = FSharp.Compiler.AbstractIL.ILBinaryReader.ReduceMemoryFlag.Yes
                metadataOnly = FSharp.Compiler.AbstractIL.ILBinaryReader.MetadataOnlyFlag.No
                tryGetMetadataSnapshot = fun _ -> None
            }

        (FSharp.Compiler.AbstractIL.ILBinaryReader.OpenILModuleReaderFromBytes assemblyPath (File.ReadAllBytes assemblyPath) options)
            .ILModuleDef

    let private recordLibrary (types: string) (run: string) =
        $"module Sample\n\n{types}let run () =\n    {run}\n"

    // The edit of the Windows report: a class and the first record of the library.
    let private firstRecordTypes =
        "type Other(seed: int) =\n    member _.Run() = seed + 1\n    member val Label = \"a\" with get, set\n    interface System.IDisposable with\n        member _.Dispose() = ()\n\ntype Point = { X: int; Y: int }\n\n"

    let private firstRecordRun =
        "use other = new Other(41)\n    other.Run() + other.Label.Length + (if { X = 1; Y = 2 } = { X = 1; Y = 2 } then 100 else 0)"

    [<FactForNETCOREAPP>]
    let ``emitDelta adds the framework types that the first record embeds, and the next record reuses them`` () =
#if NETCOREAPP
        let folder = Path.Combine(Path.GetTempPath(), "fsharp-hotreload-first-record", Guid.NewGuid().ToString("N"))

        try
            let compile = compileAgainstNetStandard20 folder
            let artifacts = TestHelpers.createBaselineFromModule (compile 0 (recordLibrary "" "1"))
            let run = methodKeyByName artifacts.Baseline "Sample" "run"

            let generation1 =
                emitDelta (
                    declaringRequest
                        artifacts.Baseline
                        run
                        (compile 1 (recordLibrary firstRecordTypes firstRecordRun))
                        [ addedType [ "Sample" ] "Other"; addedType [ "Sample" ] "Point" ]
                        newTypeCapabilities
                )

            // Other, Point, and the attribute and enum that the compiler embeds for the
            // DynamicDependencyAttribute on the constructor of Point.
            Assert.Equal(4, (addedTypeRows generation1).Length)

            let generation2 =
                emitDelta
                    { declaringRequest
                          generation1.UpdatedBaseline.Value
                          run
                          (compile
                              2
                              (recordLibrary
                                  (firstRecordTypes + "type Size = { Width: int; Height: int }\n\n")
                                  (firstRecordRun + " + (if { Width = 3; Height = 4 } = { Width = 3; Height = 4 } then 83 else 0)")))
                          [ addedType [ "Sample" ] "Size" ]
                          newTypeCapabilities with
                        CurrentGeneration = 2
                        PreviousGenerationId = Some generation1.GenerationId
                    }

            // The next record reuses the embedded types.
            Assert.Equal(1, (addedTypeRows generation2).Length)

            Assert.SkipUnless(MetadataUpdater.IsSupported, "Set DOTNET_MODIFIABLE_ASSEMBLIES=debug to enable runtime updates.")
            let assembly = Assembly.Load(File.ReadAllBytes artifacts.AssemblyPath)

            let dependencyAttributeOf (record: string) =
                assembly.GetType($"Sample+{record}", true).GetConstructors()
                |> Seq.collect _.GetCustomAttributesData()
                |> Seq.map _.AttributeType
                |> Seq.find (fun attributeType -> attributeType.FullName = dependencyAttributeName)

            for delta, expected in [ generation1, 143; generation2, 226 ] do
                let pdb = delta.Pdb |> Option.defaultValue [||]
                MetadataUpdater.ApplyUpdate(assembly, delta.Metadata, delta.IL, pdb)
                Assert.Equal(expected, assembly.GetType("Sample", true).GetMethod("run").Invoke(null, [||]) :?> int)

            Assert.Same(assembly, (dependencyAttributeOf "Point").Assembly)
            Assert.Same(dependencyAttributeOf "Point", dependencyAttributeOf "Size")
        finally
            try
                Directory.Delete(folder, true)
            with _ ->
                ()
#else
        ()
#endif

    /// The class of createModuleWithProperties beside the class of createModuleWithEvents.
    let private createModuleWithPropertiesAndEvents propertyNames eventNames =
        let moduleDef = createModuleWithProperties propertyNames

        { moduleDef with
            TypeDefs = mkILTypeDefs (moduleDef.TypeDefs.AsList() @ (createModuleWithEvents eventNames).TypeDefs.AsList())
        }

    [<FactForNETCOREAPP>]
    let ``emitDelta numbers the MethodSemantics rows of an added property and event by association`` () =
#if NETCOREAPP
        // The table sorts by its HasSemantics key, where Event is tag 0 and Property tag 1. Secondary
        // and OnUpdated both take row 2 of their tables, so the rows of OnUpdated come first.
        let artifacts =
            TestHelpers.createBaselineFromModule (createModuleWithPropertiesAndEvents [ "Message" ] [ "OnChanged" ])

        let accessorUpdate typeName memberKind name parameterTypes returnType =
            TestHelpers.mkAccessorUpdate typeName memberKind (TestHelpers.methodKey typeName name parameterTypes returnType)

        let delta =
            emitDelta
                {
                    IlxDeltaRequest.Baseline = artifacts.Baseline
                    UpdatedTypes = [ "Sample.PropertyDemo"; "Sample.EventDemo" ]
                    UpdatedMethods = []
                    UpdatedAccessors =
                        [
                            accessorUpdate
                                "Sample.PropertyDemo"
                                (SymbolMemberKind.PropertyGet "Secondary")
                                "get_Secondary"
                                []
                                PrimaryAssemblyILGlobals.typ_String
                            accessorUpdate
                                "Sample.EventDemo"
                                (SymbolMemberKind.EventAdd "OnUpdated")
                                "add_OnUpdated"
                                [ PrimaryAssemblyILGlobals.typ_Object ]
                                ILType.Void
                        ]
                    Module =
                        createModuleWithPropertiesAndEvents [ "Message"; "Secondary" ] [ "OnChanged"; "OnUpdated" ]
                        |> TestHelpers.withDebuggableAttribute
                    SymbolChanges = None
                    CurrentGeneration = 1
                    PreviousGenerationId = None
                    SynthesizedNames = None
                    EmittedArtifacts = None
                }

        Assert.Equal(
            3,
            delta.EncLog
            |> Array.filter (fun (table, _, op) -> table = TableNames.MethodSemantics && op = EditAndContinueOperation.Default)
            |> Array.length
        )

        // The runtime finds each accessor through the sorted table.
        Assert.SkipUnless(MetadataUpdater.IsSupported, "Set DOTNET_MODIFIABLE_ASSEMBLIES=debug to enable runtime updates.")
        let assembly = Assembly.Load(File.ReadAllBytes artifacts.AssemblyPath)
        let pdb = delta.Pdb |> Option.defaultValue [||]
        MetadataUpdater.ApplyUpdate(assembly, delta.Metadata, delta.IL, pdb)
        let updated = assembly.GetType("Sample.EventDemo").GetEvent("OnUpdated")
        Assert.Equal("get_Secondary", assembly.GetType("Sample.PropertyDemo").GetProperty("Secondary").GetMethod.Name)
        Assert.Equal("add_OnUpdated", updated.AddMethod.Name)
        Assert.Equal("remove_OnUpdated", updated.RemoveMethod.Name)
#else
        ()
#endif

    /// createModuleWithParameterizedMethod with the first parameter of SumValues named `name`.
    let private createModuleWithLeftParameterNamed (name: string) resultOffset =
        let moduleDef = createModuleWithParameterizedMethod resultOffset false

        let rename (methodDef: ILMethodDef) =
            match methodDef.Parameters with
            | left :: rest when methodDef.Name = "SumValues" -> methodDef.With(parameters = ({ left with Name = Some name } :: rest))
            | _ -> methodDef

        { moduleDef with
            TypeDefs =
                moduleDef.TypeDefs.AsList()
                |> List.map (fun typeDef -> typeDef.With(methods = mkILMethods (typeDef.Methods.AsList() |> List.map rename)))
                |> mkILTypeDefs
        }

    [<FactForNETCOREAPP>]
    let ``emitDelta writes the name of a parameter renamed in two generations into each delta`` () =
#if NETCOREAPP
        // The first rename writes the new name into its delta heap, so the next baseline has no heap
        // offset for the row. The second rename writes its name too: an offset into the fresh image
        // names something else in the running module.
        let artifacts =
            TestHelpers.createBaselineFromModule (createModuleWithParameterizedMethod 0 false)

        let sumValues = methodKey artifacts.Baseline "SumValues"

        let request baseline name resultOffset =
            {
                IlxDeltaRequest.Baseline = baseline
                UpdatedTypes = [ "Sample.Multi" ]
                UpdatedMethods = [ sumValues ]
                UpdatedAccessors = []
                Module = createModuleWithLeftParameterNamed name resultOffset |> TestHelpers.withDebuggableAttribute
                SymbolChanges = None
                CurrentGeneration = 1
                PreviousGenerationId = None
                SynthesizedNames = None
                EmittedArtifacts = None
            }

        let generation1 = emitDelta (request artifacts.Baseline "renamed" 1)

        let generation2 =
            emitDelta
                { request generation1.UpdatedBaseline.Value "value" 2 with
                    CurrentGeneration = 2
                    PreviousGenerationId = Some generation1.GenerationId
                }

        Assert.SkipUnless(MetadataUpdater.IsSupported, "Set DOTNET_MODIFIABLE_ASSEMBLIES=debug to enable runtime updates.")
        let assembly = Assembly.Load(File.ReadAllBytes artifacts.AssemblyPath)

        for delta in [ generation1; generation2 ] do
            let pdb = delta.Pdb |> Option.defaultValue [||]
            MetadataUpdater.ApplyUpdate(assembly, delta.Metadata, delta.IL, pdb)

        // The runtime caches ParameterInfo on first read, so the test reads the name once, after both
        // updates.
        let method = assembly.GetType("Sample.Multi").GetMethod("SumValues")
        Assert.Equal("value", method.GetParameters().[0].Name)
        Assert.Equal(5, method.Invoke(null, [| box 1; box 2 |]) :?> int)
#else
        ()
#endif
