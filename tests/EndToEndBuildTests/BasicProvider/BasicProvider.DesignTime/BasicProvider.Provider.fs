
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
        let ctor = ProvidedConstructor([], invokeCode = fun _ -> <@@ () @@>)
        t.AddMember ctor
        t.AddMember(ProvidedProperty("MyProperty", typeof<string>, getterCode = fun _ -> <@@ "inst" @@>))
        t.AddMember(ProvidedProperty("MyStaticProperty", typeof<string>, isStatic = true, getterCode = fun _ -> <@@ "static" @@>))
        t.AddMember(ProvidedMethod("MyMethod", [], typeof<string>, invokeCode = fun _ -> <@@ "meth" @@>))
        t.AddMember(ProvidedMethod("Self", [], t, invokeCode = fun args -> args.[0]))
        t.AddMember(ProvidedEvent("MyEvent", typeof<System.EventHandler>, adderCode = (fun _ -> <@@ () @@>), removerCode = (fun _ -> <@@ () @@>)))
        t.AddMember(ProvidedMethod("SelfViaClosure", [], typeof<obj>, invokeCode = fun args ->
            let captureThis = Expr.Lambda(Var("i", typeof<int>), Expr.Coerce(args.[0], typeof<obj>))
            <@@ List.head (List.map (%%captureThis : int -> obj) [ 0 ]) @@>))
        let inner = ProvidedTypeDefinition("Inner", Some typeof<obj>, isErased=false)
        let innerCtor = ProvidedConstructor([], invokeCode = fun _ -> <@@ () @@>)
        inner.AddMember innerCtor
        inner.AddMember(ProvidedProperty("InnerProperty", typeof<string>, getterCode = fun _ -> <@@ "inner" @@>))
        t.AddMember inner
        t.AddCustomAttribute
            { new CustomAttributeData() with
                member _.Constructor = typeof<System.Diagnostics.DebuggerTypeProxyAttribute>.GetConstructor [| typeof<System.Type> |]
                member _.ConstructorArguments = upcast [| CustomAttributeTypedArgument(typeof<System.Type>, inner) |]
                member _.NamedArguments = upcast [||] }
        let makeInner = ProvidedMethod("MakeInner", [], inner, invokeCode = fun _ -> Expr.NewObject(innerCtor, []))
        t.AddMember makeInner
        inner.AddMember(ProvidedMethod("MakeSibling", [], typeof<obj>, invokeCode = fun _ -> Expr.Coerce(Expr.Call(Expr.NewObject(ctor, []), makeInner, []), typeof<obj>)))
        // Types staying shared between all copies, whose members name the duplicated type
        let helper = ProvidedTypeDefinition(asm, ns, "GenerativeHelper", Some typeof<obj>, isErased=false)
        helper.SetAttributes(TypeAttributes.NotPublic ||| TypeAttributes.Class)
        let helperCtor = ProvidedConstructor([ ProvidedParameter("owner", t) ], invokeCode = fun _ -> <@@ () @@>)
        helper.AddMember helperCtor
        t.AddMember(ProvidedMethod("MakeHelper", [], typeof<obj>, invokeCode = fun args -> Expr.Coerce(Expr.NewObject(helperCtor, [ args.[0] ]), typeof<obj>)))
        let matcher = ProvidedTypeDefinition(asm, ns, "GenerativeMatcher", Some typeof<obj>, isErased=false)
        let matcherAccept = ProvidedMethod("Accept", [ ProvidedParameter("owner", t) ], typeof<obj>, isStatic = true, invokeCode = fun args -> Expr.Coerce(args.[0], typeof<obj>))
        matcher.AddMember matcherAccept
        t.AddMember(ProvidedMethod("AcceptedByMatcher", [], typeof<obj>, invokeCode = fun args -> Expr.Call(matcherAccept, [ args.[0] ])))
        asm.AddTypes [ t; helper; matcher ]
        t, matcher

    do
        this.AddNamespace(ns, [myParamType; generativeType; generativeMatcher])

