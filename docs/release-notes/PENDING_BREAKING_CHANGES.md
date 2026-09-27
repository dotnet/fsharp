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

### A `for` or join after two `for`s continues the chain

Over an `IQueryable`, a query that goes on after two `for`s no longer nests the rest inside the collection selector of the
first `SelectMany`; like C#, it pairs the elements of the first two sources and continues from the pairs.

```fsharp
query { for c in db.Customers do for o in c.Orders do for l in o.Lines do select (c.Name, l.Id) }
// Was: Customers.SelectMany(c => c.Orders.SelectMany(o => o.Lines, ...), (c, x) => x)
// Now: Customers.SelectMany(c => c.Orders, (c, o) => new AnonymousObject(c, o)).SelectMany(c => c.Item2.Lines, ...)
```

Sources that read nothing of the first element become a query of their own inside the collection selector, which a
database can join without a lateral join. A query that goes over a sequence in memory, or reads a group again after it
has gone over the group, keeps the nested form of 10.1, because EF Core translates only that.

**Impact:** Code that walks the expression tree of such a query sees a longer chain and fewer nested `SelectMany`, `Join`
and `GroupJoin` calls. The rows are the same.

### `leftOuterJoin` applies `DefaultIfEmpty` where the group is read

```fsharp
query { for c in db.Customers do leftOuterJoin o in db.Orders on (c.Id = o.CustomerId) into orders; for o in orders do select (c, o) }
// Was: Customers.GroupJoin(Orders, ..., (c, orders) => new AnonymousObject(c, orders.DefaultIfEmpty())).SelectMany(t => t.Item2, ...)
// Now: Customers.GroupJoin(Orders, ..., (c, orders) => new AnonymousObject(c, orders)).SelectMany(t => t.Item2.DefaultIfEmpty(), ...)
```

**Impact:** The tree has the shape C# produces for a left join. Code that looked for `DefaultIfEmpty` in the `GroupJoin`
result selector finds it in the `SelectMany` collection selector, or wherever else the query reads the group. The
elements are the same, but the group is no longer one object per joined row: each read makes its own `DefaultIfEmpty`
sequence, so a query that compares the group itself by reference (`select g; distinct`, `groupBy g`,
`obj.ReferenceEquals(g, g)`) over LINQ to Objects gets different rows.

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
