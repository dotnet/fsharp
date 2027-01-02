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

// Relocated once, while its members name GenerativeType.
type Matcher = BasicProvider.GenerativeMatcher

let duplicatedRoots = [ typeof<Duplicated1>; typeof<Duplicated2>; typeof<OtherModule.Duplicated3> ]

let duplicatedTypeData =
    TheoryData<System.Type, string[], string[]>(
        [ for t in duplicatedRoots do
            struct (t, [| "MyProperty"; "MyStaticProperty" |], [| "MyEvent" |])
            struct (t.GetNestedType "Inner", [| "InnerProperty" |], [||]) ])

[<Theory; MemberData(nameof duplicatedTypeData)>]
let ``Accessors of a duplicated generative type belong to that type`` (t: System.Type, properties: string[], events: string[]) =
    let flags =
        System.Reflection.BindingFlags.Public ||| System.Reflection.BindingFlags.Instance
        ||| System.Reflection.BindingFlags.Static ||| System.Reflection.BindingFlags.DeclaredOnly
    for name in properties do
        let property = t.GetProperty(name, flags)
        Assert.NotNull property
        Assert.Equal(t, property.GetMethod.DeclaringType)
    for name in events do
        let event = t.GetEvent(name, flags)
        Assert.NotNull event
        Assert.Equal(t, event.AddMethod.DeclaringType)
        Assert.Equal(t, event.RemoveMethod.DeclaringType)

[<Fact>]
let ``Duplicated generative types are distinct and keep their behaviour`` () =
    Assert.Equal(3, duplicatedRoots |> List.distinct |> List.length)
    Assert.Equal("inst", Duplicated1().MyProperty)
    Assert.Equal("static", Duplicated2.MyStaticProperty)
    Assert.Equal("meth", OtherModule.Duplicated3().MyMethod())
    Assert.IsType<Duplicated1>(Duplicated1().Self()) |> ignore
    Assert.IsType<Duplicated2>(Duplicated2().Self()) |> ignore
    Assert.IsType<OtherModule.Duplicated3>(OtherModule.Duplicated3().Self()) |> ignore
    Assert.IsType<Duplicated1.Inner>(Duplicated1().MakeInner()) |> ignore
    Assert.IsType<Duplicated2.Inner>(Duplicated2().MakeInner()) |> ignore

[<Fact>]
let ``Duplicated generative types keep using the types they share`` () =
    for d in [ box (Duplicated1()); Duplicated2(); OtherModule.Duplicated3() ] do
        let call name = d.GetType().GetMethod(name).Invoke(d, [||])
        Assert.Same(d, call "SelfViaClosure")
        Assert.Same(d, call "AcceptedByMatcher")
        Assert.NotNull(call "MakeHelper")

[<Fact>]
let ``typeof attribute values of duplicated generative types name the nested type of their copy`` () =
    for t in duplicatedRoots do
        let proxy =
            t.GetCustomAttributesData()
            |> Seq.find (fun a -> a.AttributeType = typeof<System.Diagnostics.DebuggerTypeProxyAttribute>)
        Assert.Equal(t.GetNestedType "Inner", proxy.ConstructorArguments[0].Value :?> System.Type)

[<Fact>]
let ``Nested types of duplicated generative types construct their enclosing copy`` () =
    Assert.IsType<Duplicated1.Inner>(Duplicated1.Inner().MakeSibling()) |> ignore
    Assert.IsType<Duplicated2.Inner>(Duplicated2.Inner().MakeSibling()) |> ignore
    Assert.IsType<OtherModule.Duplicated3.Inner>(OtherModule.Duplicated3.Inner().MakeSibling()) |> ignore
