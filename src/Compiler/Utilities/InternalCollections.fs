// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace Internal.Utilities.Collections

open System

[<Struct; NoEquality; NoComparison>]
type internal ValueStrength<'T when 'T: not struct> =
    | Strong of strong: 'T
    | Weak of weak: WeakReference<'T>

type internal AgedLookup<'Token, 'Key, 'Value when 'Value: not struct>(keepStrongly: int, areSimilar, ?requiredToKeep, ?keepMax: int) =
    /// The items stored, the youngest last. Some caches are read without a lock, so an update replaces the array and never changes it.
    let mutable refs: struct ('Key * ValueStrength<'Value>)[] = [||]

    let mutable keepStrongly = keepStrongly

    // The 75 here determines how long the list should be passed the end of strongly held
    // references. Some operations are O(N) and we don't want to let things get out of
    // hand.
    let keepMax = defaultArg keepMax 75
    let mutable keepMax = max keepStrongly keepMax
    let requiredToKeep = defaultArg requiredToKeep (fun _ -> false)

    /// How many garbage collections there were when the items that had been collected were last left out. There can be more of
    /// them only after another one, and then the next lookup leaves them out, or their keys would stay.
    let mutable collections = GC.CollectionCount 0

    /// The value, unless it has been collected.
    let tryGetValue strength =
        match strength with
        | Strong value -> ValueSome value
        | Weak weakReference ->
            match weakReference.TryGetTarget() with
            | true, value -> ValueSome value
            | _ -> ValueNone

    /// Look up the given key among the first <c>count</c> items, starting with the youngest.
    let rec TryPeekKeyValueImpl (refs: struct ('Key * ValueStrength<'Value>)[], count, key) =
        if count = 0 then
            ValueNone
        else
            let index = count - 1
            let struct (similarKey, strength) = refs[index]

            match tryGetValue strength with
            | ValueSome value when areSimilar (key, similarKey) -> ValueSome(struct (index, similarKey, value))
            | _ -> TryPeekKeyValueImpl(refs, index, key)

    /// Leave out the item at the given index and the weak ones that have been collected. The result holds the others.
    let FilterAndHold (refs: struct ('Key * ValueStrength<'Value>)[], excludedIndex) =
        collections <- GC.CollectionCount 0
        let data = ResizeArray(refs.Length + 1)

        for index in 0 .. refs.Length - 1 do
            if index <> excludedIndex then
                let struct (key, strength) = refs[index]

                match tryGetValue strength with
                | ValueSome value -> data.Add(struct (key, value))
                | ValueNone -> ()

        data

    /// Hold all the items but those similar to the key.
    let RemoveImpl (tok: 'Token, key) =
        ignore tok // reading 'refs' requires a token
        let data = FilterAndHold(refs, -1)

        data.RemoveAll(fun (struct (similarKey, _)) -> areSimilar (key, similarKey))
        |> ignore

        data

    let AssignWithStrength (tok: 'Token, data: ResizeArray<struct ('Key * 'Value)>) =
        for index in data.Count - max 0 keepMax - 1 .. -1 .. 0 do // Delete the oldest items above the limit
            let struct (_, value) = data[index]

            if not (requiredToKeep value) then
                data.RemoveAt index

        let weakThreshold = data.Count - keepStrongly // Weaken everything less than this threshold

        ignore tok // Updating refs requires tok

        refs <-
            Array.init data.Count (fun index ->
                let struct (key, value) = data[index]

                if index < weakThreshold && not (requiredToKeep value) then
                    struct (key, Weak(WeakReference<_>(value)))
                else
                    struct (key, Strong value))

    member al.TryPeekKeyValue(tok: 'Token, key) =
        ignore tok // reading 'refs' requires a token
        let refs = refs

        // Returns the original key value as well since it may be different depending on equality test.
        match TryPeekKeyValueImpl(refs, refs.Length, key) with
        | ValueSome(struct (_, similarKey, value)) -> ValueSome(struct (similarKey, value))
        | ValueNone -> ValueNone

    member al.TryGetKeyValue(tok: 'Token, key) =
        ignore tok // reading 'refs' requires a token
        let refs = refs
        let mayHaveCollected = GC.CollectionCount 0 <> collections

        match TryPeekKeyValueImpl(refs, refs.Length, key) with
        | ValueSome(struct (index, similarKey, value)) ->
            // If the result existed, move it to the end of the list (more likely to keep it)
            if index < refs.Length - 1 || mayHaveCollected then
                let data = FilterAndHold(refs, index)
                data.Add(struct (similarKey, value))
                AssignWithStrength(tok, data)

            ValueSome(struct (similarKey, value))
        | ValueNone ->
            if mayHaveCollected then
                AssignWithStrength(tok, FilterAndHold(refs, -1))

            ValueNone

    member al.TryGet(tok, key) =
        match al.TryGetKeyValue(tok, key) with
        | ValueSome(struct (_, value)) -> ValueSome value
        | ValueNone -> ValueNone

    member al.Put(tok, key, value) =
        let data = RemoveImpl(tok, key)
        data.Add(struct (key, value))
        AssignWithStrength(tok, data) // This will remove extras

    member al.Remove(tok, key) =
        AssignWithStrength(tok, RemoveImpl(tok, key))

    member al.Clear(tok: 'Token) =
        ignore tok // Updating refs requires tok
        refs <- [||]

    member al.Resize(tok, newKeepStrongly, ?newKeepMax) =
        let newKeepMax = defaultArg newKeepMax 75
        keepStrongly <- newKeepStrongly
        keepMax <- max newKeepStrongly newKeepMax
        AssignWithStrength(tok, FilterAndHold(refs, -1))

type internal MruCache<'Token, 'Key, 'Value when 'Value: not struct>
    (keepStrongly, areSame, ?isStillValid: 'Key * 'Value -> bool, ?areSimilar, ?requiredToKeep, ?keepMax) =

    /// Default behavior of <c>areSimilar</c> function is areSame.
    let areSimilar = defaultArg areSimilar areSame

    let cache =
        AgedLookup<'Token, 'Key, 'Value>(
            keepStrongly = keepStrongly,
            areSimilar = areSimilar,
            ?keepMax = keepMax,
            ?requiredToKeep = requiredToKeep
        )

    /// Whether or not this result value is still valid.
    let isStillValid = defaultArg isStillValid (fun _ -> true)

    member bc.ContainsSimilarKey(tok, key) = cache.TryPeekKeyValue(tok, key).IsSome

    member bc.TryGetAny(tok, key) =
        match cache.TryPeekKeyValue(tok, key) with
        | ValueSome(struct (similarKey, value)) when areSame (similarKey, key) -> ValueSome value
        | _ -> ValueNone

    member bc.TryGet(tok, key) =
        match cache.TryGetKeyValue(tok, key) with
        | ValueSome(struct (similarKey, value)) when areSame (similarKey, key) && isStillValid (key, value) -> ValueSome value
        | _ -> ValueNone

    member bc.TryGetSimilarAny(tok, key) = cache.TryGet(tok, key)

    member bc.TryGetSimilar(tok, key) =
        match cache.TryGet(tok, key) with
        | ValueSome value when isStillValid (key, value) -> ValueSome value
        | _ -> ValueNone

    member bc.Set(tok, key: 'Key, value: 'Value) = cache.Put(tok, key, value)

    member bc.RemoveAnySimilar(tok, key) = cache.Remove(tok, key)

    member bc.Clear(tok) = cache.Clear(tok)

    member bc.Resize(tok, newKeepStrongly, ?newKeepMax) =
        cache.Resize(tok, newKeepStrongly, ?newKeepMax = newKeepMax)
