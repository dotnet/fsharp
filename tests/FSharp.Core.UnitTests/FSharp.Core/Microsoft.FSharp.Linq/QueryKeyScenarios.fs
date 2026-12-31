// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

module FSharp.Core.UnitTests.Linq.QueryKeyScenarios

open System.Linq
open Microsoft.FSharp.Linq.RuntimeHelpers

let private customers (data: Data) = Seq.ofArray data.Customers

/// Orders paired with the lines that share both the order number and, as quantity, the customer number.
let private matchingLines (data: Data) =
    seq {
        for o in data.Orders do
            for l in data.Lines do
                if l.OrderId = o.Id && l.Quantity = o.CustomerId then
                    yield o.Id, l.Id
    }

let private matchingLinesOrNone (data: Data) =
    seq {
        for o in data.Orders do
            match matchingLines data |> Seq.filter (fun (order, _) -> order = o.Id) |> Seq.toArray with
            | [||] -> yield o.Id, -1
            | matches -> yield! matches
    }

/// The key of a line as the join scenarios spell it, made by a function instead of written in the query.
let lineKey (l: OrderLine) = {| Units = l.Quantity; Order = l.OrderId |}

let private matchingLineCounts (data: Data) =
    seq { for o in data.Orders -> o.Id, matchingLines data |> Seq.filter (fun (order, _) -> order = o.Id) |> Seq.length }

/// A record that is equal to itself only: two that are built alike are different.
[<ReferenceEquality>]
type PersonOnce = { NameOnce: string; AgeOnce: int }

/// A record with a tuple in it
type PairHolder = { Pair: string * int }

/// A record whose member gives the record itself
type SelfHolder =
    { SelfId: int }
    member x.Identity: obj = x

/// A struct with a tuple in it
[<Struct>]
type StructPair = { SPair: int * int }

/// A record with a struct in it
type StructHolder = { Wrapped: StructPair }

/// A record with a group in it
type GroupHolder = { Group: IGrouping<string, string * int> }

/// A union that holds itself with an ever larger type argument
type Nested<'a> =
    | Leaf of 'a
    | Nest of Nested<'a list>

let private isLeaf (nested: Nested<'a>) =
    match nested with
    | Leaf _ -> true
    | Nest _ -> false

let private leaf = Leaf 1

let private pairOf (x: StructPair) = x.SPair

/// Whether two sequences are one object. It takes sequences, and still tells one group from another.
let private sameSequence (x: seq<'T>) (y: seq<'T>) = obj.ReferenceEquals(x, y)

let private newGroups count =
    Array.replicate count (Violation.RuntimeHelperCall "new Grouping`2")

let private newGroup = newGroups 1

let private joins () =
    [|
      Scenario.rows
          "join on a scalar"
          (fun db -> query { for c in db.Customers do join o in db.Orders on (c.Id = o.CustomerId); select (c.Name, o.Id) })
          (fun data -> seq { for c in data.Customers do for o in c.Orders -> c.Name, o.Id })

      Scenario.rows
          "join on a tuple"
          (fun db ->
              query { for o in db.Orders do join l in db.Lines on ((o.Id, o.CustomerId) = (l.OrderId, l.Quantity)); select (o.Id, l.Id) })
          matchingLines

      Scenario.rows
          "join on a struct tuple"
          (fun db ->
              query {
                  for o in db.Orders do
                  join l in db.Lines on (struct (o.Id, o.CustomerId) = struct (l.OrderId, l.Quantity))
                  select (o.Id, l.Id)
              })
          matchingLines

      Scenario.rows
          "join on a record, fields in declaration order"
          (fun db ->
              query {
                  for o in db.Orders do
                  join l in db.Lines on ({ OrderNumber = o.Id; Units = o.CustomerId } = { OrderNumber = l.OrderId; Units = l.Quantity })
                  select (o.Id, l.Id)
              })
          matchingLines

      Scenario.rows
          "join on a record, fields out of declaration order"
          (fun db ->
              query {
                  for o in db.Orders do
                  join l in db.Lines on ({ Units = o.CustomerId; OrderNumber = o.Id } = { Units = l.Quantity; OrderNumber = l.OrderId })
                  select (o.Id, l.Id)
              })
          matchingLines

      Scenario.rows
          "join on an anonymous record, fields in alphabetical order"
          (fun db ->
              query {
                  for o in db.Orders do
                  join l in db.Lines on ({| Order = o.Id; Units = o.CustomerId |} = {| Order = l.OrderId; Units = l.Quantity |})
                  select (o.Id, l.Id)
              })
          matchingLines

      Scenario.rows
          "join on an anonymous record, fields out of alphabetical order"
          (fun db ->
              query {
                  for o in db.Orders do
                  join l in db.Lines on ({| Units = o.CustomerId; Order = o.Id |} = {| Units = l.Quantity; Order = l.OrderId |})
                  select (o.Id, l.Id)
              })
          matchingLines

      Scenario.rows
          "join on an anonymous record that one side gets from a function"
          (fun db ->
              query {
                  for o in db.Orders do
                  join l in db.Lines on ({| Units = o.CustomerId; Order = o.Id |} = lineKey l)
                  select (o.Id, l.Id)
              })
          matchingLines
      Scenario.rows
          "groupJoin on a tuple"
          (fun db ->
              query {
                  for o in db.Orders do
                  groupJoin l in db.Lines on ((o.Id, o.CustomerId) = (l.OrderId, l.Quantity)) into lines
                  select (o.Id, lines.Count())
              })
          matchingLineCounts

      Scenario.rows
          "groupJoin on a record, fields out of declaration order"
          (fun db ->
              query {
                  for o in db.Orders do
                  groupJoin l in db.Lines on ({ Units = o.CustomerId; OrderNumber = o.Id } = { Units = l.Quantity; OrderNumber = l.OrderId }) into lines
                  select (o.Id, lines.Count())
              })
          matchingLineCounts

      Scenario.rows
          "groupJoin on an anonymous record, fields out of alphabetical order"
          (fun db ->
              query {
                  for o in db.Orders do
                  groupJoin l in db.Lines on ({| Units = o.CustomerId; Order = o.Id |} = {| Units = l.Quantity; Order = l.OrderId |}) into lines
                  select (o.Id, lines.Count())
              })
          matchingLineCounts

      Scenario.rows
          "leftOuterJoin on a tuple"
          (fun db ->
              query {
                  for o in db.Orders do
                  leftOuterJoin l in db.Lines on ((o.Id, o.CustomerId) = (l.OrderId, l.Quantity)) into lines
                  for l in lines do
                  select (o.Id, (if obj.ReferenceEquals(l, null) then -1 else l.Id))
              })
          matchingLinesOrNone

      Scenario.rows
          "leftOuterJoin on a record, fields out of declaration order"
          (fun db ->
              query {
                  for o in db.Orders do
                  leftOuterJoin l in db.Lines on ({ Units = o.CustomerId; OrderNumber = o.Id } = { Units = l.Quantity; OrderNumber = l.OrderId }) into lines
                  for l in lines do
                  select (o.Id, (if obj.ReferenceEquals(l, null) then -1 else l.Id))
              })
          matchingLinesOrNone

      Scenario.rows
          "leftOuterJoin on an anonymous record, fields out of alphabetical order"
          (fun db ->
              query {
                  for o in db.Orders do
                  leftOuterJoin l in db.Lines on ({| Units = o.CustomerId; Order = o.Id |} = {| Units = l.Quantity; Order = l.OrderId |}) into lines
                  for l in lines do
                  select (o.Id, (if obj.ReferenceEquals(l, null) then -1 else l.Id))
              })
          matchingLinesOrNone |]

let private groupings () =
    [|
      Scenario.rows
          "groupBy a scalar"
          (fun db -> query { for c in db.Customers do groupBy c.City into g; select (g.Key, g.Count()) })
          (customers >> Seq.countBy _.City)

      Scenario.rows
          "groupBy a scalar, groups themselves"
          (fun db -> query { for c in db.Customers do groupBy c.City })
          (customers >> Seq.groupBy _.City >> Seq.map (fun (city, group) -> Grouping(city, group) :> IGrouping<_, _>))

      Scenario.rows
          "groupBy a tuple"
          (fun db -> query { for c in db.Customers do groupBy (c.City, c.Age > 28) into g; select (g.Key, g.Count()) })
          (customers >> Seq.countBy (fun c -> c.City, c.Age > 28))

      Scenario.rows
          "groupBy a tuple, element of the key"
          (fun db -> query { for c in db.Customers do groupBy (c.City, c.Age > 28) into g; select (fst g.Key, g.Count()) })
          (customers >> Seq.countBy (fun c -> c.City, c.Age > 28) >> Seq.map (fun ((city, _), count) -> city, count))
      |> Scenario.violating [| Violation.RuntimeHelperCall "Operators.Fst" |]

      Scenario.rows
          "groupBy a struct tuple"
          (fun db -> query { for c in db.Customers do groupBy (struct (c.City, c.Age > 28)) into g; select (g.Key, g.Count()) })
          (customers >> Seq.countBy (fun c -> struct (c.City, c.Age > 28)))

      Scenario.rows
          "groupBy a record, fields in declaration order"
          (fun db -> query { for c in db.Customers do groupBy { KeyCity = c.City; KeyAge = c.Age / 10 } into g; select (g.Key, g.Count()) })
          (customers >> Seq.countBy (fun c -> { KeyCity = c.City; KeyAge = c.Age / 10 }))

      Scenario.rows
          "groupBy a record, fields out of declaration order"
          (fun db -> query { for c in db.Customers do groupBy { KeyAge = c.Age / 10; KeyCity = c.City } into g; select (g.Key, g.Count()) })
          (customers >> Seq.countBy (fun c -> { KeyCity = c.City; KeyAge = c.Age / 10 }))

      Scenario.rows
          "groupBy an anonymous record, fields in alphabetical order"
          (fun db -> query { for c in db.Customers do groupBy {| City = c.City; Decade = c.Age / 10 |} into g; select (g.Key, g.Count()) })
          (customers >> Seq.countBy (fun c -> {| City = c.City; Decade = c.Age / 10 |}))

      Scenario.rows
          "groupBy an anonymous record, fields out of alphabetical order"
          (fun db -> query { for c in db.Customers do groupBy {| Decade = c.Age / 10; City = c.City |} into g; select (g.Key, g.Count()) })
          (customers >> Seq.countBy (fun c -> {| City = c.City; Decade = c.Age / 10 |}))

      Scenario.rows
          "groupValBy a tuple of values"
          (fun db -> query { for c in db.Customers do groupValBy (c.Name, c.Age) c.City into g; select (g.Key, g.Count()) })
          (customers >> Seq.countBy _.City)

      Scenario.rows
          "groupValBy a tuple of values, sum of one of them"
          (fun db -> query { for c in db.Customers do groupValBy (c.Name, c.Age) c.City into g; select (g.Key, g.Sum(fun (_, age) -> age)) })
          (customers >> Seq.groupBy _.City >> Seq.map (fun (city, group) -> city, group |> Seq.sumBy _.Age))

      Scenario.rows
          "groupValBy a tuple of values, average of one of them"
          (fun db -> query { for c in db.Customers do groupValBy (c.Name, c.Age) c.City into g; select (g.Key, g.Average(fun (_, age) -> float age)) })
          (customers >> Seq.groupBy _.City >> Seq.map (fun (city, group) -> city, group |> Seq.averageBy (fun c -> float c.Age)))

      Scenario.rows
          "groupValBy a tuple of values, max of one of them"
          (fun db -> query { for c in db.Customers do groupValBy (c.Name, c.Age) c.City into g; select (g.Key, g.Max(fun (_, age) -> age)) })
          (customers >> Seq.groupBy _.City >> Seq.map (fun (city, group) -> city, group |> Seq.map _.Age |> Seq.max))

      Scenario.rows
          "groupValBy a tuple of values, one of them selected then summed"
          (fun db -> query { for c in db.Customers do groupValBy (c.Name, c.Age) c.City into g; select (g.Key, g.Select(fun (_, age) -> age).Sum()) })
          (customers >> Seq.groupBy _.City >> Seq.map (fun (city, group) -> city, group |> Seq.sumBy _.Age))

      Scenario.rows
          "groupValBy a tuple of values, counted with a predicate"
          (fun db -> query { for c in db.Customers do groupValBy (c.Name, c.Age) c.City into g; select (g.Key, g.Count(fun (_, age) -> age > 26)) })
          (customers >> Seq.groupBy _.City >> Seq.map (fun (city, group) -> city, group |> Seq.filter (fun c -> c.Age > 26) |> Seq.length))

      Scenario.rows
          "groupBy after a join, key and count"
          (fun db -> query { for c in db.Customers do join o in db.Orders on (c.Id = o.CustomerId); groupBy c.City into g; select (g.Key, g.Count()) })
          (fun data -> seq { for c in data.Customers do for _ in c.Orders -> c.City } |> Seq.countBy id)

      Scenario.rows
          "groupBy after a join, sum over the joined side"
          (fun db ->
              query { for c in db.Customers do join o in db.Orders on (c.Id = o.CustomerId); groupBy c.City into g; select (g.Key, g.Sum(fun (_, o) -> o.Total)) })
          (fun data -> seq { for c in data.Customers do for o in c.Orders -> c.City, o.Total } |> Seq.groupBy fst |> Seq.map (fun (city, totals) -> city, Seq.sumBy snd totals))

      Scenario.rows
          "Select written in the query keeps its projection"
          (fun db ->
              let numbers = [| 10; 11; 12 |]

              query {
                  for c in db.Customers do
                  let age = c.Age
                  select (c.Name, age, numbers.Select(fun n -> n / 2).Distinct().Count())
              })
          (fun data -> seq { for c in data.Customers -> c.Name, c.Age, 2 })

      Scenario.rows
          "groups of groups counted against each other"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy { PersonName = c.Name; PersonAge = c.Age } c.City into g
                  groupBy g.Key.Length into byLength

                  select
                      (byLength.Key,
                       byLength.Sum(fun older ->
                           byLength.Sum(fun younger -> younger.Sum(fun y -> older.Count(fun o -> o.PersonAge > y.PersonAge)))))
              })
          (fun data ->
              data.Customers
              |> Seq.groupBy _.City
              |> Seq.groupBy (fun (city, _) -> city.Length)
              |> Seq.map (fun (length, cities) ->
                  let ages = [| for _, people in cities -> [| for p in people -> p.Age |] |]

                  length,
                  Array.sum
                      [| for older in ages do
                             for younger in ages do
                                 for y in younger -> older |> Seq.filter (fun o -> o > y) |> Seq.length |]))
      |> Scenario.violating (newGroups 2)

      Scenario.rows
          "groups after a join as the result"
          (fun db -> query { for c in db.Customers do join o in db.Orders on (c.Id = o.CustomerId); groupBy c.City })
          (fun data ->
              seq { for c in data.Customers do for o in c.Orders -> c, o }
              |> Seq.groupBy (fun (c, _) -> c.City)
              |> Seq.map (fun (city, group) -> Grouping(city, group) :> IGrouping<_, _>))
      |> Scenario.violating [| Violation.RuntimeHelperCall "new Grouping`2" |]

      // A query that uses a group as an object of its own gets one object per group, built in the Select right after the
      // GroupBy, as in FSharp.Core 10.1
      Scenario.rows
          "groupValBy a tuple of values, the group compared with itself"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  where (g.Equals g)
                  select (g.Key, obj.ReferenceEquals(g, g))
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating newGroup
      |> Scenario.flat [| "GroupBy"; "Select"; "Where"; "Select" |]

      Scenario.rows
          "groupValBy a tuple of values, the group compared with itself by a function that takes sequences"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  select (g.Key, sameSequence g g)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating newGroup

      Scenario.rows
          "groupValBy a tuple of values, the group bound as a sequence and compared with itself"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  let items = seq g
                  select (g.Key, sameSequence items items)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating [| Violation.RuntimeHelperCall "Operators.CreateSequence"; yield! newGroups 2 |]

      Scenario.rows
          "groupValBy a tuple of values, the group compared with itself inside a list"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  where ([ g ] = [ g ])
                  select (g.Key, true)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating [| Violation.RuntimeHelperCall "FSharpList`1.Cons"; Violation.RuntimeHelperCall "FSharpList`1.Cons"; yield! newGroup |]

      Scenario.rows
          "groupValBy a tuple of values, the group compared with itself inside a tuple"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  where ((g, 1) = (g, 1))
                  select (g.Key, true)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating newGroup

      Scenario.rows
          "groupValBy a tuple of values, the group compared with itself inside a struct tuple"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  where (struct (g, 1) = struct (g, 1))
                  select (g.Key, true)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating newGroup

      Scenario.rows
          "groupValBy a tuple of values, the group compared with itself inside an option"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  where (Some g = Some g)
                  select (g.Key, true)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating [| Violation.RuntimeHelperCall "FSharpOption`1.Some"; Violation.RuntimeHelperCall "FSharpOption`1.Some"; yield! newGroup |]

      Scenario.rows
          "groupValBy a tuple of values, the group compared with itself inside a record"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  where ({ Group = g } = { Group = g })
                  select (g.Key, true)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating newGroup

      Scenario.rows
          "groupValBy a tuple of values, the group compared with itself inside an anonymous record"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  where ({| Group = g |} = {| Group = g |})
                  select (g.Key, true)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating newGroup

      Scenario.rows
          "groupValBy a tuple of values, lists of the group compared by a function of LINQ"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  where (Enumerable.SequenceEqual([ g ], [ g ]))
                  select (g.Key, true)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating [| Violation.RuntimeHelperCall "FSharpList`1.Cons"; Violation.RuntimeHelperCall "FSharpList`1.Cons"; yield! newGroup |]

      Scenario.rows
          "groupValBy a tuple of values, a tuple of the group compared by its method"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  where ((g, 1).Equals((g, 1)))
                  select (g.Key, true)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating newGroup

      Scenario.rows
          "groupValBy a tuple of values, a tuple of the group bound and compared with itself"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  let pair = (g, 1)
                  where (pair = pair)
                  select (g.Key, true)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating (newGroups 2)

      Scenario.rows
          "groupValBy a tuple of values, a tuple of the group from the select before, compared with itself"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  select (g, 1) into pair
                  where (pair = pair)
                  select ((fst pair).Key, true)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating [| Violation.RuntimeHelperCall "Operators.Fst"; yield! newGroup |]

      Scenario.rows
          "groupValBy a tuple of values, a record of the group from the select before, compared with itself"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  select { Group = g } into holder
                  where (holder = holder)
                  select (holder.Group.Key, true)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating newGroup

      Scenario.rows
          "groups of groups, compared with themselves by a function of LINQ"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  groupBy g.Key.Length into byLength
                  select (byLength.Key, Enumerable.SequenceEqual(byLength, byLength))
              })
          (customers >> Seq.map _.City.Length >> Seq.distinct >> Seq.map (fun length -> length, true))
      |> Scenario.violating newGroup

      Scenario.rows
          "groupValBy a tuple of values, the group given by a function more than once"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  select (g.Key, [ 1; 2 ].Select(fun _ -> g).Distinct().Count() = 1)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating [| Violation.RuntimeHelperCall "FSharpList`1.Cons"; Violation.RuntimeHelperCall "FSharpList`1.Cons"; yield! newGroup |]

      // A group that a nested query gives more than once is still one object
      Scenario.rows
          "groupValBy a tuple of values, the group given by a nested query and made distinct"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  select (g.Key, Seq.length (query { for i in [ 1; 2 ] do select g; distinct }))
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, 1))
      |> Scenario.violating [| Violation.RuntimeHelperCall "FSharpList`1.Cons"; Violation.RuntimeHelperCall "FSharpList`1.Cons"; Violation.RuntimeHelperCall "SeqModule.Length"; yield! newGroup |]

      Scenario.rows
          "groupValBy a tuple of values, the group as the key of a nested query"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  select (g.Key, query { for i in [ 1; 2 ] do groupBy g into same; count })
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, 1))
      |> Scenario.violating [| Violation.RuntimeHelperCall "FSharpList`1.Cons"; Violation.RuntimeHelperCall "FSharpList`1.Cons"; yield! newGroup |]

      Scenario.rows
          "groupValBy a tuple of values, a tuple of the group given by a nested query and made distinct"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  let pair = (g, 1)
                  select (g.Key, Seq.length (query { for i in [ 1; 2 ] do select pair; distinct }))
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, 1))
      |> Scenario.violating [| Violation.RuntimeHelperCall "FSharpList`1.Cons"; Violation.RuntimeHelperCall "FSharpList`1.Cons"; Violation.RuntimeHelperCall "SeqModule.Length"; yield! newGroups 2 |]

      // A 'for' right after 'into g' builds the group for each row, so 'distinct' and 'groupBy' keep the rows apart
      Scenario.rows
          "groupValBy a tuple of values, the group given by a second for and made distinct"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  for i in [ 1; 2 ] do
                  select g into same
                  distinct into same
                  select (same.Key, 1)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.collect (fun city -> [ city, 1; city, 1 ]))
      |> Scenario.violating [| Violation.RuntimeHelperCall "FSharpList`1.Cons"; Violation.RuntimeHelperCall "FSharpList`1.Cons"; yield! newGroup |]

      Scenario.rows
          "groupValBy a tuple of values, the group given by a second for as a key"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  for i in [ 1; 2 ] do
                  groupBy g into same
                  select (same.Key.Key, same.Count())
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.collect (fun city -> [ city, 1; city, 1 ]))
      |> Scenario.violating [| Violation.RuntimeHelperCall "FSharpList`1.Cons"; Violation.RuntimeHelperCall "FSharpList`1.Cons"; yield! newGroups 2 |]

      // An operator between the two builds each group once, before the rows are made
      Scenario.rows
          "groupValBy a tuple of values, filtered and then given by a second for and made distinct"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  where (g.Count() > 0)
                  for i in [ 1; 2 ] do
                  select g into same
                  distinct into same
                  select (same.Key, 1)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, 1))
      |> Scenario.violating [| Violation.RuntimeHelperCall "FSharpList`1.Cons"; Violation.RuntimeHelperCall "FSharpList`1.Cons"; yield! newGroup |]

      // A union that holds itself with ever larger type arguments ends the search for groups
      Scenario.rows
          "groupValBy a tuple of values, a recursive generic union passed to a function"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  where (isLeaf leaf)
                  select (g.Key, 1)
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, 1))

      // A function of FSharp.Core that takes a sequence only reads the group, so no 'Select' builds the groups before
      Scenario.rows
          "groupValBy a tuple of values, the group read by a function that takes a sequence"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  select (g.Key, Seq.length g)
              })
          (customers >> Seq.countBy _.City)
      |> Scenario.violating [| Violation.RuntimeHelperCall "SeqModule.Length"; yield! newGroup |]
      |> Scenario.flat [| "GroupBy"; "Select" |]

      Scenario.rows
          "groups of groups, a group found among the groups it is in"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  groupBy g.Key.Length into byLength
                  select (byLength.Key, byLength.Contains(byLength.First()), obj.ReferenceEquals(byLength.First(), byLength.First()))
              })
          (customers >> Seq.map _.City.Length >> Seq.distinct >> Seq.map (fun length -> length, true, true))
      |> Scenario.violating newGroup

      Scenario.rows
          "groupValBy a tuple of values, the group as a sequence is still the group"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  select (g.Key, ((g.AsEnumerable() :> obj) :? IGrouping<string, string * int>))
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating newGroup

      Scenario.rows
          "groupBy a group, the group found among the elements it is the key of"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  groupBy g into byGroup
                  select (byGroup.Key.Key, byGroup.Contains(byGroup.Key))
              })
          (customers >> Seq.map _.City >> Seq.distinct >> Seq.map (fun city -> city, true))
      |> Scenario.violating newGroup

      // An element that a lambda over a group uses as a value of its own is one object in that lambda
      Scenario.rows
          "groupValBy records compared by reference, counted where an element is itself"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy { NameOnce = c.Name; AgeOnce = c.Age } c.City into g
                  select (g.Key, g.Count(fun p -> p = p))
              })
          (customers >> Seq.countBy _.City)

      // A tuple or a record inside the element is one object as well, however often a lambda over the group reads it.
      // The element is built again for the lambda, so it reads members of an object that has none named.
      Scenario.rows
          "groupValBy a record, a tuple in it compared with itself"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy { Pair = (c.Name, c.Age) } c.City into g
                  select (g.Key, g.Count(fun x -> obj.ReferenceEquals(x.Pair, x.Pair)))
              })
          (customers >> Seq.countBy _.City)
      |> Scenario.violating [| Violation.ReadsUnnamedMember "PairHolder" |]

      Scenario.rows
          "groupValBy a tuple, a record in it compared with itself"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Id, { NameOnce = c.Name; AgeOnce = c.Age }) c.City into g
                  select (g.Key, g.Count(fun (_, p) -> p = p))
              })
          (customers >> Seq.countBy _.City)
      |> Scenario.violating [| Violation.ReadsUnnamedMember "Tuple`2" |]

      // The group goes into the result beside another value: the provider is handed the grouping it made
      Scenario.rows
          "groupValBy a tuple of values, the group beside its count"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Name, c.Age) c.City into g
                  let n = g.Count()
                  select (g, n)
              })
          (fun data ->
              customers data
              |> Seq.groupBy _.City
              |> Seq.map (fun (city, group) ->
                  let elements = group |> Seq.map (fun c -> c.Name, c.Age) |> Seq.toArray
                  Grouping(city, elements) :> IGrouping<_, _>, elements.Length))
      |> Scenario.violating newGroup
      |> Scenario.flat [| "GroupBy"; "Select" |]

      Scenario.rows
          "groupValBy a tuple of values after a join, the group beside its count"
          (fun db ->
              query {
                  for c in db.Customers do
                  join o in db.Orders on (c.Id = o.CustomerId)
                  groupValBy (c.Name, o.Id) c.City into g
                  let n = g.Count()
                  select (g, n)
              })
          (fun data ->
              seq { for c in data.Customers do for o in c.Orders -> c, o }
              |> Seq.groupBy (fun (c, _) -> c.City)
              |> Seq.map (fun (city, pairs) ->
                  let elements = pairs |> Seq.map (fun (c, o) -> c.Name, o.Id) |> Seq.toArray
                  Grouping(city, elements) :> IGrouping<_, _>, elements.Length))
      |> Scenario.violating newGroup

      Scenario.rows
          "groupValBy a tuple of values after two for, the group beside its count"
          (fun db ->
              query {
                  for c in db.Customers do
                  for o in c.Orders do
                  groupValBy (c.Name, o.Id) c.City into g
                  let n = g.Count()
                  select (g, n)
              })
          (fun data ->
              seq { for c in data.Customers do for o in c.Orders -> c, o }
              |> Seq.groupBy (fun (c, _) -> c.City)
              |> Seq.map (fun (city, pairs) ->
                  let elements = pairs |> Seq.map (fun (c, o) -> c.Name, o.Id) |> Seq.toArray
                  Grouping(city, elements) :> IGrouping<_, _>, elements.Length))
      |> Scenario.violating newGroup

      Scenario.rows
          "groupValBy a record, the group beside its count"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy { PersonName = c.Name; PersonAge = c.Age } c.City into g
                  let n = g.Count()
                  select (g, n)
              })
          (fun data ->
              customers data
              |> Seq.groupBy _.City
              |> Seq.map (fun (city, group) ->
                  let elements = group |> Seq.map (fun c -> { PersonName = c.Name; PersonAge = c.Age }) |> Seq.toArray
                  Grouping(city, elements) :> IGrouping<_, _>, elements.Length))
      |> Scenario.violating newGroup

      // The element found is what the query gives, so it is found among the elements as the query wrote them
      Scenario.rows
          "find in a nested query over two for"
          (fun db ->
              query {
                  for c in db.Customers do
                  where (c.Orders.Count > 1)
                  select (c.Name, (fst (query { for o in c.Orders do for o2 in c.Orders do find (o.Id < o2.Id) })).Id)
              })
          (customers
           >> Seq.filter (fun c -> c.Orders.Count > 1)
           >> Seq.map (fun c ->
               let found = seq { for o in c.Orders do for o2 in c.Orders -> o, o2 } |> Seq.find (fun (o, o2) -> o.Id < o2.Id)

               c.Name, (fst found).Id))
      |> Scenario.violating [| Violation.ReadsUnnamedMember "Tuple`2"; Violation.RuntimeHelperCall "Operators.Fst" |]

      // A member that is no field of the record gives the record the rebuilding made for it, so it is a use of the whole
      Scenario.rows
          "groupValBy a record, a member of it that gives the record itself"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy { SelfId = c.Id } c.City into g
                  select (g.Key, g.Count(fun x -> obj.ReferenceEquals(x.Identity, x.Identity)))
              })
          (customers >> Seq.countBy _.City)
      |> Scenario.violating [| Violation.ReadsUnnamedMember "SelfHolder" |]

      Scenario.rows
          "groupValBy a record, a struct in it with a tuple in it compared with itself"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy { Wrapped = { SPair = (c.Id, c.Age) } } c.City into g
                  select (g.Key, g.Count(fun x -> obj.ReferenceEquals(pairOf x.Wrapped, pairOf x.Wrapped)))
              })
          (customers >> Seq.countBy _.City)
      |> Scenario.violating [| Violation.ReadsUnnamedMember "StructHolder" |]

      Scenario.rows
          "groupValBy a tuple, a tuple in it compared with itself"
          (fun db ->
              query {
                  for c in db.Customers do
                  groupValBy (c.Id, (c.Name, c.Age)) c.City into g
                  select (g.Key, g.Count(fun (_, inner) -> obj.ReferenceEquals(inner, inner)))
              })
          (customers >> Seq.countBy _.City)
      |> Scenario.violating [| Violation.ReadsUnnamedMember "Tuple`2" |]

      Scenario.rows
          "find among the groups of a nested query"
          (fun db ->
              query {
                  for c in db.Customers do
                  where (c.Orders.Count > 0)
                  select (c.Name, (query { for o in c.Orders do groupValBy (o.Id, o.Total) (o.Id % 2) into g; find (g.Count() > 0) }).Key)
              })
          (customers >> Seq.filter (fun c -> c.Orders.Count > 0) >> Seq.map (fun c -> c.Name, (Seq.head c.Orders).Id % 2))
      |> Scenario.violating [| Violation.RuntimeHelperCall "new Grouping`2" |]
      // A member that a Select of the query's own reads can fail, so that Select runs where it is written
      Scenario.rows
          "Select written in the query over a member that cannot always be read"
          (fun db ->
              query {
                  for o in db.Orders do
                  let next = o.Id + 1
                  select (o.Id, next, o.Lines.Select(fun l -> l.Discount.Value).Count())
              })
          (fun _ -> Seq.empty<int * int * int>)
      |> Scenario.violating [| Violation.Throws "InvalidOperationException" |] |]

let cases () = [| yield! joins (); yield! groupings () |]
