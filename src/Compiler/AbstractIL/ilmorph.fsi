// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

/// A set of "IL rewrites" ("morphs").  These map each sub-construct
/// of particular ILTypeDefs.  The morphing functions are passed
/// some details about the context in which the item being
/// morphed occurs, e.g. the module being morphed itself, the
/// ILTypeDef (possibly nested) where the item occurs,
/// the ILMethodDef (if any) where the item occurs. etc.
module internal FSharp.Compiler.AbstractIL.Morphs

open FSharp.Compiler.AbstractIL.IL

/// Morph each scope reference inside a type signature.
val morphILScopeRefsInILTypeRef: (ILScopeRef -> ILScopeRef) -> ILTypeRef -> ILTypeRef

/// Morph each ILTypeRef inside an ILType
val morphILTypeRefsInILType: (ILTypeRef -> ILTypeRef) -> ILType -> ILType

/// Morph all type references throughout an entire module.
val morphILTypeRefsInILModuleMemoized: (string -> bool) -> (ILTypeRef -> ILTypeRef) -> ILModuleDef -> ILModuleDef

/// Morph all type references throughout a type definition and its nested types.
val morphILTypeRefsInILTypeDefMemoized: (string -> bool) -> (ILTypeRef -> ILTypeRef) -> ILTypeDef -> ILTypeDef

/// Morph all types throughout a type definition and its nested types, those of a member reference with the function
/// given for the type ref declaring the member.
val morphILTypesInILTypeDefByMemberOwner:
    (string -> bool) -> (ILType -> ILType) -> (ILTypeRef -> ILType -> ILType) -> ILTypeDef -> ILTypeDef

/// Morph all types throughout a module, those of a member reference with the function given for the type ref declaring the member.
val morphILTypesInILModuleByMemberOwner:
    (string -> bool) -> (ILType -> ILType) -> (ILTypeRef -> ILType -> ILType) -> ILModuleDef -> ILModuleDef

val morphILScopeRefsInILModuleMemoized: (string -> bool) -> (ILScopeRef -> ILScopeRef) -> ILModuleDef -> ILModuleDef

val morphILInstrsInILCode: (ILInstr -> ILInstr list) -> ILCode -> ILCode

val enableMorphCustomAttributeData: unit -> unit
val disableMorphCustomAttributeData: unit -> unit
