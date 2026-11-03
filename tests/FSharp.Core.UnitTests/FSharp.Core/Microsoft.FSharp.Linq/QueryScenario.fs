// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Core.UnitTests.Linq

open System
open System.Collections
open System.Globalization
open System.Linq
open System.Linq.Expressions
open System.Reflection
open Microsoft.FSharp.Reflection

[<RequireQualifiedAccess; NoEquality; NoComparison>]
type Outcome =
    | Rows of IQueryable
    | Value of obj

/// One query, what it must return, and what is known to be wrong with its expression tree and its rows today.
[<NoEquality; NoComparison>]
type Scenario =
    { Name: string
      Run: Db -> Outcome
      Expected: Data -> obj[]
      Ordered: bool
      Spine: string[] voption
      Violations: Violation[]
      InMemory: (Data -> obj list) voption }

    override this.ToString() = this.Name

module Scenario =

    let private allMembers = BindingFlags.Public ||| BindingFlags.NonPublic

    [<return: Struct>]
    let private (|Grouping|_|) (value: obj) =
        match value.GetType().GetInterface(typedefof<IGrouping<_, _>>.Name) with
        | null -> ValueNone
        | grouping -> ValueSome(grouping.GetProperty("Key").GetValue value)

    [<return: Struct>]
    let private (|Tuple|_|) (value: obj) =
        if FSharpType.IsTuple(value.GetType()) then
            ValueSome(FSharpValue.GetTupleFields value)
        else
            ValueNone

    [<return: Struct>]
    let private (|Record|_|) (value: obj) =
        if FSharpType.IsRecord(value.GetType(), allMembers) then
            let names = FSharpType.GetRecordFields(value.GetType(), allMembers) |> Seq.map _.Name
            ValueSome(Seq.zip names (FSharpValue.GetRecordFields(value, allMembers)))
        else
            ValueNone

    [<return: Struct>]
    let private (|Union|_|) (value: obj) =
        if FSharpType.IsUnion(value.GetType(), allMembers) then
            let case, fields = FSharpValue.GetUnionFields(value, value.GetType(), allMembers)
            ValueSome struct (case.Name, fields)
        else
            ValueNone

    let rec private isPlain (ty: Type) =
        ty.IsPrimitive
        || ty.IsEnum
        || ty = typeof<string>
        || ty = typeof<decimal>
        || ty = typeof<DateTime>
        || ty = typeof<DateTimeOffset>
        || ty = typeof<Guid>
        || (match Nullable.GetUnderlyingType ty with
            | null -> false
            | underlying -> isPlain underlying)

    /// An object of a class of the scenarios, with what it holds in the properties that give plain values. Its own
    /// text says no more than the key of an entity, and a result that is wrong in any other property is not equal to
    /// the right one.
    [<return: Struct>]
    let private (|Entity|_|) (value: obj) =
        let ty = value.GetType()

        if ty.IsClass && String.Equals(ty.Namespace, typeof<Customer>.Namespace, StringComparison.Ordinal) then
            ValueSome(
                ty.GetProperties(BindingFlags.Public ||| BindingFlags.Instance)
                |> Seq.filter (fun property -> property.GetIndexParameters().Length = 0 && isPlain property.PropertyType)
                // Reflection promises no order of the properties, and on .NET Framework two calls for one class gave two orders
                |> Seq.sortBy (fun property -> property.Name)
                |> Seq.map (fun property -> struct (property.Name, property.GetValue value))
                |> Seq.toArray
            )
        else
            ValueNone

    /// Text that is equal for equal results, whichever provider materialized them.
    let rec render (value: obj) =
        let renderAll (values: seq<obj>) =
            values |> Seq.map render |> String.concat "; "

        match value with
        | null -> "null"
        | :? string as text -> $"\"{text}\""
        | :? IFormattable as number -> number.ToString(null, CultureInfo.InvariantCulture)
        | Grouping key -> $"{render key} => [{renderAll (Seq.cast (value :?> IEnumerable))}]"
        | :? IEnumerable as items -> $"[{renderAll (Seq.cast items)}]"
        | Tuple elements -> $"({renderAll elements})"
        | Record fields ->
            let rendered = fields |> Seq.map (fun (name, field) -> $"{name} = {render field}")
            $"""{{ {String.concat "; " rendered} }}"""
        | Union(case, fields) -> $"{case}({renderAll fields})"
        | Entity properties ->
            let rendered = properties |> Seq.map (fun (struct (name, property)) -> $"{name} = {render property}")
            $"""{value.GetType().Name} {{ {String.concat "; " rendered} }}"""
        | value -> string value

    let rows name (run: Db -> IQueryable<'T>) (expected: Data -> seq<'T>) =
        { Name = name
          Run = fun db -> Outcome.Rows(run db)
          Expected = fun data -> [| for row in expected data -> box row |]
          Ordered = false
          Spine = ValueNone
          Violations = [||]
          InMemory = ValueNone }

    let value name (run: Db -> 'T) (expected: Data -> 'T) =
        { Name = name
          Run = fun db -> Outcome.Value(box (run db))
          Expected = fun data -> [| box (expected data) |]
          Ordered = true
          Spine = ValueNone
          Violations = [||]
          InMemory = ValueNone }

    let ordered scenario = { scenario with Ordered = true }

    /// The operators the source chain must consist of, outermost last.
    let flat spine scenario =
        { scenario with
            Spine = ValueSome spine }

    /// What is wrong with the expression tree today; the scenario fails once that stops being true.
    let violating violations scenario =
        { scenario with
            Violations = violations }

    /// The rows that the in-memory source gives today where they are not the expected ones, which LINQ to Objects gives
    /// and a provider should give; the scenario fails once that stops being true.
    let givingInMemory (rows: Data -> seq<'T>) scenario =
        { scenario with
            InMemory = ValueSome(fun data -> [| for row in rows data -> box row |]) }

    [<NoEquality; NoComparison>]
    type private Observed =
        { Expression: Expression
          Violations: Violation[]
          Rows: obj[] }

    let rec private rootCause (error: exn) =
        match error, error.InnerException with
        | :? TargetInvocationException, null -> error
        | :? TargetInvocationException, inner -> rootCause inner
        | _ -> error

    let private observe (scenario: Scenario) =
        let provider = CapturingQueryProvider()
        let data = Data()

        let observed =
            try
                match scenario.Run(Db.inMemory provider data) with
                | Outcome.Rows rows ->
                    let stayed = obj.ReferenceEquals(rows.Provider, provider)

                    { Expression = rows.Expression
                      Violations = (if stayed then [||] else [| Violation.LeftProvider |])
                      Rows = [| for row in rows -> row |] }
                // A query that is counted, summed or searched is executed by the operator that gives the value.
                // Enumerating the rows of a query is an execution too, and so is every query that a function on the
                // client runs while it goes through those rows: the provider made the value only if every
                // execution is such an operator. The last one is the expression that is checked as a whole; whatever
                // ran before it went to the provider too.
                | Outcome.Value value when provider.Executed.Count > 0 ->
                    let executed = Array.ofSeq provider.Executed
                    let last = Array.last executed
                    let earlier = Array.take (executed.Length - 1) executed

                    { Expression = last
                      Violations =
                        [| for expression in earlier do
                               yield! ProviderShape.violations expression

                           if not (Array.forall ProviderShape.isTerminalOperator executed) then
                               Violation.LeftProvider |]
                      Rows = [| value |] }
                | Outcome.Value value ->
                    { Expression = Expression.Empty()
                      Violations = [| Violation.LeftProvider |]
                      Rows = [| value |] }
            with error ->
                { Expression = Expression.Empty()
                  Violations = [| Violation.Throws((rootCause error).GetType().Name) |]
                  Rows = [||] }

        data, observed

    let private inOrder ordered (rows: obj[]) =
        let rendered = Array.map render rows
        if ordered then rendered else Array.sort rendered

    /// Everything the scenario gets wrong, empty when it behaves as described.
    let failures (scenario: Scenario) =
        let data, observed = observe scenario

        // Every occurrence counts: a tree with two blocks is not a tree with one
        let violations =
            [| yield! observed.Violations; yield! ProviderShape.violations observed.Expression |]
            |> Array.sort

        let threw =
            violations
            |> Array.exists (function
                | Violation.Throws _ -> true
                | _ -> false)

        let expectedViolations = scenario.Violations |> Array.sort

        [| if violations <> expectedViolations then
               $"violations: expected %A{expectedViolations}, got %A{violations}"

           if not threw then
               let expectedRows =
                   match scenario.InMemory with
                   | ValueSome inMemory -> inMemory
                   | ValueNone -> scenario.Expected

               let expected = inOrder scenario.Ordered (expectedRows data)
               let actual = inOrder scenario.Ordered observed.Rows

               if expected <> actual then
                   $"rows: expected %A{expected}, got %A{actual}"

               match scenario.Spine with
               | ValueSome spine when spine <> ProviderShape.spine observed.Expression ->
                   $"operators: expected %A{spine}, got %A{ProviderShape.spine observed.Expression}"
               | _ -> () |]
        |> Array.map (fun failure -> $"{scenario.Name}: {failure}\n  in {observed.Expression}")

    let check scenario =
        match failures scenario with
        | [||] -> ()
        | failures -> failwith (String.concat "\n" failures)
