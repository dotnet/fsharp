
namespace ProviderImplementation

open ProviderImplementation
open ProviderImplementation.ProvidedTypes
open FSharp.Quotations
open FSharp.Core.CompilerServices
open System.Reflection

[<TypeProvider>]
type BasicErasingProvider (config : TypeProviderConfig) as this =
    inherit TypeProviderForNamespaces (config, assemblyReplacementMap=[("BasicProvider.DesignTime", "BasicProvider")])

    let ns = "BasicProvider.Provided"
    let asm = Assembly.GetExecutingAssembly()

    // check we contain a copy of runtime files, and are not referencing the runtime DLL
    do assert (typeof<BasicProvider.Helpers.SomeRuntimeHelper>.Assembly.GetName().Name = asm.GetName().Name)

    let createTypes () =
        let myType = ProvidedTypeDefinition(asm, ns, "MyType", Some typeof<obj>)

        let ctor = ProvidedConstructor([], invokeCode = fun args -> <@@ "My internal state" :> obj @@>)
        myType.AddMember(ctor)

        let ctor2 = ProvidedConstructor([ProvidedParameter("InnerState", typeof<string>)], invokeCode = fun args -> <@@ (%%(args.[0]):string) :> obj @@>)
        myType.AddMember(ctor2)

        let innerState = ProvidedProperty("InnerState", typeof<string>, getterCode = fun args -> <@@ (%%(args.[0]) :> obj) :?> string @@>)
        myType.AddMember(innerState)

        let meth = ProvidedMethod("StaticMethod", [], typeof<BasicProvider.Helpers.SomeRuntimeHelper>, isStatic=true, invokeCode = (fun args -> Expr.Value(null, typeof<BasicProvider.Helpers.SomeRuntimeHelper>)))
        myType.AddMember(meth)

        let nameOf =
            let param = ProvidedParameter("p", typeof<Microsoft.FSharp.Quotations.Expr<int>>)
            param.AddCustomAttribute {
                new CustomAttributeData() with
                    member __.Constructor = typeof<ReflectedDefinitionAttribute>.GetConstructor([||])
                    member __.ConstructorArguments = [||] :> _
                    member __.NamedArguments = [||] :> _
            }
            ProvidedMethod("NameOf", [ param ], typeof<string>, isStatic = true, invokeCode = fun args ->
                <@@
                    match (%%args.[0]) : Microsoft.FSharp.Quotations.Expr<int> with
                    | Microsoft.FSharp.Quotations.Patterns.ValueWithName (_, _, n) -> n
                    | e -> failwithf "Invalid quotation argument (expected ValueWithName): %A" e
                @@>)
        myType.AddMember(nameOf)

        [myType]

    do
        this.AddNamespace(ns, createTypes())

[<TypeProvider>]
type BasicGenerativeProvider (config : TypeProviderConfig) as this =
    inherit TypeProviderForNamespaces (config, assemblyReplacementMap=[("BasicGenerativeProvider.DesignTime", "BasicProvider")])

    let ns = "BasicProvider"
    let asm = Assembly.GetExecutingAssembly()

    // check we contain a copy of runtime files, and are not referencing the runtime DLL
    do assert (typeof<BasicProvider.Helpers.SomeRuntimeHelper>.Assembly.GetName().Name = asm.GetName().Name)

    let createType typeName (count:int) =
        let asm = ProvidedAssembly()
        let myType = ProvidedTypeDefinition(asm, ns, typeName, Some typeof<obj>, isErased=false)

        let ctor = ProvidedConstructor([], invokeCode = fun args -> <@@ "My internal state" :> obj @@>)
        myType.AddMember(ctor)

        let ctor2 = ProvidedConstructor([ProvidedParameter("InnerState", typeof<string>)], invokeCode = fun args -> <@@ (%%(args.[1]):string) :> obj @@>)
        myType.AddMember(ctor2)

        for i in 1 .. count do
            let prop = ProvidedProperty("Property" + string i, typeof<int>, getterCode = fun args -> <@@ i @@>)
            myType.AddMember(prop)

        let meth = ProvidedMethod("StaticMethod", [], typeof<BasicProvider.Helpers.SomeRuntimeHelper>, isStatic=true, invokeCode = (fun args -> Expr.Value(null, typeof<BasicProvider.Helpers.SomeRuntimeHelper>)))
        myType.AddMember(meth)
        asm.AddTypes [ myType ]

        myType

    let myParamType =
        let t = ProvidedTypeDefinition(asm, ns, "GenerativeProvider", Some typeof<obj>, isErased=false)
        t.DefineStaticParameters( [ProvidedStaticParameter("Count", typeof<int>)], fun typeName args -> createType typeName (unbox<int> args.[0]))
        t

    // A generative type declared several times by the consumer, see https://github.com/dotnet/fsharp/issues/37
    let generativeType, generativeMatcher =
        let asm = ProvidedAssembly()
        let t = ProvidedTypeDefinition(asm, ns, "GenerativeType", Some typeof<obj>, isErased=false)
        let proxy = ProvidedTypeDefinition(asm, ns, "GenerativeTypeProxy", Some typeof<obj>, isErased=false)
        proxy.AddMember(ProvidedConstructor([ ProvidedParameter("value", typeof<obj>) ], invokeCode = fun _ -> <@@ () @@>))
        let typeT = this.TargetContext.ConvertSourceTypeToTarget typeof<System.Type>
        let proxyAttributeCtorT =
            this.TargetContext.ConvertSourceTypeToTarget(typeof<System.Diagnostics.DebuggerTypeProxyAttribute>).GetConstructor([| typeT |])
        t.AddCustomAttribute {
            new CustomAttributeData() with
                member _.Constructor = proxyAttributeCtorT
                member _.ConstructorArguments = [| CustomAttributeTypedArgument(typeT, proxy) |] :> _
                member _.NamedArguments = [||] :> _ }
        let ctor = ProvidedConstructor([], invokeCode = fun _ -> <@@ () @@>)
        t.AddMember ctor
        t.AddMember(ProvidedProperty("MyProperty", typeof<string>, getterCode = fun _ -> <@@ "inst" @@>))
        t.AddMember(ProvidedProperty("MyStaticProperty", typeof<string>, isStatic = true, getterCode = fun _ -> <@@ "static" @@>))
        let myMethod = ProvidedMethod("MyMethod", [], typeof<string>, invokeCode = fun _ -> <@@ "meth" @@>)
        t.AddMember myMethod
        t.AddMember(ProvidedMethod("Self", [], t, invokeCode = fun args -> args.[0]))
        t.AddMember(ProvidedMethod("SelfViaClosure", [], typeof<obj>, invokeCode = fun args ->
            let captureThis = Expr.Lambda(Var("i", typeof<int>), Expr.Coerce(args.[0], typeof<obj>))
            <@@ List.head (List.map (%%captureThis : int -> obj) [ 0 ]) @@>))
        t.AddMember(ProvidedEvent("MyEvent", typeof<System.EventHandler>, adderCode = (fun _ -> <@@ () @@>), removerCode = (fun _ -> <@@ () @@>)))
        let inner = ProvidedTypeDefinition("Inner", Some typeof<obj>, isErased=false)
        inner.AddMember(ProvidedConstructor([], invokeCode = fun _ -> <@@ () @@>))
        inner.AddMember(ProvidedProperty("InnerProperty", typeof<string>, getterCode = fun _ -> <@@ "inner" @@>))
        t.AddMember inner
        // A non-public helper whose name is also the name of a nested type of the type it depends on
        let helper = ProvidedTypeDefinition(asm, ns, "Helper", Some typeof<obj>, isErased=false)
        helper.SetAttributes(TypeAttributes.NotPublic ||| TypeAttributes.Class)
        let helperCtor = ProvidedConstructor([ ProvidedParameter("owner", t) ], invokeCode = fun _ -> <@@ () @@>)
        helper.AddMember helperCtor
        let helperNamesake = ProvidedTypeDefinition(ns + ".Helper", Some typeof<obj>, isErased=false)
        helperNamesake.SetAttributes(TypeAttributes.NotPublic ||| TypeAttributes.Class)
        t.AddMember helperNamesake
        t.AddMember(ProvidedMethod("MakeHelper", [], typeof<obj>, invokeCode = fun args -> Expr.Coerce(Expr.NewObject(helperCtor, [ args.[0] ]), typeof<obj>)))
        // A non-public helper nested in a public type that stays in place
        let util = ProvidedTypeDefinition(asm, ns, "GenerativeUtil", Some typeof<obj>, isErased=false)
        let utilHelper = ProvidedTypeDefinition("Helper", Some typeof<obj>, isErased=false)
        utilHelper.SetAttributes(TypeAttributes.NestedAssembly ||| TypeAttributes.Class)
        let utilHelperCtor = ProvidedConstructor([ ProvidedParameter("owner", t) ], invokeCode = fun _ -> <@@ () @@>)
        utilHelper.AddMember utilHelperCtor
        let utilSecret = ProvidedMethod("Secret", [], typeof<string>, isStatic = true, invokeCode = fun _ -> <@@ "secret" @@>)
        utilSecret.SetMethodAttrs(MethodAttributes.Private ||| MethodAttributes.Static)
        util.AddMember utilSecret
        let utilHelperReveal = ProvidedMethod("Reveal", [], typeof<string>, invokeCode = fun _ -> Expr.Call(utilSecret, []))
        utilHelper.AddMember utilHelperReveal
        // Private members whose signature names the duplicated type, called from the copied helper
        let utilSecretOwner = ProvidedMethod("SecretOwner", [ ProvidedParameter("owner", t) ], typeof<obj>, isStatic = true, invokeCode = fun args -> Expr.Coerce(args.[0], typeof<obj>))
        utilSecretOwner.SetMethodAttrs(MethodAttributes.Private ||| MethodAttributes.Static)
        util.AddMember utilSecretOwner
        let utilHelperRevealOwner = ProvidedMethod("RevealOwner", [ ProvidedParameter("owner", t) ], typeof<obj>, invokeCode = fun args -> Expr.Call(utilSecretOwner, [ args.[1] ]))
        utilHelper.AddMember utilHelperRevealOwner
        let utilHelperCallOwner = ProvidedMethod("CallOwner", [ ProvidedParameter("owner", t) ], typeof<string>, invokeCode = fun args -> Expr.Call(args.[1], myMethod, []))
        utilHelper.AddMember utilHelperCallOwner
        // A top-level non-public helper used by the nested one
        let revealer = ProvidedTypeDefinition(asm, ns, "GenerativeRevealer", Some typeof<obj>, isErased=false)
        revealer.SetAttributes(TypeAttributes.NotPublic ||| TypeAttributes.Class)
        let revealerCtor = ProvidedConstructor([ ProvidedParameter("owner", t) ], invokeCode = fun _ -> <@@ () @@>)
        revealer.AddMember revealerCtor
        let revealerReveal = ProvidedMethod("Reveal", [], typeof<string>, invokeCode = fun _ -> <@@ "revealed" @@>)
        revealer.AddMember revealerReveal
        let utilHelperRevealViaRevealer =
            ProvidedMethod("RevealViaRevealer", [ ProvidedParameter("owner", t) ], typeof<string>, invokeCode = fun args -> Expr.Call(Expr.NewObject(revealerCtor, [ args.[1] ]), revealerReveal, []))
        utilHelper.AddMember utilHelperRevealViaRevealer
        util.AddMember utilHelper
        t.AddMember(ProvidedMethod("MakeUtilHelper", [], typeof<obj>, invokeCode = fun args -> Expr.Coerce(Expr.NewObject(utilHelperCtor, [ args.[0] ]), typeof<obj>)))
        t.AddMember(ProvidedMethod("RevealViaUtilHelper", [], typeof<string>, invokeCode = fun args -> Expr.Call(Expr.NewObject(utilHelperCtor, [ args.[0] ]), utilHelperReveal, [])))
        t.AddMember(ProvidedMethod("RevealViaUtilHelperAndRevealer", [], typeof<string>, invokeCode = fun args -> Expr.Call(Expr.NewObject(utilHelperCtor, [ args.[0] ]), utilHelperRevealViaRevealer, [ args.[0] ])))
        t.AddMember(ProvidedMethod("RevealOwnerViaUtilHelper", [], typeof<obj>, invokeCode = fun args -> Expr.Call(Expr.NewObject(utilHelperCtor, [ args.[0] ]), utilHelperRevealOwner, [ args.[0] ])))
        t.AddMember(ProvidedMethod("CallOwnerViaUtilHelper", [], typeof<string>, invokeCode = fun args -> Expr.Call(Expr.NewObject(utilHelperCtor, [ args.[0] ]), utilHelperCallOwner, [ args.[0] ])))
        // Another generated type consuming the helper of the duplicated type
        let matcher = ProvidedTypeDefinition(asm, ns, "GenerativeMatcher", Some typeof<obj>, isErased=false)
        // Public members whose signature names the duplicated type, called from the duplicated type
        let matcherEcho = ProvidedMethod("Echo", [ ProvidedParameter("owner", t) ], typeof<obj>, isStatic = true, invokeCode = fun args -> Expr.Coerce(args.[0], typeof<obj>))
        matcher.AddMember matcherEcho
        let matcherAccept = ProvidedMethod("Accept", [ ProvidedParameter("owner", t) ], typeof<obj>, isStatic = true, invokeCode = fun args -> Expr.Call(matcherEcho, [ args.[0] ]))
        matcher.AddMember matcherAccept
        t.AddMember(ProvidedMethod("AcceptedByMatcher", [], typeof<obj>, invokeCode = fun args -> Expr.Call(matcherAccept, [ args.[0] ])))
        matcher.AddMember(ProvidedMethod("CastHelper", [ ProvidedParameter("value", typeof<obj>) ], typeof<obj>, isStatic = true, invokeCode = fun args -> Expr.Coerce(Expr.Coerce(args.[0], helper), typeof<obj>)))
        matcher.AddMember(ProvidedMethod("NewOwner", [], typeof<obj>, isStatic = true, invokeCode = fun _ -> Expr.Coerce(Expr.NewObject(ctor, []), typeof<obj>)))
        let matcherCapture = ProvidedMethod("Capture", [ ProvidedParameter("owner", t) ], typeof<obj>, isStatic = true, invokeCode = fun args ->
            let captureOwner = Expr.Lambda(Var("i", typeof<int>), Expr.Coerce(args.[0], typeof<obj>))
            <@@ List.head (List.map (%%captureOwner : int -> obj) [ 0 ]) @@>)
        matcher.AddMember matcherCapture
        t.AddMember(ProvidedMethod("CapturedByMatcher", [], typeof<obj>, invokeCode = fun args -> Expr.Call(matcherCapture, [ args.[0] ])))
        // A shared interface whose member names the duplicated type, implemented by a shared type holding it in fields
        let contract = ProvidedTypeDefinition(asm, ns, "GenerativeContract", None, isErased=false)
        contract.SetAttributes(TypeAttributes.Public ||| TypeAttributes.Interface ||| TypeAttributes.Abstract)
        let contractAccept = ProvidedMethod("Accept", [ ProvidedParameter("owner", t) ], typeof<obj>, invokeCode = fun _ -> <@@ null : obj @@>)
        contractAccept.SetMethodAttrs(MethodAttributes.Public ||| MethodAttributes.Abstract ||| MethodAttributes.Virtual ||| MethodAttributes.NewSlot ||| MethodAttributes.HideBySig)
        contract.AddMember contractAccept
        let holder = ProvidedTypeDefinition(asm, ns, "GenerativeHolder", Some typeof<obj>, isErased=false)
        let holderOwner = ProvidedField("owner", t)
        holder.AddMember holderOwner
        let holderDefault = ProvidedField("Default", t)
        holderDefault.SetFieldAttributes(FieldAttributes.Public ||| FieldAttributes.Static)
        holder.AddMember holderDefault
        let holderInitDefault = ProvidedMethod("InitDefault", [], typeof<System.Void>, isStatic = true, invokeCode = fun _ -> Expr.FieldSet(holderDefault, Expr.NewObject(ctor, [])))
        holder.AddMember holderInitDefault
        let holderCtor = ProvidedConstructor([ ProvidedParameter("owner", t) ], invokeCode = fun args -> Expr.FieldSet(args.[0], holderOwner, args.[1]))
        holder.AddMember holderCtor
        let holderGetOwner = ProvidedMethod("GetOwner", [], typeof<obj>, invokeCode = fun args -> Expr.Coerce(Expr.FieldGet(args.[0], holderOwner), typeof<obj>))
        holder.AddMember holderGetOwner
        let holderAccept = ProvidedMethod("Accept", [ ProvidedParameter("owner", t) ], typeof<obj>, invokeCode = fun args -> Expr.Coerce(args.[1], typeof<obj>))
        holderAccept.SetMethodAttrs(MethodAttributes.Public ||| MethodAttributes.Virtual ||| MethodAttributes.Final ||| MethodAttributes.NewSlot ||| MethodAttributes.HideBySig)
        holder.AddMember holderAccept
        holder.AddInterfaceImplementation contract
        t.AddMember(ProvidedMethod("OwnerViaHolder", [], typeof<obj>, invokeCode = fun args -> Expr.Call(Expr.NewObject(holderCtor, [ args.[0] ]), holderGetOwner, [])))
        t.AddMember(ProvidedMethod("HolderDefault", [], typeof<obj>, invokeCode = fun _ -> Expr.Sequential(Expr.Call(holderInitDefault, []), Expr.Coerce(Expr.FieldGet holderDefault, typeof<obj>))))
        t.AddMember(ProvidedMethod("AcceptedViaContract", [], typeof<obj>, invokeCode = fun args -> Expr.Call(Expr.Coerce(Expr.NewObject(holderCtor, [ args.[0] ]), contract), contractAccept, [ args.[0] ])))
        asm.AddTypes [ t; proxy; helper; util; revealer; matcher; contract; holder ]
        t, matcher

    do
        this.AddNamespace(ns, [myParamType; generativeType; generativeMatcher])

/// A generative type that is in none of the provided assemblies, whose nested type comes from another provided assembly.
type SyntheticContainerType(ns: string, name: string, asm: Assembly, baseType: System.Type, nested: System.Type[]) =
    inherit System.Reflection.TypeDelegator(baseType)
    override _.Name = name
    override _.Namespace = ns
    override _.FullName = ns + "." + name
    override _.Assembly = asm
    override _.BaseType = baseType
    override this.UnderlyingSystemType = this :> System.Type
    override _.GetAttributeFlagsImpl() = TypeAttributes.Public ||| TypeAttributes.Class
    override _.GetNestedTypes(_: BindingFlags) = nested
    override _.GetNestedType(n: string, _: BindingFlags) = nested |> Array.tryFind (fun t -> t.Name = n) |> Option.toObj
    override _.GetConstructors(_: BindingFlags) = [||]
    override _.GetMethods(_: BindingFlags) = [||]
    override _.GetProperties(_: BindingFlags) = [||]
    override _.GetEvents(_: BindingFlags) = [||]
    override _.GetFields(_: BindingFlags) = [||]
    override _.GetMembers(_: BindingFlags) = [||]
    override _.GetInterfaces() = [||]
    override _.GetCustomAttributesData() = [||] :> System.Collections.Generic.IList<_>
    override this.Equals(o: obj) = obj.ReferenceEquals(this, o)
    override this.Equals(o: System.Type) = obj.ReferenceEquals(this, o)
    override _.GetHashCode() = hash (ns, name)

[<TypeProvider>]
type MixedAssemblyProvider (config : TypeProviderConfig) =
    let ns = "BasicProvider.Mixed"
    let inner = new TypeProviderForNamespaces(config, assemblyReplacementMap=[("BasicProvider.DesignTime", "BasicProvider")])

    do
        let asmA = ProvidedAssembly()
        let marker = ProvidedTypeDefinition(asmA, ns, "Marker", Some typeof<obj>, isErased=false)
        asmA.AddTypes [ marker ]

        let asmB = ProvidedAssembly()
        let other = ProvidedTypeDefinition(asmB, ns, "BOther", Some typeof<obj>, isErased=false)
        let otherCtor = ProvidedConstructor([], invokeCode = fun _ -> <@@ () @@>)
        other.AddMember otherCtor
        let otherValue = ProvidedProperty("Value", typeof<string>, getterCode = fun _ -> <@@ "other" @@>)
        other.AddMember otherValue
        let outer = ProvidedTypeDefinition(asmB, ns, "BOuter", Some typeof<obj>, isErased=false)
        let child = ProvidedTypeDefinition("BChild", Some typeof<obj>, isErased=false)
        child.AddMember(ProvidedConstructor([], invokeCode = fun _ -> <@@ () @@>))
        child.AddMember(ProvidedMethod("OtherValue", [], typeof<string>, invokeCode = fun _ -> Expr.PropertyGet(Expr.NewObject(otherCtor, []), otherValue)))
        child.AddMember(ProvidedMethod("SelfViaClosure", [], typeof<obj>, invokeCode = fun args ->
            let captureThis = Expr.Lambda(Var("i", typeof<int>), Expr.Coerce(args.[0], typeof<obj>))
            <@@ List.head (List.map (%%captureThis : int -> obj) [ 0 ]) @@>))
        outer.AddMember child
        // A non-public type staying in place, whose nested type is relocated under a synthetic container
        let hidden = ProvidedTypeDefinition(asmB, ns, "BHidden", Some typeof<obj>, isErased=false)
        hidden.SetAttributes(TypeAttributes.NotPublic ||| TypeAttributes.Class)
        let hiddenChild = ProvidedTypeDefinition("N", Some typeof<obj>, isErased=false)
        hiddenChild.AddMember(ProvidedConstructor([], invokeCode = fun _ -> <@@ () @@>))
        hiddenChild.AddMember(ProvidedMethod("Self", [], hiddenChild, invokeCode = fun args -> args.[0]))
        hidden.AddMember hiddenChild
        // A type whose nested type is also relocated under a synthetic container, and a non-public helper referring to the type only
        let owner = ProvidedTypeDefinition(asmB, ns, "BOwner", Some typeof<obj>, isErased=false)
        let ownerCtor = ProvidedConstructor([], invokeCode = fun _ -> <@@ () @@>)
        owner.AddMember ownerCtor
        let owned = ProvidedTypeDefinition("Owned", Some typeof<obj>, isErased=false)
        let ownedCtor = ProvidedConstructor([], invokeCode = fun _ -> <@@ () @@>)
        owned.AddMember ownedCtor
        let makeOwned = ProvidedMethod("MakeOwned", [], owned, invokeCode = fun _ -> Expr.NewObject(ownedCtor, []))
        owner.AddMember makeOwned
        owned.AddMember(ProvidedMethod("MakeSibling", [], typeof<obj>, invokeCode = fun _ -> Expr.Coerce(Expr.Call(Expr.NewObject(ownerCtor, []), makeOwned, []), typeof<obj>)))
        owner.AddMember owned
        let ownerHelper = ProvidedTypeDefinition(asmB, ns, "BOwnerHelper", Some typeof<obj>, isErased=false)
        ownerHelper.SetAttributes(TypeAttributes.NotPublic ||| TypeAttributes.Class)
        let ownerHelperCtor = ProvidedConstructor([ ProvidedParameter("owner", owner) ], invokeCode = fun _ -> <@@ () @@>)
        ownerHelper.AddMember ownerHelperCtor
        owner.AddMember(ProvidedMethod("MakeHelper", [], typeof<obj>, invokeCode = fun args -> Expr.Coerce(Expr.NewObject(ownerHelperCtor, [ args.[0] ]), typeof<obj>)))
        let ownerMatcher = ProvidedTypeDefinition(asmB, ns, "BOwnerMatcher", Some typeof<obj>, isErased=false)
        ownerMatcher.AddMember(ProvidedMethod("CastHelper", [ ProvidedParameter("value", typeof<obj>) ], typeof<obj>, isStatic = true, invokeCode = fun args -> Expr.Coerce(Expr.Coerce(args.[0], ownerHelper), typeof<obj>)))
        ownerMatcher.AddMember(ProvidedMethod("NewOwner", [], typeof<obj>, isStatic = true, invokeCode = fun _ -> Expr.Coerce(Expr.NewObject(ownerCtor, []), typeof<obj>)))
        asmB.AddTypes [ outer; other; hidden; owner; ownerHelper; ownerMatcher ]

        inner.AddNamespace(ns, [ marker; outer; other; hidden; owner; ownerMatcher ])

    let invalidate = Event<System.EventHandler, System.EventArgs>()

    let providedNamespace =
        lazy
            let innerTypes =
                (inner :> ITypeProvider).GetNamespaces()
                |> Array.collect (fun n -> n.GetTypes())

            let innerType name = innerTypes |> Array.find (fun t -> t.Name = name)
            let child = (innerType "BOuter").GetNestedType("BChild", BindingFlags.Public ||| BindingFlags.NonPublic)
            let marker = innerType "Marker"
            let container = SyntheticContainerType(ns, "Container", marker.Assembly, marker.BaseType, [| child |]) :> System.Type
            let hiddenChild = (innerType "BHidden").GetNestedType("N", BindingFlags.Public ||| BindingFlags.NonPublic)
            let hiddenContainer = SyntheticContainerType(ns, "HiddenContainer", marker.Assembly, marker.BaseType, [| hiddenChild |]) :> System.Type
            let owned = (innerType "BOwner").GetNestedType("Owned", BindingFlags.Public ||| BindingFlags.NonPublic)
            let ownedContainer = SyntheticContainerType(ns, "OwnedContainer", marker.Assembly, marker.BaseType, [| owned |]) :> System.Type
            let types = Array.append (innerTypes |> Array.filter (fun t -> t.Name <> "BHidden")) [| container; hiddenContainer; ownedContainer |]

            { new IProvidedNamespace with
                member _.NamespaceName = ns
                member _.GetNestedNamespaces() = [||]
                member _.GetTypes() = types
                member _.ResolveTypeName name = types |> Array.tryFind (fun t -> t.Name = name) |> Option.toObj }

    interface ITypeProvider with
        [<CLIEvent>]
        member _.Invalidate = invalidate.Publish
        member _.GetNamespaces() = [| providedNamespace.Value |]
        member _.GetStaticParameters t = (inner :> ITypeProvider).GetStaticParameters t
        member _.ApplyStaticArguments(t, names, args) = (inner :> ITypeProvider).ApplyStaticArguments(t, names, args)
        member _.GetInvokerExpression(m, args) = (inner :> ITypeProvider).GetInvokerExpression(m, args)
        member _.GetGeneratedAssemblyContents asm = (inner :> ITypeProvider).GetGeneratedAssemblyContents asm

    interface System.IDisposable with
        member _.Dispose() = (inner :> System.IDisposable).Dispose()

