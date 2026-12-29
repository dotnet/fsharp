module FSharp.Compiler.Service.Tests.ILMorphTests

open Xunit
open FSharp.Compiler.AbstractIL
open FSharp.Compiler.AbstractIL.IL

// A copy G1 of a generative type whose last relocation is G3, carrying attributes of a shared type whose
// constructor takes the enum G3.E, see https://github.com/dotnet/fsharp/issues/37
let lastCopy = mkILTyRef (ILScopeRef.Local, "G3")
let ownCopy = mkILTyRef (ILScopeRef.Local, "G1")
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
    let attrs = mkILCustomAttrs [ mkILCustomAttribute (sharedAttribute, [ enumOf lastCopy ], [ ILAttribElem.Int32 2 ], []) ]
    let method =
        (mkILNonGenericStaticMethod ("M", ILMemberAccess.Public, [], mkILReturn ILType.Void, MethodBody.Abstract))
            .With(customAttrs = attrs)
    let tdef =
        mkILSimpleClass PrimaryAssemblyILGlobals
            (ownCopy.Name, ILTypeDefAccess.Public, mkILMethods [ method ], emptyILFields, emptyILTypeDefs,
             emptyILProperties, emptyILEvents, attrs, ILTypeInit.BeforeField)

    let morphed = Morphs.morphILTypesInILTypeDef (fun _ -> false) retargetToOwnCopy retargetOfOwner tdef

    for attr in [ yield! morphed.CustomAttrs.AsList(); yield! (List.exactlyOne (morphed.Methods.AsList())).CustomAttrs.AsList() ] do
        Assert.Equal<ILType list>([ enumOf lastCopy ], attr.Method.FormalArgTypes)
