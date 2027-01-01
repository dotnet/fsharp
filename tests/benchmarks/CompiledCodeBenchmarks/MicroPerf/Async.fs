module Async

open BenchmarkDotNet.Attributes

[<SimpleJob(launchCount = 2, warmupCount = 1, iterationCount = 2)>]
[<GcServer(true)>]
[<MemoryDiagnoser>]
[<MarkdownExporterAttribute.GitHub>]
type AsyncWhileMemoryBench() =

  [<Params(1000, 10000)>]
  member val Length = 0 with get, set

  [<Benchmark>]
  member x.Run() =
    async {
      let mutable i = 0
      while i < x.Length do
        i <- i + 1
      return i
    } |> Async.StartAsTask

[<MemoryDiagnoser>]
[<MarkdownExporterAttribute.GitHub>]
type AsyncBindBench() =

  [<Benchmark>]
  member _.Run() =
    let rec loop i acc =
      async {
        if i = 10_000 then
          return acc
        else
          let! x = async.Return i
          let! y = async { try return x with _ -> return 0 }
          return! loop (i + 1) (acc + y)
      }
    loop 0 0 |> Async.RunSynchronously