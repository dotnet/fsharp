// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

/// Optional static linking of all DLLs that depend on the F# Library, plus other specified DLLs
module internal FSharp.Compiler.StaticLinking

open Internal.Utilities.Library
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.CompilerConfig
open FSharp.Compiler.CompilerImports
open FSharp.Compiler.TcGlobals

#if !NO_TYPEPROVIDERS
/// The relocation that references to each provider-generated type are rewritten to. A type declared by several
/// [<Generate>] type abbreviations takes the relocation of the last of the given roots declaring it, together with
/// its nested types.
val CanonicalRelocations:
    ilTypeMaps: System.Collections.Generic.IDictionary<ILTypeRef, ILTypeRef> list ->
    roots: FSharp.Compiler.TypeProviders.ProviderGeneratedType list ->
        System.Collections.Generic.IDictionary<ILTypeRef, ILTypeRef>
#endif

// Compute a static linker. This only captures tcImports (a large data structure) if
// static linking is enabled. Normally this is not the case, which lets us collect tcImports
// prior to this point.
val StaticLink:
    ctok: CompilationThreadToken * tcConfig: TcConfig * tcImports: TcImports * tcGlobals: TcGlobals ->
        (ILModuleDef -> ILModuleDef)
