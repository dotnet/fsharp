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

let duplicatedTypes =
    [ for t in [ typeof<Duplicated1>; typeof<Duplicated2>; typeof<OtherModule.Duplicated3> ] do
        t, [| "MyProperty"; "MyStaticProperty" |]
        for n in t.GetNestedTypes() do
            n, [| "InnerProperty" |] ]

let duplicatedTypeData = TheoryData<System.Type, string[]>(duplicatedTypes |> List.map (fun (t, properties) -> struct (t, properties)))

[<Theory; MemberData(nameof duplicatedTypeData)>]
let ``Accessors of a duplicated generative type belong to that type`` (t: System.Type, properties: string[]) =
    let flags =
        System.Reflection.BindingFlags.Public ||| System.Reflection.BindingFlags.NonPublic
        ||| System.Reflection.BindingFlags.Instance ||| System.Reflection.BindingFlags.Static
        ||| System.Reflection.BindingFlags.DeclaredOnly
    for name in properties do
        let getter = t.GetProperty(name, flags).GetMethod
        Assert.NotNull getter
        Assert.Equal(t, getter.DeclaringType)
    for e in t.GetEvents flags do
        Assert.Equal(t, e.AddMethod.DeclaringType)
        Assert.Equal(t, e.RemoveMethod.DeclaringType)

[<Fact>]
let ``Duplicated generative types are distinct and keep their behaviour`` () =
    Assert.Equal(6, duplicatedTypes |> List.map fst |> List.distinct |> List.length)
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

type MixedOther = BasicProvider.Mixed.BOther
type MixedContainer = BasicProvider.Mixed.Container

[<Fact>]
let ``Child of a synthetic container from another provided assembly references relocated types of its own assembly`` () =
    Assert.Equal("other", MixedContainer.BChild().OtherValue())
    Assert.Equal("other", MixedOther().Value)