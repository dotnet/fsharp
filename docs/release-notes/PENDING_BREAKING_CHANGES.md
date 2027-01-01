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

### Nested lambdas that read a parameter of the outer lambda are quoted

Inside a lambda handed to a LINQ provider, a lambda passed as `Expression<Func<..>>` that reads a parameter of the outer lambda is now a `Quote` of the converted lambda, as in C#, instead of a call that converts its quotation when the outer tree runs.

```fsharp
db.Customers.Where(fun c -> db.Orders.Any(fun o -> o.CustomerId = c.Id))
// Was: c => Orders.Any(QuotationToLambdaExpression(SubstHelper(<quotation>, [c], [c])))
// Now: c => Orders.Any(o => o.CustomerId == c.Id)
```

**Impact:** When such a tree is compiled and run, the nested lambda reads the outer parameter through a closure where it used to get its value as a constant. With the switch `Switch.Microsoft.FSharp.Linq.ReplaceLetsInExpressionLambdas` on, a let of the outer lambda that names a member of its parameter, or arithmetic on such members, is read by the nested lambda when that lambda runs. A nested lambda that reads no parameter of the outer lambda is converted as before, and so is one that cannot be converted.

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

### Bitwise, shift and arithmetic operators on enums use the underlying type

```fsharp
db.Users.Where(fun u -> u.Access &&& Access.Write = Access.Write)
// Was: And(u.Access, Access.Write), with the method BitwiseAndDynamic
// Now: Convert(And(Convert(u.Access, Int32), Convert(Access.Write, Int32)), Access)
```

Quotations converted with `LeafExpressionConverter` change in the same way. `query { }` keeps the old node.

**Migration:**
```csharp
// Old: if (node is BinaryExpression { Method.Name: "BitwiseAndDynamic" })
// New: if (node is BinaryExpression { Method.Name: "BitwiseAndDynamic" } // query { }
//          || (node is UnaryExpression { NodeType: ExpressionType.Convert, Type.IsEnum: true, Operand: BinaryExpression { NodeType: ExpressionType.And } op } convert
//              && op.Type == Enum.GetUnderlyingType(convert.Type)))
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
