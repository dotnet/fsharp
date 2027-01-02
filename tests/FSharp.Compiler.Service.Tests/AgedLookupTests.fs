module FSharp.Compiler.Service.Tests.AgedLookupTests

open System
open System.Runtime.CompilerServices
open Internal.Utilities.Collections
open Xunit

type private Lookup = AgedLookup<unit, string, obj>

let private areSimilar (key1: string, key2: string) =
    String.Equals(key1, key2, StringComparison.OrdinalIgnoreCase)

// A separate frame, so that only the lookup holds the value
[<MethodImpl(MethodImplOptions.NoInlining)>]
let private put (lookup: Lookup) key = lookup.Put((), key, obj ())

[<MethodImpl(MethodImplOptions.NoInlining)>]
let private keptKeys (lookup: Lookup) =
    [| "a"; "b"; "c" |]
    |> Array.filter (fun key -> lookup.TryPeekKeyValue((), key).IsSome)

[<Fact>]
let ``A lookup of the youngest entry compares one key`` () =
    let comparisons = ref 0

    let lookup =
        Lookup(
            5,
            areSimilar =
                fun keys ->
                    comparisons.Value <- comparisons.Value + 1
                    areSimilar keys
        )

    [| "a"; "b"; "c" |] |> Array.iter (put lookup)
    comparisons.Value <- 0

    Assert.True(lookup.TryGet((), "c").IsSome)
    Assert.Equal(1, comparisons.Value)

[<Fact>]
let ``A lookup makes its entry the youngest`` () =
    let lookup = Lookup(2, areSimilar = areSimilar, keepMax = 2)
    [| "a"; "b" |] |> Array.iter (put lookup)
    Assert.True(lookup.TryGet((), "a").IsSome)

    put lookup "c"

    Assert.Equal<string[]>([| "a"; "c" |], keptKeys lookup)

[<Fact>]
let ``A peek leaves the order as it is`` () =
    let lookup = Lookup(2, areSimilar = areSimilar, keepMax = 2)
    [| "a"; "b" |] |> Array.iter (put lookup)
    Assert.True(lookup.TryPeekKeyValue((), "a").IsSome)

    put lookup "c"

    Assert.Equal<string[]>([| "b"; "c" |], keptKeys lookup)

[<Fact>]
let ``A new entry replaces the similar one`` () =
    let lookup = Lookup(5, areSimilar = areSimilar)
    [| "a"; "b"; "A" |] |> Array.iter (put lookup)

    match lookup.TryGetKeyValue((), "a") with
    | ValueSome(struct (key, _)) -> Assert.Equal("A", key)
    | ValueNone -> Assert.Fail "The entry is missing"

    lookup.Remove((), "a")
    Assert.Equal<string[]>([| "b" |], keptKeys lookup)

[<Fact>]
let ``Only the youngest entries are held strongly`` () =
    let lookup = Lookup(2, areSimilar = areSimilar)
    [| "a"; "b"; "c" |] |> Array.iter (put lookup)

    GC.Collect()
    Assert.Equal<string[]>([| "b"; "c" |], keptKeys lookup)

    lookup.Resize((), 1)
    GC.Collect()
    Assert.Equal<string[]>([| "c" |], keptKeys lookup)
