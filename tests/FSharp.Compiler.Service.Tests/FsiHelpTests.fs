namespace FSharp.Compiler.UnitTests

open FSharp.Compiler.Text
open FSharp.Test.Assert
open Xunit

module FsiHelpTests =

    [<Fact>]
    let ``Can get help for FSharp.Compiler.Xml.PreXmlDoc.Create`` () =
        match FSharp.Compiler.Interactive.FsiHelp.Logic.Quoted.tryGetHelp <@ FSharp.Compiler.Xml.PreXmlDoc.Create @> with
        | ValueSome h ->
            h.Assembly |> shouldBe "FSharp.Compiler.Service.dll"
            h.FullName |> shouldBe "FSharp.Compiler.Xml.PreXmlDoc.Create"

            h.Summary
            |> shouldBe "Create a PreXmlDoc from a collection of unprocessed lines"
        | ValueNone -> Assert.True(false, "No xml documentation found")

    [<Fact>]
    let ``Can get help for FSharp.Compiler.Syntax.SyntaxNodes.tryPickLast`` () =
        match FSharp.Compiler.Interactive.FsiHelp.Logic.Quoted.tryGetHelp <@ FSharp.Compiler.Syntax.SyntaxNodes.tryPickLast @> with
        | ValueSome h ->
            h.Assembly |> shouldBe "FSharp.Compiler.Service.dll"
            h.FullName |> shouldBe "FSharp.Compiler.Syntax.SyntaxNodesModule.tryPickLast"
            Assert.StartsWith("Applies the given function to each node of the AST and ", h.Summary)
            h.Parameters |> shouldNotBeEmpty
            h.Returns.IsSome |> shouldBeTrue
            h.Examples |> shouldNotBeEmpty
        | ValueNone -> Assert.True(false, "No xml documentation found")

    [<Fact>]
    let ``Can get help for FSComp.SR.considerUpcast`` () =
        match FSharp.Compiler.Interactive.FsiHelp.Logic.Quoted.tryGetHelp <@ (FSComp.SR.considerUpcast: string * string -> int * RichText) @> with
        | ValueSome h ->
            h.Assembly |> shouldBe "FSharp.Compiler.Service.dll"
            h.FullName |> shouldBe "FSComp.SR.considerUpcast"
            Assert.StartsWith("The conversion from %s to %s is a compile-time safe upcast", h.Summary)
        | ValueNone -> Assert.True(false, "No xml documentation found")

    [<Fact>]
    let ``Can get help for FSharp.Test.ReflectionHelper.shouldn't`` () =
        match FSharp.Compiler.Interactive.FsiHelp.Logic.Quoted.tryGetHelp <@ FSharp.Test.ReflectionHelper.shouldn't @> with
        | ValueSome h ->
            h.Assembly |> shouldBe "FSharp.Test.Utilities.dll"
            h.FullName |> shouldBe "FSharp.Test.ReflectionHelper.shouldn't"
            Assert.StartsWith("Assert that function f ", h.Summary)
        | ValueNone -> Assert.True(false, "No xml documentation found")

    [<Fact>]
    let ``Can't get help for non-identifier`` () =
        match FSharp.Compiler.Interactive.FsiHelp.Logic.Quoted.tryGetHelp <@ 23 @> with
        | ValueSome h -> Assert.True(false, "No xml documentation expected")
        | ValueNone -> ()

    /// <summary>Returns <see langword="true"/> for any input.</summary>
    /// <remarks><para>The input can be <see langword="null"/>.</para></remarks>
    /// <param name="input"><para>Ignored, even when it is <see langword="null"/>.</para></param>
    /// <returns>Always <see langword="true"/>.</returns>
    /// <exception cref="T:System.ArgumentException">Never, whatever <see cref="T:System.Object"/> is passed.</exception>
    /// <example>
    ///   <code>returnsTrue null</code>
    ///   Evaluates to <see langword="true"/>.
    /// </example>
    let returnsTrue (input: obj) = true

    [<Fact>]
    let ``Help keeps the word of see in every description`` () =
        match FSharp.Compiler.Interactive.FsiHelp.Logic.Quoted.tryGetHelp <@ returnsTrue @> with
        | ValueSome h ->
            h.Summary |> shouldBe "Returns true for any input."
            h.Remarks |> shouldBe (Some "The input can be null.")
            h.Returns |> shouldBe (Some "Always true.")
            h.Parameters |> shouldBe [ "input", "Ignored, even when it is null." ]
            h.Exceptions |> shouldBe [ "System.ArgumentException", "Never, whatever System.Object is passed." ]
            h.Examples |> shouldBe [ "returnsTrue null", "Evaluates to true." ]
        | ValueNone -> Assert.True(false, "No xml documentation found")

    /// <summary>Returns <paramref name="input"/> as a <typeparamref name="T"/>.</summary>
    /// <example>
    ///   <code>echo 1</code>
    /// </example>
    let echo<'T> (input: 'T) = input

    [<Fact>]
    let ``Help reads paramref and typeparamref as the names they give`` () =
        match FSharp.Compiler.Interactive.FsiHelp.Logic.Quoted.tryGetHelp <@ echo<int> @> with
        | ValueSome h -> h.Summary |> shouldBe "Returns input as a T."
        | ValueNone -> Assert.True(false, "No xml documentation found")

    [<Fact>]
    let ``Help keeps the code of an example for the next call`` () =
        for _ in 1..2 do
            match FSharp.Compiler.Interactive.FsiHelp.Logic.Quoted.tryGetHelp <@ echo<int> @> with
            | ValueSome h -> h.Examples |> shouldBe [ "echo 1", "" ]
            | ValueNone -> Assert.True(false, "No xml documentation found")
