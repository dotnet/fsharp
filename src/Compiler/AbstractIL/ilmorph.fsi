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

/// The type reference in this module to a type named by attribute data, which names a nested type 'A+B' without
/// enclosing types, and an enum type in the primary assembly without an assembly name.
val localILTypeRefOfAttribData: ILTypeRef -> ILTypeRef

/// Morph the types throughout a type definition and its nested types. The formal signature of a member
/// reference, and of a custom attribute constructor together with the types of its enum arguments, is morphed by
/// the function given for the declaring type of the member, so that it keeps matching the definition of the member.
val morphILTypesInILTypeDef:
    (string -> bool) -> (ILType -> ILType) -> (ILTypeRef -> ILType -> ILType) -> ILTypeDef -> ILTypeDef

val morphILScopeRefsInILModuleMemoized: (string -> bool) -> (ILScopeRef -> ILScopeRef) -> ILModuleDef -> ILModuleDef

val morphILInstrsInILCode: (ILInstr -> ILInstr list) -> ILCode -> ILCode

val enableMorphCustomAttributeData: unit -> unit
val disableMorphCustomAttributeData: unit -> unit
