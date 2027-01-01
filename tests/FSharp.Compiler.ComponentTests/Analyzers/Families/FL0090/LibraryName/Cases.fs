// Parity: Project-name heuristics use the output assembly name because ProjectContext does not expose ProjectFileName.
module FL0090_LibraryNameCases

open System


type TestAttribute() = inherit Attribute()
type TestFixtureAttribute() = inherit Attribute()
type TestClassAttribute() = inherit Attribute()
type TestMethodAttribute() = inherit Attribute()

module ``Async_RunSynchronously may be used in NUnit test code`` =

    [<TestFixture>]
    type FooTest () =
        [<Test>]
        member this.Foo() =
            async {
                return ()
            }
            |> Async.RunSynchronously
