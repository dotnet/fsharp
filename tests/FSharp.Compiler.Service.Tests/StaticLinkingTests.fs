[<Xunit.Collection(nameof FSharp.Test.NotThreadSafeResourceCollection)>]
module FSharp.Compiler.Service.Tests.StaticLinkingTests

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
        elif tref.Scope = ILScopeRef.Local && tref.Enclosing = [ lastCopy.Name ] then mkILTyRefInTyRef (ownCopy, tref.Name)
        else tref)

let retargetOfOwner (owner: ILTypeRef) =
    if owner = sharedAttribute then id else retargetToOwnCopy

[<Fact>]
let ``Attributes of a relocated copy keep the constructor signature of their owner`` () =
    let attrOf owner =
        mkILCustomAttribute (
            owner,
            [ enumOf lastCopy; PrimaryAssemblyILGlobals.typ_Type ],
            [ ILAttribElem.Int32 2; ILAttribElem.Type(Some(mkILNonGenericBoxedTy (inner lastCopy))) ],
            [ ("Other", enumOf lastCopy, true, ILAttribElem.Int32 3) ]
        )
    let sharedAttr = attrOf sharedAttribute
    let copyAttr copy = mkILTyRefInTyRef (copy, "CopyAttribute")
    let method =
        (mkILNonGenericStaticMethod ("M", ILMemberAccess.Public, [], mkILReturn ILType.Void, MethodBody.Abstract))
            .With(customAttrs = mkILCustomAttrs [ sharedAttr ])
    let tdef =
        mkILSimpleClass PrimaryAssemblyILGlobals
            (ownCopy.Name, ILTypeDefAccess.Public, mkILMethods [ method ], emptyILFields, emptyILTypeDefs,
             emptyILProperties, emptyILEvents,
             mkILCustomAttrs [ sharedAttr; attrOf (copyAttr lastCopy) ],
             ILTypeInit.BeforeField)

    Morphs.enableMorphCustomAttributeData ()
    let morphed =
        try Morphs.morphILTypesInILTypeDef (fun _ -> false) retargetToOwnCopy retargetOfOwner tdef
        finally Morphs.disableMorphCustomAttributeData ()

    let assertDecoded (attr: ILAttribute) (expectedOtherType: ILType) =
        match decodeILAttribData attr with
        | [ _; ILAttribElem.Type(Some typeOfValue) ], [ (_, otherType, _, _) ] ->
            Assert.Equal((inner ownCopy).QualifiedName, typeOfValue.TypeRef.QualifiedName)
            Assert.Equal(expectedOtherType.TypeRef.QualifiedName, otherType.TypeRef.QualifiedName)
        | data -> failwith $"Unexpected attribute data %A{data}"

    let morphedCopyAttr = morphed.CustomAttrs.AsList()[1]
    Assert.Equal(copyAttr ownCopy, morphedCopyAttr.Method.MethodRef.DeclaringTypeRef)
    Assert.Equal<ILType list>([ enumOf ownCopy; PrimaryAssemblyILGlobals.typ_Type ], morphedCopyAttr.Method.FormalArgTypes)
    assertDecoded morphedCopyAttr (enumOf ownCopy)

    for attr in [ morphed.CustomAttrs.AsList()[0]; (List.exactlyOne (morphed.Methods.AsList())).CustomAttrs.AsList()[0] ] do
        Assert.Equal<ILType list>([ enumOf lastCopy; PrimaryAssemblyILGlobals.typ_Type ], attr.Method.FormalArgTypes)
        assertDecoded attr (enumOf lastCopy)

[<Fact>]
let ``A nested type is canonically relocated into the canonical relocation of its enclosing type`` () =
    let root copy = ProviderGeneratedType(origType, copy, [ ProviderGeneratedType(inner origType, inner copy, []) ])
    // Roots checked in parallel interleave their records, leaving G and G.Inner last relocated into different copies.
    let ilTypeMap = dict [ (inner origType, inner lastCopy); (origType, ownCopy) ]

    let relocations = CanonicalRelocations [ ilTypeMap ] [ root ownCopy; root lastCopy ]

    Assert.Equal(2, relocations.Count)
    Assert.Equal(lastCopy, relocations[origType])
    Assert.Equal(inner lastCopy, relocations[inner origType])
