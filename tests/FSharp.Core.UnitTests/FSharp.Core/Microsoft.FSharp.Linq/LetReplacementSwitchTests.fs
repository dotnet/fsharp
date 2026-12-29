// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Core.UnitTests.Linq

open System
open System.Linq
open System.Linq.Expressions
open System.Reflection
open Microsoft.FSharp.Linq.RuntimeHelpers
open Xunit
open Xunit.v3

/// Runs the tests of a type with the switch on that has the lets in lambdas handed to a LINQ provider replaced by their
/// values. The switch is one of the whole process, so such a type is in NotThreadSafeResourceCollection and runs alone.
[<AttributeUsage(AttributeTargets.Class)>]
type ReplaceLetsAttribute() =
    inherit BeforeAfterTestAttribute()

    static let name = "Switch.Microsoft.FSharp.Linq.ReplaceLetsInExpressionLambdas"

    override _.Before(_: MethodInfo, _: IXunitTest) = AppContext.SetSwitch(name, true)

    override _.After(_: MethodInfo, _: IXunitTest) = AppContext.SetSwitch(name, false)

/// A name that counts how often it is read
type CountedName(name: string) =
    let mutable reads = 0
    member _.Reads = reads

    member _.Name =
        reads <- reads + 1
        name

/// A record that is equal to another when its first field is
[<CustomEquality; NoComparison>]
type SameHead =
    { Head: int
      Tail: int }

    override x.Equals(other: obj) =
        match other with
        | :? SameHead as y -> x.Head = y.Head
        | _ -> false

    override x.GetHashCode() = x.Head.GetHashCode()

/// Without the switch, which is the default, a lambda handed to a LINQ provider is converted as it always was
type LetReplacementDefaultTests() =

    [<Fact>]
    member _.``Without the switch a let in a lambda for a provider stays a block``() =
        let lambda =
            LeafExpressionConverter.QuotationToLambdaExpression <@ Func<int, int>(fun a -> let b = a + 1 in b * b) @>

        Assert.Equal(ExpressionType.Block, lambda.Body.NodeType)
        Assert.Equal(16, lambda.Compile().Invoke 3)

    [<Fact>]
    member _.``Without the switch a member that a let names is read once in a query``() =
        let counted = CountedName "ab"
        let source = Queryable.AsQueryable [| counted |]

        let result =
            query {
                for p in source do
                    select (let n = p.Name in String.Concat(n, n))
            }
            |> Seq.toArray

        Assert.Equal<string[]>([| "abab" |], result)
        Assert.Equal(1, counted.Reads)

    [<Fact>]
    member _.``Without the switch a member that a let names is read once for the nested lambda that uses it``() =
        let counted = CountedName "b"
        let source = Queryable.AsQueryable [| counted |]
        let names = [| "a"; "b"; "b" |]

        let result =
            query {
                for p in source do
                    select (let n = p.Name in Enumerable.Count(names, Func<string, bool>(fun s -> s = n)))
            }
            |> Seq.toArray

        Assert.Equal([| 2 |], result)
        Assert.Equal(1, counted.Reads)

    [<Fact>]
    member _.``Without the switch the value of a let is computed on a path that does not use it``() =
        let lambda =
            LeafExpressionConverter.QuotationToLambdaExpression
                <@ Func<string, string>(fun name -> let s = name.Substring 5 in if name.Length > 5 then s else "") @>

        Assert.Throws<ArgumentOutOfRangeException>(fun () -> lambda.Compile().Invoke "ab" |> ignore) |> ignore

    [<Fact>]
    member _.``Without the switch distinct uses the equality of a record written out of order``() =
        let source = Queryable.AsQueryable [| 1; 2 |]

        let rows =
            query {
                for x in source do
                    select { Tail = x + 1; Head = 0 }
                    distinct
            }
            |> Seq.toArray

        Assert.Equal(1, rows.Length)
