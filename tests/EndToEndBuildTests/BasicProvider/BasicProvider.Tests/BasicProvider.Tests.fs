#if INTERACTIVE
#r @"../test/BasicProvider.dll"
#endif

module BasicProviderTests

open BasicProvider.Provided
open Xunit

[<Fact>]
let ``Default constructor should create instance`` () =
    Assert.Equal("My internal state", MyType().InnerState)

[<Fact>]
let ``Constructor with parameter should create instance`` () =
    Assert.Equal("override", MyType("override").InnerState)

[<Fact>]
let ``Method with ReflectedDefinition parameter should get its name`` () =
    let myValue = 2
    Assert.Equal("myValue", MyType.NameOf(myValue))

type Generative2 = BasicProvider.GenerativeProvider<2>
type Generative4 = BasicProvider.GenerativeProvider<4>

[<Fact>]
let ``Can access properties of generative provider 2`` () =
    let obj = Generative2()
    Assert.Equal(obj.Property1, 1)
    Assert.Equal(obj.Property2, 2)

[<Fact>]
let ``Can access properties of generative provider 4`` () =
    let obj = Generative4()
    Assert.Equal(obj.Property1, 1)
    Assert.Equal(obj.Property2, 2)
    Assert.Equal(obj.Property3, 3)
    Assert.Equal(obj.Property4, 4)


type Duplicated1 = BasicProvider.GenerativeType
type Duplicated2 = BasicProvider.GenerativeType

module OtherModule =
    type Duplicated3 = BasicProvider.GenerativeType

module private PrivateModule1 =
    type Private = BasicProvider.GenerativeType

// Declared last, so that other provided types refer to this copy.
module private PrivateModule2 =
    type Private = BasicProvider.GenerativeType

let duplicatedRoots =
    [ typeof<Duplicated1>; typeof<Duplicated2>; typeof<OtherModule.Duplicated3>; typeof<PrivateModule1.Private>; typeof<PrivateModule2.Private> ]

let duplicatedTypes =
    [ for t in duplicatedRoots do
        t, [| "MyProperty"; "MyStaticProperty" |], [| "MyEvent" |]
        for n in t.GetNestedTypes() do
            n, [| "InnerProperty" |], [||] ]

let duplicatedTypeData =
    TheoryData<System.Type, string[], string[]>(duplicatedTypes |> List.map (fun (t, properties, events) -> struct (t, properties, events)))

[<Theory; MemberData(nameof duplicatedTypeData)>]
let ``Accessors of a duplicated generative type belong to that type`` (t: System.Type, properties: string[], events: string[]) =
    let flags =
        System.Reflection.BindingFlags.Public ||| System.Reflection.BindingFlags.NonPublic
        ||| System.Reflection.BindingFlags.Instance ||| System.Reflection.BindingFlags.Static
        ||| System.Reflection.BindingFlags.DeclaredOnly
    for name in properties do
        let property = t.GetProperty(name, flags)
        Assert.NotNull property
        Assert.NotNull property.GetMethod
        Assert.Equal(t, property.GetMethod.DeclaringType)
    for name in events do
        let event = t.GetEvent(name, flags)
        Assert.NotNull event
        Assert.Equal(t, event.AddMethod.DeclaringType)
        Assert.Equal(t, event.RemoveMethod.DeclaringType)

[<Fact>]
let ``Attribute arguments of a duplicated generative type name provided types that stay in place without their temporary assembly`` () =
    for t in duplicatedRoots do
        let proxy = Assert.Single(t.GetCustomAttributes(typeof<System.Diagnostics.DebuggerTypeProxyAttribute>, false)) :?> System.Diagnostics.DebuggerTypeProxyAttribute
        Assert.Equal("BasicProvider.GenerativeTypeProxy", proxy.ProxyTypeName.Split(',').[0])

    // Test hosts resolve unknown assembly names leniently, so check the serialized type name itself.
    let image = System.Text.Encoding.UTF8.GetString(System.IO.File.ReadAllBytes typeof<Duplicated1>.Assembly.Location)
    Assert.Contains("BasicProvider.GenerativeTypeProxy", image, System.StringComparison.Ordinal)
    Assert.DoesNotContain("BasicProvider.GenerativeTypeProxy, ", image, System.StringComparison.Ordinal)

[<Fact>]
let ``Duplicated generative types are distinct and keep their behaviour`` () =
    Assert.Equal(10, duplicatedTypes |> List.map (fun (t, _, _) -> t) |> List.distinct |> List.length)
    Assert.Equal("inst", Duplicated1().MyProperty)
    Assert.Equal("static", Duplicated2.MyStaticProperty)
    Assert.Equal("meth", OtherModule.Duplicated3().MyMethod())
    Assert.IsType<Duplicated1>(Duplicated1().Self()) |> ignore
    Assert.IsType<Duplicated2>(Duplicated2().Self()) |> ignore
    Assert.IsType<OtherModule.Duplicated3>(OtherModule.Duplicated3().Self()) |> ignore

[<Fact>]
let ``Closures capturing this in duplicated generative types capture their own copy`` () =
    let d1, d2, d3 = Duplicated1(), Duplicated2(), OtherModule.Duplicated3()
    Assert.Same(d1, d1.SelfViaClosure())
    Assert.Same(d2, d2.SelfViaClosure())
    Assert.Same(d3, d3.SelfViaClosure())
    Assert.NotNull(d1.MakeHelper())
    Assert.NotNull(d2.MakeHelper())
    Assert.NotNull(d3.MakeHelper())

[<Fact>]
let ``Non-public helpers nested in public types are copied with each duplicated generative type`` () =
    Assert.NotNull(Duplicated1().MakeUtilHelper())
    Assert.NotNull(Duplicated2().MakeUtilHelper())
    Assert.NotNull(OtherModule.Duplicated3().MakeUtilHelper())
    Assert.Equal("secret", Duplicated1().RevealViaUtilHelper())
    Assert.Equal("secret", Duplicated2().RevealViaUtilHelper())
    Assert.Equal("secret", OtherModule.Duplicated3().RevealViaUtilHelper())
    Assert.Equal("revealed", Duplicated1().RevealViaUtilHelperAndRevealer())
    Assert.Equal("revealed", Duplicated2().RevealViaUtilHelperAndRevealer())
    Assert.Equal("revealed", OtherModule.Duplicated3().RevealViaUtilHelperAndRevealer())

[<Fact>]
let ``Members of types staying in place accept each duplicated generative type naming them`` () =
    let d1, d2, d3 = Duplicated1(), Duplicated2(), OtherModule.Duplicated3()
    Assert.Same(d1, d1.RevealOwnerViaUtilHelper())
    Assert.Same(d2, d2.RevealOwnerViaUtilHelper())
    Assert.Same(d3, d3.RevealOwnerViaUtilHelper())
    Assert.Same(d1, d1.AcceptedByMatcher())
    Assert.Same(d2, d2.AcceptedByMatcher())
    Assert.Same(d3, d3.AcceptedByMatcher())

[<Fact>]
let ``Duplicated generative types reach shared members whose signature names them`` () =
    for d in [ box (Duplicated1()); Duplicated2(); OtherModule.Duplicated3(); PrivateModule1.Private(); PrivateModule2.Private() ] do
        let call name = d.GetType().GetMethod(name).Invoke(d, [||])
        Assert.Same(d, call "CapturedByMatcher")
        Assert.Same(d, call "AcceptedViaContract")
        Assert.Same(d, call "OwnerViaHolder")
        Assert.NotNull(call "HolderDefault")

[<Fact>]
let ``Copies of a duplicated generative type in a private module stay accessible to their helpers`` () =
    let p1, p2 = PrivateModule1.Private(), PrivateModule2.Private()
    Assert.Equal("secret", p1.RevealViaUtilHelper())
    Assert.Equal("secret", p2.RevealViaUtilHelper())
    Assert.Same(p1, p1.RevealOwnerViaUtilHelper())
    Assert.Same(p2, p2.RevealOwnerViaUtilHelper())
    Assert.Same(p1, p1.AcceptedByMatcher())
    Assert.Same(p2, p2.AcceptedByMatcher())
    Assert.Equal("meth", p1.CallOwnerViaUtilHelper())
    Assert.Equal("meth", p2.CallOwnerViaUtilHelper())

type Matcher = BasicProvider.GenerativeMatcher

[<Fact>]
let ``Shared generative types keep their public surface`` () =
    Assert.NotNull(typeof<Matcher>.GetMethod("Echo"))

[<Fact>]
let ``Other generative types recognize the helpers of the duplicated generative type they refer to`` () =
    // Matcher refers to one copy of GenerativeType only, so helpers of the other copies are foreign to it, as those copies are.
    let owner = Matcher.NewOwner()
    Assert.Contains(owner.GetType(), duplicatedRoots)
    let helper = owner.GetType().GetMethod("MakeHelper").Invoke(owner, [||])
    Assert.Same(helper, Matcher.CastHelper helper)

type MixedOther = BasicProvider.Mixed.BOther
type MixedContainer = BasicProvider.Mixed.Container
type MixedOuter = BasicProvider.Mixed.BOuter

[<Fact>]
let ``Child of a synthetic container from another provided assembly references relocated types of its own assembly`` () =
    Assert.Equal("other", MixedContainer.BChild().OtherValue())
    Assert.Equal("other", MixedOther().Value)
    let viaContainer, viaOuter = MixedContainer.BChild(), MixedOuter.BChild()
    Assert.Same(viaContainer, viaContainer.SelfViaClosure())
    Assert.Same(viaOuter, viaOuter.SelfViaClosure())

type Hidden1 = BasicProvider.Mixed.HiddenContainer
type Hidden2 = BasicProvider.Mixed.HiddenContainer

[<Fact>]
let ``Duplicated children of a non-public type staying in place keep their own self references`` () =
    Assert.IsType<Hidden1.N>(Hidden1.N().Self()) |> ignore
    Assert.IsType<Hidden2.N>(Hidden2.N().Self()) |> ignore

type MixedOwner = BasicProvider.Mixed.BOwner
// Declared after MixedOwner, so Owned relocates here, while BOwner relocates to MixedOwner.
type MixedOwnedContainer = BasicProvider.Mixed.OwnedContainer
type MixedOwnerMatcher = BasicProvider.Mixed.BOwnerMatcher

[<Fact>]
let ``A helper referring only to a type whose nested type is relocated elsewhere stays shared`` () =
    let owner = MixedOwnerMatcher.NewOwner() :?> MixedOwner
    let helper = owner.MakeHelper()
    Assert.Same(helper, MixedOwnerMatcher.CastHelper helper)
    Assert.NotNull(MixedOwnedContainer.Owned())
    Assert.NotNull(MixedOwner.Owned())

[<Fact>]
let ``A relocated nested type calls a factory of its enclosing type relocated elsewhere`` () =
    Assert.NotNull(MixedOwnedContainer.Owned().MakeSibling())
