---
title: Pending breaking changes
category: Release Notes
categoryindex: 600
index: 5
---
# Breaking Changes in Query Expression Fixes

## AnonymousObject Structural Equality 🔴

`AnonymousObject<T>` types now implement `Equals`/`GetHashCode` with structural equality.

**Impact:** Code using these as Dictionary keys with identity semantics will see different behavior.

```fsharp
let a = AnonymousObject(1, 2)
let b = AnonymousObject(1, 2)
a.Equals(b)  // Was: false, Now: true
```

**Why:** Fixes #7885, #47 - join/groupBy with tuple keys now work correctly.

---

## Expression Tree Structure Changes 🟡

### F# operators on primitive types become what C# has

```fsharp
<@ fun (x: float) -> abs x @>
// Was: Call(Operators.Abs$W, ToFSharpFunc(..), x)
// Now: Call(Math.Abs, x)
```

The same holds for `sqrt`, `floor`, `ceil`, `round`, `truncate`, `sign`, `exp`, `log`, `log10`, the trigonometric functions, `min`, `max` and `**`; `fst` and `snd` read `Item1` and `Item2`, `isNull` compares with a null constant, and `box` is a conversion.

**Impact:** A compiled tree gives what the F# function gives in code. For `min` and `max` on `float` and `float32` that differs from before when an argument is NaN or the arguments are zeros of different sign: the tree used to call the generic comparison, where code calls `Math.Min` and `Math.Max`. A provider that translates `Math.Round` rounds midpoints its own way; SQLite rounds them away from zero. `min` and `max` on `decimal` reach EF Core as `Math.Min` and `Math.Max`, which it translates, where it could not translate the generic comparison; SQLite stores decimals as text and compares them as text, so `Where(fun x -> max x.D 10m = 10m)` over `2.5m` and `-1.25m` returns one row instead of two, with the SQL that `Math.Max` gives in C#.

Together with the change to tuples and records in #20897, a `leftOuterJoin` that follows two `for`s and a `join`, and tests the joined row with `isNull`, fails in EF Core 10 for SQL Server with "Nullable object must have a value": `for c in db.Customers do for o in c.Orders do join d in db.Customers on (c.City = d.City); leftOuterJoin p in db.Products on (d.Id = p.Id) into products; for p in products do select (c.Name, o.Id, d.Name, (if isNull p then "" else p.Name))`. EF Core translates it with either change alone.

### Let-bindings use Block instead of Lambda.Invoke

```fsharp
<@ let x = 1 in x + 1 @>
// Was: Lambda(x => x+1).Invoke(1)
// Now: Block({ x = 1; x + 1 })
```

**Migration:** If you detected let-bindings via `Lambda.Invoke`:
```csharp
// Old: if (node.Method.Name == "Invoke" && node.Object is LambdaExpression)
// New: if (node.NodeType == ExpressionType.Block)
```

### Array access uses ArrayIndex

```fsharp
<@ arr.[0] @>
// Was: Call(GetArray, arr, 0)
// Now: ArrayIndex(arr, 0)
```

**Migration:**
```csharp
// Old: if (node.Method.Name == "GetArray")
// New: if (node.NodeType == ExpressionType.ArrayIndex)
```

### Nullary union cases use their static property

```fsharp
<@ Kind.Handle @>
// Was: Call(null, Kind.get_Handle)
// Now: MemberAccess(null, Kind.Handle)
```

Nullary cases of unions marked with `UseNullAsTrueValue`, including `None`, are still calls to the getter, and so are cases whose getter has no corresponding static property, which `[<DefaultAugmentation(false)>]` can cause.

**Migration:**
```csharp
// Old: if (node is MethodCallExpression { Object: null, Method.Name: "get_Handle" })
// New: if (node is MemberExpression { Expression: null, Member.Name: "Handle" })
```

---

## IQueryable Type Preservation 🟡

Tuple projections now preserve the provider's `IQueryable` type.

```fsharp
query { for p in db.Products do select (p.Id, p.Name) }
// Was: EnumerableQuery<_>
// Now: Provider's IQueryable<_>
```

**Impact:** Code checking `is EnumerableQuery<_>` may need adjustment.

When the last operator of a query selects a tuple or record, the provider now gets one `Select` that builds it directly:

```fsharp
query { for p in db.Products do select (p.Id, p.Name) }
// Was: Products.Select(p => new AnonymousObject`2(Item1 = p.Id, Item2 = p.Name)).Select(after => new Tuple`2(after.Item1, after.Item2))
// Now: Products.Select(p => new Tuple`2(p.Id, p.Name))
```

---

## FCS API: Query Variables 🟢

Query variables now report `IsCompilerGenerated = true`. Fixes #422 (FS1182 false positives).
