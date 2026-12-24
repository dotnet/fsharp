// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

/// Optional static linking of all DLLs that depend on the F# Library, plus other specified DLLs
module internal FSharp.Compiler.StaticLinking

open System
open System.Xml.Linq
open Internal.Utilities.Collections
open Internal.Utilities.Library
open Internal.Utilities.Library.Extras
open FSharp.Compiler.AbstractIL
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.AbstractIL.ILBinaryReader
open FSharp.Compiler.CompilerConfig
open FSharp.Compiler.CompilerImports
open FSharp.Compiler.CompilerOptions
open FSharp.Compiler.DiagnosticsLogger
open FSharp.Compiler.IO
open FSharp.Compiler.OptimizeInputs
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.Text.Range
open FSharp.Compiler.TypedTree
#if !NO_TYPEPROVIDERS
open FSharp.Compiler.TypeProviders
#endif

let linkMetadataResources assemblyName (resources: (string * ILResource) list) =
    let xname = XName.Get
    let prefixes = ILLinkSubstitutions.names "" |> Seq.toList

    let generated, retained =
        resources
        |> List.splitChoose (fun (owner, resource) ->
            match resource.Location with
            | ILResourceLocation.Local _ when resource.Name.Equals("ILLink.Substitutions.xml", StringComparison.OrdinalIgnoreCase) ->
                try
                    use stream = resource.GetBytes().AsStream()
                    let xml = XElement.Load stream

                    let names =
                        [
                            for rule in xml.Descendants(xname "resource") do
                                if rule.IsEmpty then
                                    rule.Value <- ""

                                for name in rule.Attributes(xname "name") do
                                    if List.exists name.Value.StartsWithOrdinal prefixes then
                                        name.Value
                        ]

                    match resource.CustomAttrs.AsList(), XNode.DeepEquals(xml, ILLinkSubstitutions.document owner names) with
                    | [], true -> Choice1Of2(resource, names)
                    | _ -> Choice2Of2(true, resource)
                with :? System.Xml.XmlException ->
                    Choice2Of2(true, resource)
            | _ -> Choice2Of2(false, resource))

    let resources = List.map snd retained

    match generated with
    | (resource, _) :: _ when not (List.exists fst retained) ->
        let present = resources |> List.map _.Name |> Set.ofList

        let names =
            generated |> List.collect snd |> List.filter present.Contains |> List.distinct

        resources
        @ [
            if not names.IsEmpty then
                let xml = ILLinkSubstitutions.document assemblyName names

                { resource with
                    Location = ILResourceLocation.Local(ByteStorage.FromByteArray(System.Text.Encoding.UTF8.GetBytes(xml.ToString())))
                }
        ]
    | _ -> resources

// Handles TypeForwarding for the generated IL model
type TypeForwarding(tcImports: TcImports) =

    // Make a dictionary of ccus passed to the compiler will be looked up by qualified assembly name
    let ccuThunksQualifiedName =
        tcImports.GetCcusInDeclOrder()
        |> List.choose (fun ccuThunk -> ccuThunk.QualifiedName |> Option.map (fun v -> v, ccuThunk))
        |> dict

    // If we can't type forward using exact assembly match, we need to rely on the loader (Policy, Configuration or the coreclr load heuristics), so use try simple name
    let ccuThunksSimpleName =
        tcImports.GetCcusInDeclOrder()
        |> List.choose (fun ccuThunk ->
            if String.IsNullOrEmpty(ccuThunk.AssemblyName) then
                None
            else
                Some(ccuThunk.AssemblyName, ccuThunk))
        |> dict

    let followTypeForwardForILTypeRef (tref: ILTypeRef) =
        let typename =
            let parts = tref.FullName.Split([| '.' |])

            match parts.Length with
            | 0 -> None
            | 1 -> Some(Array.empty<string>, parts[0])
            | n -> Some(parts[0 .. n - 2], parts[n - 1])

        let scoref = tref.Scope

        match scoref with
        | ILScopeRef.Assembly scope ->
            match ccuThunksQualifiedName.TryGetValue(scope.QualifiedName) with
            | true, ccu ->
                match typename with
                | Some(parts, name) ->
                    let forwarded = ccu.TryForward(parts, name)

                    let result =
                        match forwarded with
                        | Some fwd -> fwd.CompilationPath.ILScopeRef
                        | None -> scoref

                    result
                | None -> scoref
            | false, _ ->
                // Couldn't find an assembly with the version so try using a simple name
                match ccuThunksSimpleName.TryGetValue(scope.Name) with
                | true, ccu ->
                    match typename with
                    | Some(parts, name) ->
                        let forwarded = ccu.TryForward(parts, name)

                        let result =
                            match forwarded with
                            | Some fwd -> fwd.CompilationPath.ILScopeRef
                            | None -> scoref

                        result
                    | None -> scoref
                | false, _ -> scoref
        | _ -> scoref

    let typeForwardILTypeRef (tref: ILTypeRef) =
        let scoref1 = tref.Scope
        let scoref2 = followTypeForwardForILTypeRef tref

        if scoref1 === scoref2 then
            tref
        else
            ILTypeRef.Create(scoref2, tref.Enclosing, tref.Name)

    member _.TypeForwardILTypeRef tref = typeForwardILTypeRef tref

#if !NO_TYPEPROVIDERS
let debugStaticLinking = isEnvVarSet "FSHARP_DEBUG_STATIC_LINKING"
#endif

let StaticLinkILModules
    (tcConfig: TcConfig, ilGlobals, tcImports, ilxMainModule, dependentILModules: (CcuThunk option * ILModuleDef) list)
    =
    if isNil dependentILModules then
        ilxMainModule, id
    else
        let typeForwarding = TypeForwarding(tcImports)

        // Check no dependent assemblies use quotations
        let dependentCcuUsingQuotations =
            dependentILModules
            |> List.tryPick (function
                | Some ccu, _ when ccu.UsesFSharp20PlusQuotations -> Some ccu
                | _ -> None)

        match dependentCcuUsingQuotations with
        | Some ccu -> error (Error(FSComp.SR.fscQuotationLiteralsStaticLinking ccu.AssemblyName, rangeStartup))
        | None -> ()

        // Check we're not static linking a .EXE
        if dependentILModules |> List.exists (fun (_, x) -> not x.IsDLL) then
            error (Error(FSComp.SR.fscStaticLinkingNoEXE (), rangeStartup))

        // Check we're not static linking something that is not pure IL
        if dependentILModules |> List.exists (fun (_, x) -> not x.IsILOnly) then
            error (Error(FSComp.SR.fscStaticLinkingNoMixedDLL (), rangeStartup))

        // The set of short names for the all dependent assemblies
        let assems =
            set
                [
                    for _, m in dependentILModules do
                        match m.Manifest with
                        | Some m -> m.Name
                        | _ -> ()
                ]

        // A rewriter which rewrites scope references to things in dependent assemblies to be local references
        let rewriteExternalRefsToLocalRefs x =
            if assems.Contains(getNameOfScopeRef x) then
                ILScopeRef.Local
            else
                x

        let savedManifestAttrs =
            [
                for _, depILModule in dependentILModules do
                    match depILModule.Manifest with
                    | Some m ->
                        for ca in m.CustomAttrs.AsArray() do
                            if ca.Method.MethodRef.DeclaringTypeRef.FullName = !!typeof<CompilationMappingAttribute>.FullName then
                                ca
                    | _ -> ()
            ]

        let savedResources =
            [
                for ccu, m in dependentILModules do
                    let provided =
#if !NO_TYPEPROVIDERS
                        ccu |> Option.exists _.IsProviderGenerated
#else
                        ignore ccu
                        false
#endif
                    for r in m.Resources.AsList() do
                        let order, enabled =
                            if IsSignatureDataResource r || IsSignatureDataResourceB r then
                                0, tcConfig.GenerateSignatureData
                            elif IsOptimizationDataResource r || IsOptimizationDataResourceB r then
                                1, tcConfig.GenerateOptimizationData
                            else
                                2, true

                        if enabled && (order = 2 || not provided) then
                            yield order, (GetNameOfILModule m, r)
            ]
            |> List.groupBy fst
            |> List.sortBy fst
            |> List.collect (snd >> List.map snd)

        let moduls = ilxMainModule :: (List.map snd dependentILModules)

        let savedNativeResources =
            [ //yield! ilxMainModule.NativeResources
                for m in moduls do
                    yield! m.NativeResources
            ]

        let topTypeDefs, normalTypeDefs =
            moduls
            |> List.map (fun m ->
                // Type defs come grouped by namespace, which is not the TypeDef row order. Emit them as read.
                m.TypeDefs.AsList()
                |> List.sortBy (fun td -> td.MetadataIndex)
                |> List.partition (fun td -> isTypeNameForGlobalFunctions td.Name))
            |> List.unzip

        let topTypeDef =
            let topTypeDefs = List.concat topTypeDefs

            mkILTypeDefForGlobalFunctions
                ilGlobals
                (mkILMethods (topTypeDefs |> List.collect (fun td -> td.Methods.AsList())),
                 mkILFields (topTypeDefs |> List.collect (fun td -> td.Fields.AsList())))

        let oldManifest = ilxMainModule.ManifestOfAssembly

        let newManifest =
            { oldManifest with
                CustomAttrsStored = storeILCustomAttrs (mkILCustomAttrs (oldManifest.CustomAttrs.AsList() @ savedManifestAttrs))
            }

        let ilxMainModule =
            let main =
                { ilxMainModule with
                    Manifest = Some newManifest
                    CustomAttrsStored =
                        storeILCustomAttrs (
                            mkILCustomAttrs
                                [
                                    for m in moduls do
                                        yield! m.CustomAttrs.AsArray()
                                ]
                        )
                    TypeDefs = mkILTypeDefs (topTypeDef :: List.concat normalTypeDefs)
                    Resources =
                        savedResources
                        @ (ilxMainModule.Resources.AsList() |> List.map (fun r -> oldManifest.Name, r))
                        |> linkMetadataResources oldManifest.Name
                        |> mkILResources
                    NativeResources = savedNativeResources
                }

            Morphs.morphILTypeRefsInILModuleMemoized TcGlobals.IsInEmbeddableKnownSet typeForwarding.TypeForwardILTypeRef main

        ilxMainModule, rewriteExternalRefsToLocalRefs

[<NoEquality; NoComparison>]
type Node =
    {
        name: string
        data: ILModuleDef
        ccu: CcuThunk option
        refs: ILReferences
        mutable edges: Node list
        mutable visited: bool
    }

// Find all IL modules that are to be statically linked given the static linking roots.
let FindDependentILModulesForStaticLinking (ctok, tcConfig: TcConfig, tcImports: TcImports, ilGlobals: ILGlobals, ilxMainModule) =
    if not tcConfig.standalone && tcConfig.extraStaticLinkRoots.IsEmpty then
        []
    else
        // Recursively find all referenced modules and add them to a module graph
        let depModuleTable = HashMultiMap(0, HashIdentity.Structural)

        let dummyEntry nm =
            {
                refs = emptyILRefs
                name = nm
                ccu = None
                data = ilxMainModule // any old module
                edges = []
                visited = true
            }

        let assumedIndependentSet =
            set
                [
                    "mscorlib"
                    "System"
                    "System.Core"
                    "System.Xml"
                    "Microsoft.Build.Framework"
                    "Microsoft.Build.Utilities"
                    "netstandard"
                ]

        let mutable remaining =
            (computeILRefs ilGlobals ilxMainModule).AssemblyReferences |> Array.toList

        while not (isNil remaining) do
            let ilAssemRef = List.head remaining
            remaining <- List.tail remaining

            if
                assumedIndependentSet.Contains ilAssemRef.Name
                || (ilAssemRef.PublicKey = Some ecmaPublicKey)
            then
                depModuleTable[ilAssemRef.Name] <- dummyEntry ilAssemRef.Name
            else if not (depModuleTable.ContainsKey ilAssemRef.Name) then
                match tcImports.TryFindDllInfo(ctok, rangeStartup, ilAssemRef.Name, lookupOnly = false) with
                | Some dllInfo ->
                    let ccu =
                        match tcImports.FindCcuFromAssemblyRef(ctok, rangeStartup, ilAssemRef) with
                        | ResolvedCcu ccu -> Some ccu
                        | UnresolvedCcu(_ccuName) -> None

                    let fileName = dllInfo.FileName

                    let modul =
                        let pdbDirPathOption =
                            // We open the pdb file if one exists parallel to the binary we
                            // are reading, so that --standalone will preserve debug information.
                            if tcConfig.openDebugInformationForLaterStaticLinking then
                                let pdbDir =
                                    (try
                                        FileSystem.GetDirectoryNameShim fileName
                                     with _ ->
                                         ".")

                                let pdbFile =
                                    (try
                                        FileSystemUtils.chopExtension fileName
                                     with _ ->
                                         fileName)
                                    + ".pdb"

                                if FileSystem.FileExistsShim pdbFile then
                                    Some pdbDir
                                else
                                    None
                            else
                                None

                        let opts: ILReaderOptions =
                            {
                                metadataOnly = MetadataOnlyFlag.No // turn this off here as we need the actual IL code
                                reduceMemoryUsage = tcConfig.reduceMemoryUsage
                                pdbDirPath = pdbDirPathOption
                                tryGetMetadataSnapshot = (fun _ -> None)
                            }

                        let reader = OpenILModuleReader dllInfo.FileName opts
                        reader.ILModuleDef

                    let refs =
                        if ilAssemRef.Name = GetFSharpCoreLibraryName() then
                            emptyILRefs
                        elif not modul.IsILOnly then
                            warning (Error(FSComp.SR.fscIgnoringMixedWhenLinking ilAssemRef.Name, rangeStartup))
                            emptyILRefs
                        else
                            {
                                AssemblyReferences = dllInfo.ILAssemblyRefs |> List.toArray
                                ModuleReferences = [||]
                                TypeReferences = [||]
                                MethodReferences = [||]
                                FieldReferences = [||]
                            }

                    depModuleTable[ilAssemRef.Name] <-
                        {
                            refs = refs
                            name = ilAssemRef.Name
                            ccu = ccu
                            data = modul
                            edges = []
                            visited = false
                        }

                    // Push the new work items
                    remaining <- Array.toList refs.AssemblyReferences @ remaining

                | None ->
                    warning (Error(FSComp.SR.fscAssumeStaticLinkContainsNoDependencies ilAssemRef.Name, rangeStartup))
                    depModuleTable[ilAssemRef.Name] <- dummyEntry ilAssemRef.Name

        ReportTime tcConfig "Find dependencies"

        // Add edges from modules to the modules that depend on them
        for KeyValue(_, n) in depModuleTable do
            for aref in n.refs.AssemblyReferences do
                let n2 = depModuleTable[aref.Name]
                n2.edges <- n :: n2.edges

        // Find everything that depends on FSharp.Core
        let roots =
            [
                if tcConfig.standalone && depModuleTable.ContainsKey(GetFSharpCoreLibraryName()) then
                    depModuleTable[GetFSharpCoreLibraryName()]
                for n in tcConfig.extraStaticLinkRoots do
                    match depModuleTable.TryFind n with
                    | Some x -> x
                    | None -> error (Error(FSComp.SR.fscAssemblyNotFoundInDependencySet n, rangeStartup))
            ]

        let mutable remaining = roots

        [
            while not (isNil remaining) do
                let n = List.head remaining
                remaining <- List.tail remaining

                if not n.visited then
                    n.visited <- true
                    remaining <- n.edges @ remaining
                    (n.ccu, n.data)
        ]

#if !NO_TYPEPROVIDERS
// Add all provider-generated assemblies into the static linking set
let FindProviderGeneratedILModules (ctok, tcImports: TcImports, providerGeneratedAssemblies: (ImportedBinary * _) list) =
    [
        for importedBinary, provAssemStaticLinkInfo in providerGeneratedAssemblies do
            let ilAssemRef =
                match importedBinary.ILScopeRef with
                | ILScopeRef.Assembly aref -> aref
                | _ -> failwith "Invalid ILScopeRef, expected ILScopeRef.Assembly"

            if debugStaticLinking then
                printfn "adding provider-generated assembly '%s' into static linking set" ilAssemRef.Name

            match tcImports.TryFindDllInfo(ctok, rangeStartup, ilAssemRef.Name, lookupOnly = false) with
            | Some dllInfo ->
                let ccu =
                    match tcImports.FindCcuFromAssemblyRef(ctok, rangeStartup, ilAssemRef) with
                    | ResolvedCcu ccu -> Some ccu
                    | UnresolvedCcu(_ccuName) -> None

                let modul = dllInfo.RawMetadata.TryGetILModuleDef().Value
                (ccu, dllInfo.ILScopeRef, modul), (ilAssemRef.Name, provAssemStaticLinkInfo)
            | None -> ()
    ]
#endif

/// Split the list into left, middle and right parts at the first element satisfying 'p'. If no element matches return
/// 'None' for the middle part.
let trySplitFind p xs =
    let rec loop xs acc =
        match xs with
        | [] -> List.rev acc, None, []
        | h :: t -> if p h then List.rev acc, Some h, t else loop t (h :: acc)

    loop xs []

/// Implant the (nested) type definition 'td' at path 'enc' in 'tdefs'.
let rec implantTypeDef ilGlobals isNested (tdefs: ILTypeDefs) (enc: string list) (td: ILTypeDef) =
    match enc with
    | [] -> addILTypeDef td tdefs
    | h :: t ->
        let tdefs = tdefs.AsList()

        let ltdefs, htd, rtdefs =
            match tdefs |> trySplitFind (fun td -> td.Name = h) with
            | ltdefs, None, rtdefs ->
                let access =
                    if isNested then
                        ILTypeDefAccess.Nested ILMemberAccess.Public
                    else
                        ILTypeDefAccess.Public

                let fresh =
                    mkILSimpleClass
                        ilGlobals
                        (h,
                         access,
                         emptyILMethods,
                         emptyILFields,
                         emptyILTypeDefs,
                         emptyILProperties,
                         emptyILEvents,
                         emptyILCustomAttrs,
                         ILTypeInit.OnAny)

                (ltdefs, fresh, rtdefs)
            | ltdefs, Some htd, rtdefs -> (ltdefs, htd, rtdefs)

        let htd = htd.With(nestedTypes = implantTypeDef ilGlobals true htd.NestedTypes t td)
        mkILTypeDefs (ltdefs @ [ htd ] @ rtdefs)

/// Apply 'f' to the existing (nested) type definition at path 'path' in 'tdefs', and 'g' to those enclosing it.
let rec updateTypeDefAt (g: ILTypeDef -> ILTypeDef) (f: ILTypeDef -> ILTypeDef) (tdefs: ILTypeDefs) (path: string list) =
    match path with
    | [] -> tdefs
    | h :: t ->
        mkILTypeDefs
            [
                for td in tdefs do
                    if td.Name <> h then
                        td
                    elif t.IsEmpty then
                        f td
                    else
                        (g td).With(nestedTypes = updateTypeDefAt g f td.NestedTypes t)
            ]

// Compute a static linker. This only captures tcImports (a large data structure) if
// static linking is enabled. Normally this is not the case, which lets us collect tcImports
// prior to this point.
let StaticLink (ctok, tcConfig: TcConfig, tcImports: TcImports, tcGlobals: TcGlobals) =

    let ilGlobals = tcGlobals.ilg

#if !NO_TYPEPROVIDERS
    let providerGeneratedAssemblies =

        [ // Add all EST-generated assemblies into the static linking set
            for KeyValue(_, importedBinary: ImportedBinary) in tcImports.DllTable do
                if importedBinary.IsProviderGenerated then
                    match importedBinary.ProviderGeneratedStaticLinkMap with
                    | None -> ()
                    | Some provAssemStaticLinkInfo -> (importedBinary, provAssemStaticLinkInfo)
        ]
#endif
    if
        not tcConfig.standalone
        && tcConfig.extraStaticLinkRoots.IsEmpty
#if !NO_TYPEPROVIDERS
        && providerGeneratedAssemblies.IsEmpty
#endif
    then
        id
    else
        (fun ilxMainModule ->
            ReportTime tcConfig "Find assembly references"

            let dependentILModules =
                FindDependentILModulesForStaticLinking(ctok, tcConfig, tcImports, ilGlobals, ilxMainModule)

            ReportTime tcConfig "Static link"

#if !NO_TYPEPROVIDERS
            Morphs.enableMorphCustomAttributeData ()

            let providerGeneratedILModules =
                FindProviderGeneratedILModules(ctok, tcImports, providerGeneratedAssemblies)

            let staticLinkMap =
                dict
                    [
                        for _, (_, provAssemStaticLinkInfo) in providerGeneratedILModules do
                            for KeyValue(k, v) in provAssemStaticLinkInfo.ILTypeMap do
                                (k, v)
                    ]

            let providerGeneratedAssemblyNames =
                Collections.Generic.HashSet<string>(
                    seq {
                        for _, (ilAssemName, _) in providerGeneratedILModules do
                            ilAssemName
                    },
                    StringComparer.Ordinal
                )

            let providerGeneratedILModules = providerGeneratedILModules |> List.map fst

            let qualifyLocalTypeRef (ilOrigScopeRef: ILScopeRef) (tref: ILTypeRef) =
                if tref.Scope.IsLocalRef then
                    ILTypeRef.Create(ilOrigScopeRef, tref.Enclosing, tref.Name)
                else
                    tref

            // Definitions relocated out of different provided assemblies end up side by side, so a local reference is first
            // resolved in the assembly of the definition holding it. References to types that stay in place become local,
            // as all provider-generated modules get merged.
            let rewriteTypeRef
                (ilOrigScopeRef: ILScopeRef)
                (overrides: Collections.Generic.IDictionary<ILTypeRef, ILTypeRef>)
                (tref: ILTypeRef)
                =
                if debugStaticLinking then
                    printfn "deciding whether to rewrite type ref %A" tref.QualifiedName

                let tref = qualifyLocalTypeRef ilOrigScopeRef tref

                match overrides.TryGetValue tref with
                | true, v -> v
                | _ ->
                    match staticLinkMap.TryGetValue tref with
                    | true, v ->
                        if debugStaticLinking then
                            printfn "rewriting type ref %A to %A" tref.QualifiedName v.QualifiedName

                        v
                    | _ when providerGeneratedAssemblyNames.Contains(getNameOfScopeRef tref.Scope) ->
                        ILTypeRef.Create(ILScopeRef.Local, tref.Enclosing, tref.Name)
                    | _ -> tref

            // Relocate provider generated type definitions into the expected shape for the [<Generate>] declarations in an assembly
            let providerGeneratedILModules, ilxMainModule =
                let rec providerGeneratedSubtree (ProviderGeneratedType(_, _, xs) as node) =
                    node :: List.collect providerGeneratedSubtree xs

                // Build a dictionary of all remapped IL type defs
                let ilOrigTyRefsForProviderGeneratedTypesToRelocate =
                    dict
                        [
                            for root in tcImports.ProviderGeneratedTypeRoots do
                                for ProviderGeneratedType(ilOrigTyRef, _, _) as node in providerGeneratedSubtree root do
                                    (ilOrigTyRef, node)
                        ]

                // Build a dictionary of all IL type defs, mapping ilOrigTyRef --> ilTypeDef
                let allTypeDefsInProviderGeneratedAssemblies =
                    let rec loop ilOrigTyRef (ilTypeDef: ILTypeDef) =
                        seq {
                            (ilOrigTyRef, ilTypeDef)

                            for ntdef in ilTypeDef.NestedTypes do
                                yield! loop (mkILTyRefInTyRef (ilOrigTyRef, ntdef.Name)) ntdef
                        }

                    dict
                        [
                            for _ccu, ilOrigScopeRef, ilModule in providerGeneratedILModules do
                                for td in ilModule.TypeDefs do
                                    yield! loop (mkILTyRef (ilOrigScopeRef, td.Name)) td
                        ]

                // Debugging output
                if debugStaticLinking then
                    for ProviderGeneratedType(ilOrigTyRef, _, _) in tcImports.ProviderGeneratedTypeRoots do
                        printfn "Have [<Generate>] root '%s'" ilOrigTyRef.QualifiedName

                // Build the ILTypeDefs for generated types, starting with the roots
                let generatedILTypeDefs, helperCopiesInPlace, specializedMembers =
                    let asNestedTypeDef (tdef: ILTypeDef) =
                        tdef.WithAccess(
                            match tdef.Access with
                            | ILTypeDefAccess.Public -> ILTypeDefAccess.Nested ILMemberAccess.Public
                            | ILTypeDefAccess.Private -> ILTypeDefAccess.Nested ILMemberAccess.Private
                            | access -> access
                        )

                    let morphTypeDef (ilOrigTyRef: ILTypeRef) overrides tdef =
                        Morphs.morphILTypeRefsInILTypeDefMemoized
                            TcGlobals.IsInEmbeddableKnownSet
                            (rewriteTypeRef ilOrigTyRef.Scope overrides)
                            tdef

                    let rec buildRelocatedGeneratedType overrides (ProviderGeneratedType(ilOrigTyRef, ilTgtTyRef, ch)) =
                        let isNested = not (isNil ilTgtTyRef.Enclosing)
                        let nestedTypes = mkILTypeDefs (List.map (buildRelocatedGeneratedType overrides) ch)

                        match allTypeDefsInProviderGeneratedAssemblies.TryGetValue ilOrigTyRef with
                        | true, ilOrigTypeDef ->
                            if debugStaticLinking then
                                printfn "Relocating %s to %s " ilOrigTyRef.QualifiedName ilTgtTyRef.QualifiedName

                            let ilOrigTypeDef =
                                if isNested then
                                    asNestedTypeDef ilOrigTypeDef
                                else
                                    ilOrigTypeDef

                            let ilTypeDef =
                                morphTypeDef ilOrigTyRef overrides (ilOrigTypeDef.With(nestedTypes = emptyILTypeDefs))

                            ilTypeDef.With(name = ilTgtTyRef.Name, nestedTypes = nestedTypes)
                        | _ ->
                            // If there is no matching IL type definition, then make a simple container class
                            if debugStaticLinking then
                                printfn
                                    "Generating simple class '%s' because we didn't find an original type '%s' in a provider generated assembly"
                                    ilTgtTyRef.QualifiedName
                                    ilOrigTyRef.QualifiedName

                            let access =
                                (if isNested then
                                     ILTypeDefAccess.Nested ILMemberAccess.Public
                                 else
                                     ILTypeDefAccess.Public)

                            mkILSimpleClass
                                ilGlobals
                                (ilTgtTyRef.Name,
                                 access,
                                 emptyILMethods,
                                 emptyILFields,
                                 nestedTypes,
                                 emptyILProperties,
                                 emptyILEvents,
                                 emptyILCustomAttrs,
                                 ILTypeInit.OnAny)

                    let typeRefsOf (ilOrigTyRef: ILTypeRef) (tdef: ILTypeDef) =
                        let trefs = Collections.Generic.HashSet<ILTypeRef>(HashIdentity.Structural)

                        tdef
                        |> Morphs.morphILTypeRefsInILTypeDefMemoized TcGlobals.IsInEmbeddableKnownSet (fun tref ->
                            trefs.Add(qualifyLocalTypeRef ilOrigTyRef.Scope tref) |> ignore
                            tref)
                        |> ignore

                        trefs

                    let enclosingAndSelfTypeRefs (tref: ILTypeRef) =
                        let names = [ yield! tref.Enclosing; tref.Name ]

                        [
                            for i in 0 .. tref.Enclosing.Length -> mkILNestedTyRef (tref.Scope, List.take i names, names[i])
                        ]

                    let isRelocated tref =
                        ilOrigTyRefsForProviderGeneratedTypesToRelocate.ContainsKey tref

                    let rec withoutRelocatedNestedTypes (tref: ILTypeRef) (tdef: ILTypeDef) =
                        tdef.With(
                            nestedTypes =
                                mkILTypeDefs
                                    [
                                        for ntdef in tdef.NestedTypes do
                                            let ntref = mkILTyRefInTyRef (tref, ntdef.Name)

                                            if not (isRelocated ntref) then
                                                withoutRelocatedNestedTypes ntref ntdef
                                    ]
                        )

                    // The outermost non-public definition staying in place that encloses 'tref', behind public ones only.
                    let tryFindHelperOf tref =
                        let rec loop trefs =
                            match trefs with
                            | [] -> ValueNone
                            | tref :: rest ->
                                match allTypeDefsInProviderGeneratedAssemblies.TryGetValue tref with
                                | true, tdef when not (isRelocated tref) ->
                                    match tdef.Access with
                                    | ILTypeDefAccess.Public
                                    | ILTypeDefAccess.Nested ILMemberAccess.Public -> loop rest
                                    | _ -> ValueSome(struct (tref, tdef))
                                | _ -> ValueNone

                        if allTypeDefsInProviderGeneratedAssemblies.ContainsKey tref then
                            loop (enclosingAndSelfTypeRefs tref)
                        else
                            ValueNone

                    // Non-public provided definitions staying in place, reachable from a relocated subtree, with the type refs each holds.
                    let reachableHelpers (subtreeOrigTyRefs: ILTypeRef list) =
                        let helpers =
                            Collections.Generic.Dictionary<ILTypeRef, struct (ILTypeDef * Collections.Generic.HashSet<ILTypeRef>)>(
                                HashIdentity.Structural
                            )

                        let rec visit (trefs: seq<ILTypeRef>) =
                            for tref in trefs do
                                match tryFindHelperOf tref with
                                | ValueSome(struct (helper, tdef)) when not (helpers.ContainsKey helper) ->
                                    let tdef = withoutRelocatedNestedTypes helper tdef
                                    let refs = typeRefsOf helper tdef
                                    helpers[helper] <- struct (tdef, refs)
                                    visit refs
                                | _ -> ()

                        for tref in subtreeOrigTyRefs do
                            match allTypeDefsInProviderGeneratedAssemblies.TryGetValue tref with
                            | true, tdef -> visit (typeRefsOf tref (tdef.With(nestedTypes = emptyILTypeDefs)))
                            | _ -> ()

                        helpers

                    // Helpers that transitively refer to a definition which 'staticLinkMap' relocates elsewhere than this copy of
                    // the subtree, such as closures capturing 'this', must be copied, each copy referring to its own helpers.
                    let dependentHelperTypeDefs
                        (helpers: Collections.Generic.Dictionary<ILTypeRef, struct (ILTypeDef * Collections.Generic.HashSet<ILTypeRef>)>)
                        (relocatedElsewhere: Collections.Generic.HashSet<ILTypeRef>)
                        =
                        let dependents = Collections.Generic.HashSet<ILTypeRef>(HashIdentity.Structural)

                        let isDependent tref =
                            relocatedElsewhere.Contains tref
                            || enclosingAndSelfTypeRefs tref |> List.exists dependents.Contains

                        let mutable changed = true

                        while changed do
                            changed <- false

                            for KeyValue(helper, struct (_, refs)) in helpers do
                                if not (dependents.Contains helper) && Seq.exists isDependent refs then
                                    dependents.Add helper |> ignore
                                    changed <- true

                        [
                            for KeyValue(helper, struct (tdef, _)) in helpers do
                                if dependents.Contains helper then
                                    (helper, tdef)
                        ]

                    let rec relocatedTypeRefs ilOrigTyRef ilTgtTyRef (tdef: ILTypeDef) =
                        [
                            (ilOrigTyRef, ilTgtTyRef)
                            for ntdef in tdef.NestedTypes do
                                yield!
                                    relocatedTypeRefs
                                        (mkILTyRefInTyRef (ilOrigTyRef, ntdef.Name))
                                        (mkILTyRefInTyRef (ilTgtTyRef, ntdef.Name))
                                        ntdef
                        ]

                    let reachableHelpersOfRoot =
                        Collections.Generic.Dictionary<ILTypeRef, _>(HashIdentity.Structural)

                    let freshName (names: Collections.Generic.HashSet<string>) (name: string) =
                        Seq.initInfinite (fun i -> if i = 0 then name else $"{name}@{i}")
                        |> Seq.find names.Add

                    // Copies of nested helpers stay nested in the same enclosing definition, to keep access to its private members.
                    let nestedNamesInPlace =
                        Collections.Generic.Dictionary<ILTypeRef, Collections.Generic.HashSet<string>>(HashIdentity.Structural)

                    let freshNameInPlace (helper: ILTypeRef) =
                        let enclosing =
                            mkILNestedTyRef (
                                helper.Scope,
                                List.take (helper.Enclosing.Length - 1) helper.Enclosing,
                                List.last helper.Enclosing
                            )

                        let names =
                            match nestedNamesInPlace.TryGetValue enclosing with
                            | true, names -> names
                            | _ ->
                                let names =
                                    Collections.Generic.HashSet<string>(
                                        seq {
                                            for ntdef in allTypeDefsInProviderGeneratedAssemblies[enclosing].NestedTypes do
                                                ntdef.Name
                                        },
                                        StringComparer.Ordinal
                                    )

                                nestedNamesInPlace[enclosing] <- names
                                names

                        freshName names helper.Name

                    // Top-level helpers are copied under the copy's root, with names that are free among the root's nested types,
                    // nested helpers next to themselves.
                    let relocatedHelpers (ProviderGeneratedType(ilOrigTyRef, ilTgtTyRef, children)) subtree =
                        let relocatedElsewhere =
                            Collections.Generic.HashSet<ILTypeRef>(
                                seq {
                                    for ilOrigTyRef, ilTgtTyRef in subtree do
                                        match staticLinkMap.TryGetValue ilOrigTyRef with
                                        | true, v when v <> ilTgtTyRef -> ilOrigTyRef
                                        | _ -> ()
                                },
                                HashIdentity.Structural
                            )

                        if relocatedElsewhere.Count = 0 then
                            []
                        else
                            let helpers =
                                match reachableHelpersOfRoot.TryGetValue ilOrigTyRef with
                                | true, helpers -> helpers
                                | _ ->
                                    let helpers = reachableHelpers (List.map fst subtree)
                                    reachableHelpersOfRoot[ilOrigTyRef] <- helpers
                                    helpers

                            let nestedNames =
                                Collections.Generic.HashSet<string>(
                                    seq {
                                        for ProviderGeneratedType(_, childTgtTyRef, _) in children do
                                            childTgtTyRef.Name
                                    },
                                    StringComparer.Ordinal
                                )

                            [
                                for helper, tdef in dependentHelperTypeDefs helpers relocatedElsewhere do
                                    let helperTgtTyRef =
                                        if isNil helper.Enclosing then
                                            mkILTyRefInTyRef (ilTgtTyRef, freshName nestedNames helper.Name)
                                        else
                                            mkILNestedTyRef (ILScopeRef.Local, helper.Enclosing, freshNameInPlace helper)

                                    (helper, helperTgtTyRef, tdef)
                            ]

                    // Members of other definitions, whose signature names a definition that this copy relocates elsewhere than
                    // 'staticLinkMap' does, get a specialization matching the references from the copy. Each specialization
                    // goes where 'staticLinkMap' puts its definition, or in place.
                    let specializedMembers (rootStaticLinkMap: Collections.Generic.IDictionary<ILTypeRef, ILTypeRef>) =
                        let specialized =
                            Collections.Generic.HashSet<ILTypeRef>(
                                seq {
                                    for KeyValue(tref, tgt) in rootStaticLinkMap do
                                        match staticLinkMap.TryGetValue tref with
                                        | true, v when v = tgt -> ()
                                        | _ -> tref
                                },
                                HashIdentity.Structural
                            )

                        let tryFindLocation tref =
                            if rootStaticLinkMap.ContainsKey tref then
                                ValueNone
                            elif isRelocated tref then
                                match staticLinkMap.TryGetValue tref with
                                | true, tgt -> ValueSome(ValueSome tgt)
                                | _ -> ValueNone
                            elif enclosingAndSelfTypeRefs tref |> List.exists isRelocated then
                                ValueNone
                            else
                                ValueSome ValueNone

                        [
                            if specialized.Count > 0 then
                                for KeyValue(tref, tdef) in allTypeDefsInProviderGeneratedAssemblies do
                                    match tryFindLocation tref with
                                    | ValueNone -> ()
                                    | ValueSome tgt ->
                                        let namesSpecialized ty =
                                            let mutable found = false

                                            ty
                                            |> Morphs.morphILTypeRefsInILType (fun r ->
                                                found <- found || specialized.Contains(qualifyLocalTypeRef tref.Scope r)
                                                r)
                                            |> ignore

                                            found

                                        let mdefs =
                                            [
                                                for mdef in tdef.Methods do
                                                    if
                                                        not mdef.IsAbstract
                                                        && (namesSpecialized mdef.Return.Type
                                                            || mdef.Parameters |> List.exists (fun p -> namesSpecialized p.Type))
                                                    then
                                                        mdef
                                            ]

                                        let fdefs =
                                            [
                                                for fdef in tdef.Fields.AsList() do
                                                    if namesSpecialized fdef.FieldType then
                                                        fdef
                                            ]

                                        if not (mdefs.IsEmpty && fdefs.IsEmpty) then
                                            let tdef =
                                                tdef.With(
                                                    methods = mkILMethods mdefs,
                                                    fields = mkILFields fdefs,
                                                    nestedTypes = emptyILTypeDefs,
                                                    methodImpls = emptyILMethodImpls,
                                                    properties = emptyILProperties,
                                                    events = emptyILEvents
                                                )
                                                |> morphTypeDef tref rootStaticLinkMap

                                            (tref, tgt, tdef.Methods.AsList(), tdef.Fields.AsList())
                        ]

                    // Morph each root separately: two [<Generate>] declarations of one provided type need their own IL.
                    [
                        for ProviderGeneratedType(_, ilTgtTyRef, _) as node in tcImports.ProviderGeneratedTypeRoots do
                            let subtree =
                                [
                                    for ProviderGeneratedType(ilOrigTyRef, ilTgtTyRef, _) in providerGeneratedSubtree node do
                                        (ilOrigTyRef, ilTgtTyRef)
                                ]

                            let helpers = relocatedHelpers node subtree

                            let rootStaticLinkMap =
                                dict
                                    [
                                        for helper, helperTgtTyRef, tdef in helpers do
                                            yield! relocatedTypeRefs helper helperTgtTyRef tdef
                                        yield! subtree
                                    ]

                            let copyOf (helper, helperTgtTyRef: ILTypeRef, helperTypeDef) =
                                (morphTypeDef helper rootStaticLinkMap helperTypeDef).With(name = helperTgtTyRef.Name)

                            let helpersUnderRoot, helpersInPlace =
                                helpers |> List.partition (fun (helper, _, _) -> isNil helper.Enclosing)

                            let ilTypeDef =
                                let tdef = buildRelocatedGeneratedType rootStaticLinkMap node

                                tdef.With(
                                    nestedTypes =
                                        mkILTypeDefs
                                            [
                                                yield! tdef.NestedTypes.AsList()
                                                for helper, helperTgtTyRef, helperTypeDef in helpersUnderRoot do
                                                    // Assembly-wide, as copies nested elsewhere may use this copy too.
                                                    let helperTypeDef =
                                                        helperTypeDef.WithAccess(ILTypeDefAccess.Nested ILMemberAccess.Assembly)

                                                    copyOf (helper, helperTgtTyRef, helperTypeDef)
                                            ]
                                )

                            let specializedMembers = specializedMembers rootStaticLinkMap

                            // Helper copies in place and specialized members refer to this copy from outside its enclosing types.
                            let referencedFromOutside =
                                not (helpersInPlace.IsEmpty && specializedMembers.IsEmpty)

                            ((ilTgtTyRef, ilTypeDef, referencedFromOutside),
                             [
                                 for helper, _, _ as copy in helpersInPlace do
                                     (helper, copyOf copy)
                             ],
                             specializedMembers)
                    ]
                    |> List.unzip3

                let helperCopiesInPlace = List.concat helperCopiesInPlace

                let specializedMembers = List.concat specializedMembers

                let specializedMembersRelocated =
                    [
                        for _, tgt, mdefs, fdefs in specializedMembers do
                            match tgt with
                            | ValueSome tgt -> (tgt, mdefs, fdefs)
                            | ValueNone -> ()
                    ]

                let withMembers mdefs fdefs (tdef: ILTypeDef) =
                    tdef.With(
                        methods = mkILMethods [ yield! tdef.Methods.AsList(); yield! mdefs ],
                        fields = mkILFields [ yield! tdef.Fields.AsList(); yield! fdefs ]
                    )

                let pathOf (tref: ILTypeRef) = [ yield! tref.Enclosing; tref.Name ]

                let withAssemblyAccess (tdef: ILTypeDef) =
                    match tdef.Access with
                    | ILTypeDefAccess.Nested(ILMemberAccess.Private | ILMemberAccess.Family | ILMemberAccess.FamilyAndAssembly | ILMemberAccess.CompilerControlled) ->
                        tdef.WithAccess(ILTypeDefAccess.Nested ILMemberAccess.Assembly)
                    | _ -> tdef

                // Implant all the generated type definitions into the ilxMainModule (generating a new ilxMainModule)
                let ilxMainModule =

                    let newTypeDefs =
                        (ilxMainModule.TypeDefs, generatedILTypeDefs)
                        ||> List.fold (fun acc (ilTgtTyRef, td, referencedFromOutside) ->
                            if debugStaticLinking then
                                printfn "implanting '%s' at '%s'" td.Name ilTgtTyRef.QualifiedName

                            let acc = implantTypeDef ilGlobals false acc ilTgtTyRef.Enclosing td

                            if referencedFromOutside then
                                updateTypeDefAt withAssemblyAccess withAssemblyAccess acc ilTgtTyRef.Enclosing
                            else
                                acc)

                    let newTypeDefs =
                        (newTypeDefs, specializedMembersRelocated)
                        ||> List.fold (fun tdefs (tgt, mdefs, fdefs) -> updateTypeDefAt id (withMembers mdefs fdefs) tdefs (pathOf tgt))

                    { ilxMainModule with
                        TypeDefs = newTypeDefs
                    }

                // Remove any ILTypeDefs from the provider generated modules if they have been relocated because of a [<Generate>] declaration.
                let providerGeneratedILModules =
                    providerGeneratedILModules
                    |> List.map (fun (ccu, ilOrigScopeRef, ilModule) ->
                        let ilTypeDefsAfterRemovingRelocatedTypes =
                            let rec rw enc (tdefs: ILTypeDefs) =
                                mkILTypeDefs
                                    [
                                        for tdef in tdefs do
                                            let ilOrigTyRef = mkILNestedTyRef (ilOrigScopeRef, enc, tdef.Name)

                                            if not (ilOrigTyRefsForProviderGeneratedTypesToRelocate.ContainsKey ilOrigTyRef) then
                                                if debugStaticLinking then
                                                    printfn
                                                        "Keep provided type %s in place because it wasn't relocated"
                                                        ilOrigTyRef.QualifiedName

                                                tdef.With(nestedTypes = rw (enc @ [ tdef.Name ]) tdef.NestedTypes)
                                    ]

                            rw [] ilModule.TypeDefs

                        (ccu,
                         { ilModule with
                             TypeDefs = ilTypeDefsAfterRemovingRelocatedTypes
                         }
                         |> Morphs.morphILTypeRefsInILModuleMemoized
                             TcGlobals.IsInEmbeddableKnownSet
                             (rewriteTypeRef ilOrigScopeRef (dict []))
                         |> fun ilModule ->
                             { ilModule with
                                 TypeDefs =
                                     (ilModule.TypeDefs, helperCopiesInPlace)
                                     ||> List.fold (fun tdefs (helper, copy) ->
                                         if helper.Scope = ilOrigScopeRef then
                                             implantTypeDef ilGlobals true tdefs helper.Enclosing copy
                                         else
                                             tdefs)
                                     |> fun tdefs ->
                                         (tdefs, specializedMembers)
                                         ||> List.fold (fun tdefs (tref, tgt, mdefs, fdefs) ->
                                             if tgt.IsNone && tref.Scope = ilOrigScopeRef then
                                                 updateTypeDefAt id (withMembers mdefs fdefs) tdefs (pathOf tref)
                                             else
                                                 tdefs)
                             }))

                providerGeneratedILModules, ilxMainModule

            Morphs.disableMorphCustomAttributeData ()
#else
            let providerGeneratedILModules = []
#endif

            // Glue all this stuff into ilxMainModule
            let ilxMainModule, rewriteExternalRefsToLocalRefs =
                StaticLinkILModules(tcConfig, ilGlobals, tcImports, ilxMainModule, dependentILModules @ providerGeneratedILModules)

            // Rewrite type and assembly references
            let ilxMainModule =
                let isMscorlib = ilGlobals.primaryAssemblyName = PrimaryAssembly.Mscorlib.Name

                let validateTargetPlatform (scopeRef: ILScopeRef) =
                    let name = getNameOfScopeRef scopeRef

                    if (not isMscorlib && name = PrimaryAssembly.Mscorlib.Name) then
                        error (Error(FSComp.SR.fscStaticLinkingNoProfileMismatches (), rangeCmdArgs))

                    scopeRef

                let rewriteAssemblyRefsToMatchLibraries =
                    NormalizeAssemblyRefs(ctok, ilGlobals, tcImports)

                Morphs.morphILTypeRefsInILModuleMemoized
                    TcGlobals.IsInEmbeddableKnownSet
                    (Morphs.morphILScopeRefsInILTypeRef (
                        validateTargetPlatform
                        >> rewriteExternalRefsToLocalRefs
                        >> rewriteAssemblyRefsToMatchLibraries
                    ))
                    ilxMainModule

            ilxMainModule)
