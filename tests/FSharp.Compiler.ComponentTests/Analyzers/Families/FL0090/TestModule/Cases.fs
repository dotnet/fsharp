// Parity: Project-name heuristics use the output assembly name because ProjectContext does not expose ProjectFileName.
module FL0090_TestModuleCases

open System


type TestAttribute() = inherit Attribute()
type TestFixtureAttribute() = inherit Attribute()
type TestClassAttribute() = inherit Attribute()
type TestMethodAttribute() = inherit Attribute()

module ``Async_RunSynchronously may be used in module with tests`` =

    let foo () =
        async {
            return ()
        }
        |> Async.RunSynchronously

    [<TestClass>]
    type FooTest () =
        [<TestMethod>]
        member this.Foo() =
            ()
