// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

/// The ILX generator.
module internal FSharp.Compiler.IlxGenSupport

open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.TcGlobals

val mkLdfldMethodDef:
    ilMethName: string *
    iLAccess: ILMemberAccess *
    isStatic: bool *
    ilTy: ILType *
    ilFieldName: string *
    ilPropType: ILType *
    retTyAttrs: ILAttributes *
    customAttrs: ILAttribute list ->
        ILMethodDef

/// Empty under --reflectionfree.
val GetDynamicDependencyAttributes: g: TcGlobals -> memberTypes: int32 -> ilType: ILType -> ILAttribute list

/// One DynamicDependency(memberSignature, type) per member. Empty under --reflectionfree.
val GetDynamicDependencyOnMemberAttributes:
    g: TcGlobals -> memberNames: string list -> ilType: ILType -> ILAttribute list

val GenReadOnlyModReqIfNecessary: g: TcGlobals -> ty: TypedTree.TType -> ilTy: ILType -> ILType
val GenAdditionalAttributesForTy: g: TcGlobals -> ty: TypedTree.TType -> ILAttribute list
val GetReadOnlyAttribute: g: TcGlobals -> ILAttribute
val GetIsUnmanagedAttribute: g: TcGlobals -> ILAttribute
val GetNullableAttribute: g: TcGlobals -> nullnessInfos: TypedTree.NullnessInfo list -> ILAttribute
val GetNullableContextAttribute: g: TcGlobals -> byte -> ILAttribute
val GetNotNullWhenTrueAttribute: g: TcGlobals -> string array -> ILAttribute

/// Given a base name and a set of existing names, produce a unique name.
/// If baseName doesn't conflict, returns it as-is.
/// Otherwise appends "0", "1", "2", etc. until a unique name is found.
val ChooseUniqueName: baseName: string -> existingNames: Set<string> -> string
