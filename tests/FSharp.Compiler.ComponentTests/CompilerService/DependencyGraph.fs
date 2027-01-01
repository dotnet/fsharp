module CompilerService.DependencyGraph

open Xunit
open Internal.Utilities.DependencyGraph.Internal
open Internal.Utilities.DependencyGraph


[<Fact>]
let ``Can add a node to the graph`` () =
    let graph = DependencyGraph()
    graph.AddOrUpdateNode(1, 1) |> ignore
    Assert.Equal(1, graph.GetValue(1))

[<Fact>]
let ``Can add a node with dependencies to the graph`` () =
    let graph = DependencyGraph()
    graph.AddOrUpdateNode(1, 1)
    graph.AddOrUpdateNode(2, [ 1 ], (fun deps -> deps |> Seq.sum |> (+) 1))

    graph.AddOrUpdateNode(3, [ 2 ], (fun deps -> deps |> Seq.sum |> (+) 1))
    |> ignore

    graph.AddOrUpdateNode(4, [ 1; 3 ], (fun deps -> deps |> Seq.sum |> (+) 1))
    |> ignore

    Assert.Equal(2, graph.GetValue(2))
    Assert.Equal(3, graph.GetValue(3))
    Assert.Equal(5, graph.GetValue(4))

[<Fact>]
let ``Can update a value`` () =
    let graph = DependencyGraph()
    graph.AddOrUpdateNode(1, 1)
    graph.AddOrUpdateNode(2, [ 1 ], (fun deps -> deps |> Seq.sum |> (+) 1))

    graph.AddOrUpdateNode(3, [ 2 ], (fun deps -> deps |> Seq.sum |> (+) 1))
    |> ignore

    graph.AddOrUpdateNode(4, [ 1; 3 ], (fun deps -> deps |> Seq.sum |> (+) 1))
    |> ignore

    graph.AddOrUpdateNode(1, 2) |> ignore

    // Values were invalidated
    Assert.Equal(None, graph.Debug_Nodes[2].Value)
    Assert.Equal(None, graph.Debug_Nodes[3].Value)
    Assert.Equal(None, graph.Debug_Nodes[4].Value)

    Assert.Equal(7, graph.GetValue(4))
    Assert.Equal(Some 3, graph.Debug_Nodes[2].Value)
    Assert.Equal(Some 4, graph.Debug_Nodes[3].Value)
    Assert.Equal(Some 7, graph.Debug_Nodes[4].Value)

[<Fact>]
let ``Dependencies are ordered`` () =
    let graph = DependencyGraph()
    let input = [ 1..100 ]
    let ids = graph.AddList(seq { for x in input -> (x, [ x ]) })

    graph.AddOrUpdateNode(101, ids, (fun deps -> deps |> Seq.collect id |> Seq.toList))
    |> ignore

    Assert.Equal<int list>(input, graph.GetValue(101))
    graph.AddOrUpdateNode(35, [ 42 ]) |> ignore
    let expectedResult = input |> List.map (fun x -> if x = 35 then 42 else x)
    Assert.Equal<int list>(expectedResult, graph.GetValue(101))

[<Fact>]
let ``We can add a dependency between existing nodes`` () =
    let graph = DependencyGraph()
    graph.AddOrUpdateNode(1, [ 1 ])

    graph.AddOrUpdateNode(2, [ 1 ], (fun deps -> deps |> Seq.concat |> Seq.toList))
    |> ignore

    graph.AddOrUpdateNode(3, [ 3 ]) |> ignore
    Assert.Equal<int list>([ 1 ], graph.GetValue(2))
    graph.AddDependency(2, 3)
    Assert.Equal<int list>([ 1; 3 ], graph.GetValue(2))

[<Fact>]
let ``Can remove a node and update dependents`` () =
    let graph = DependencyGraph()
    graph.AddOrUpdateNode(1, 1)
    graph.AddOrUpdateNode(2, [ 1 ], (fun deps -> deps |> Seq.sum |> (+) 1))

    graph.AddOrUpdateNode(3, [ 2 ], (fun deps -> deps |> Seq.sum |> (+) 1))
    |> ignore

    graph.AddOrUpdateNode(4, [ 1; 3 ], (fun deps -> deps |> Seq.sum |> (+) 1))
    |> ignore

    // Check values before removal
    Assert.Equal(2, graph.GetValue(2))
    Assert.Equal(3, graph.GetValue(3))
    Assert.Equal(5, graph.GetValue(4))

    graph.RemoveNode(1) |> ignore

    // Check new values
    Assert.Equal(1, graph.GetValue(2))
    Assert.Equal(2, graph.GetValue(3))
    Assert.Equal(3, graph.GetValue(4))

[<Fact>]
let ``Dependents and dependencies can be enumerated while the graph changes`` () =
    let graph = LockOperatedDependencyGraph<int, int>() :> IThreadSafeDependencyGraph<_, _>
    graph.AddOrUpdateNode(1, 1)
    graph.AddOrUpdateNode(2, [ 1 ], Seq.sum)

    for dependent in graph.GetDependentsOf 1 do
        graph.AddOrUpdateNode(dependent + 10, [ 1 ], Seq.sum)

    for dependency in graph.GetDependenciesOf 2 do
        graph.RemoveDependency(2, dependency)

    Assert.Equal<int list>([ 12 ], graph.GetDependentsOf 1 |> Seq.toList)
    Assert.Empty(graph.GetDependenciesOf 2)

[<Fact>]
let ``Debug_GetNodes returns a snapshot of the graph`` () =
    let graph = LockOperatedDependencyGraph<int, int>() :> IThreadSafeDependencyGraph<_, _>
    graph.AddOrUpdateNode(1, 1)
    graph.AddOrUpdateNode(2, 2)

    let nodes = graph.Debug_GetNodes(fun _ -> true)
    graph.AddOrUpdateNode(3, 3)

    Assert.Equal<int list>([ 1; 2 ], nodes |> Seq.map _.Id |> Seq.sort |> Seq.toList)

type MyDiscriminatedUnion =
    | CaseA of int
    | CaseB of string

[<Fact>]
let ``GraphBuilder with discriminated union`` () =
    let graph = DependencyGraph<int, MyDiscriminatedUnion>()
    let builder = GraphBuilder(graph, [ 1 ], (fun values -> values |> Seq.head), ())
    builder.Graph.AddOrUpdateNode(1, CaseA 1)

    builder.AddDependentNode(
        2,
        (function
        | CaseA x -> CaseB(string x)
        | CaseB _ -> failwith "Unexpected case"),
        (fun values -> values |> Seq.head)
    )
    |> ignore

    Assert.Equal(CaseB "1", graph.GetValue(2))

[<Fact>]
let ``GraphBuilder with chained AddDependentNode calls`` () =
    let graph = DependencyGraph<int, MyDiscriminatedUnion>()
    let builder = GraphBuilder(graph, [ 1 ], (fun values -> values |> Seq.head), ())
    builder.Graph.AddOrUpdateNode(1, CaseA 1)

    let builder2 =
        builder.AddDependentNode(
            2,
            (function
            | CaseA x -> CaseB(string x)
            | CaseB _ -> failwith "Unexpected case"),
            (fun values -> values |> Seq.head)
        )

    builder2.AddDependentNode(
        3,
        (function
        | CaseB x -> CaseA(int x * 2)
        | CaseA _ -> failwith "Unexpected case"),
        (fun values -> values |> Seq.head)
    )
    |> ignore

    Assert.Equal(CaseB "1", graph.GetValue(2))
    Assert.Equal(CaseA 2, graph.GetValue(3))

    // Update the value of node 1
    builder.Graph.AddOrUpdateNode(1, CaseA 2) |> ignore

    // Values were invalidated
    Assert.Equal(None, graph.Debug_Nodes[2].Value)
    Assert.Equal(None, graph.Debug_Nodes[3].Value)

    // Check new values
    Assert.Equal(CaseB "2", graph.GetValue(2))
    Assert.Equal(CaseA 4, graph.GetValue(3))

[<Fact>]
let ``Thread-safe graph returns edges that later changes do not affect`` () =
    let graph = LockOperatedDependencyGraph<int, int>() :> IThreadSafeDependencyGraph<_, _>
    graph.AddOrUpdateNode(1, 1)
    graph.AddOrUpdateNode(2, [ 1 ], Seq.sum)
    let dependents = graph.GetDependentsOf 1
    let dependencies = graph.GetDependenciesOf 2

    graph.AddOrUpdateNode(3, [ 1 ], Seq.sum)
    graph.AddDependency(2, 3)

    Assert.Equal<int>([ 2 ], dependents)
    Assert.Equal<int>([ 1 ], dependencies)
