module FSharp.Compiler.Service.Tests.StaticLinkingTests

open System.Collections.Generic
open Xunit
open FSharp.Compiler.AbstractIL
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.StaticLinking
open FSharp.Compiler.TypeProviders

// Copies G1 and G3 of a generative type G declared twice, see https://github.com/dotnet/fsharp/issues/37
let origType = mkILTyRef (ILScopeRef.Local, "G")
let lastCopy = mkILTyRef (ILScopeRef.Local, "G3")
let ownCopy = mkILTyRef (ILScopeRef.Local, "G1")
let inner copy = mkILTyRefInTyRef (copy, "Inner")
let sharedAttribute = mkILTyRef (ILScopeRef.Local, "SharedAttribute")
let enumOf copy = mkILNonGenericValueTy (mkILTyRefInTyRef (copy, "E"))

let retargetToOwnCopy =
    Morphs.morphILTypeRefsInILType (fun tref ->
        if tref = lastCopy then ownCopy
        elif tref.Enclosing = [ lastCopy.Name ] then mkILTyRefInTyRef (ownCopy, tref.Name)
        else tref)

let retargetOfOwner (owner: ILTypeRef) =
    if owner = sharedAttribute then id else retargetToOwnCopy

[<Fact>]
let ``Attributes of a relocated copy keep the constructor signature of their shared owner`` () =
    let attr =
        mkILCustomAttribute (
            sharedAttribute,
            [ enumOf lastCopy; PrimaryAssemblyILGlobals.typ_Type ],
            [ ILAttribElem.Int32 2; ILAttribElem.Type(Some(mkILNonGenericBoxedTy lastCopy)) ],
            [ ("Other", enumOf lastCopy, true, ILAttribElem.Int32 3) ]
        )
    let attrs = mkILCustomAttrs [ attr ]
    let method =
        (mkILNonGenericStaticMethod ("M", ILMemberAccess.Public, [], mkILReturn ILType.Void, MethodBody.Abstract))
            .With(customAttrs = attrs)
    let tdef =
        mkILSimpleClass PrimaryAssemblyILGlobals
            (ownCopy.Name, ILTypeDefAccess.Public, mkILMethods [ method ], emptyILFields, emptyILTypeDefs,
             emptyILProperties, emptyILEvents, attrs, ILTypeInit.BeforeField)

    Morphs.enableMorphCustomAttributeData ()
    let morphed =
        try Morphs.morphILTypesInILTypeDef (fun _ -> false) retargetToOwnCopy retargetOfOwner tdef
        finally Morphs.disableMorphCustomAttributeData ()

    for attr in [ yield! morphed.CustomAttrs.AsList(); yield! (List.exactlyOne (morphed.Methods.AsList())).CustomAttrs.AsList() ] do
        Assert.Equal<ILType list>([ enumOf lastCopy; PrimaryAssemblyILGlobals.typ_Type ], attr.Method.FormalArgTypes)
        match decodeILAttribData attr with
        | [ _; ILAttribElem.Type(Some typeOfValue) ], [ (_, otherType, _, _) ] ->
            Assert.Equal(ownCopy.QualifiedName, typeOfValue.TypeRef.QualifiedName)
            Assert.Equal((enumOf lastCopy).TypeRef.QualifiedName, otherType.TypeRef.QualifiedName)
        | data -> failwith $"Unexpected attribute data %A{data}"

[<Fact>]
let ``A nested type is canonically relocated into the canonical relocation of its enclosing type`` () =
    let root copy = ProviderGeneratedType(origType, copy, [ ProviderGeneratedType(inner origType, inner copy, []) ])
    // Roots checked in parallel interleave their records, leaving G and G.Inner last relocated into different copies.
    let ilTypeMap = dict [ (inner origType, inner lastCopy); (origType, ownCopy) ]

    let relocations = CanonicalRelocations [ ilTypeMap ] [ root ownCopy; root lastCopy ]

    Assert.Equal<KeyValuePair<ILTypeRef, ILTypeRef> list>(
        [ KeyValuePair(inner origType, inner lastCopy); KeyValuePair(origType, lastCopy) ],
        List.ofSeq relocations)
