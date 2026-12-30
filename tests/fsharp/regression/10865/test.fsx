// https://github.com/dotnet/fsharp/issues/10865
#r "nuget: FSharp.Data, 5.0.1"

open FSharp.Data

type Sample = CsvProvider<"data/sample.csv">

let row = Sample.GetSample().Rows |> Seq.head
if row.Close <> 1.5M then failwithf "unexpected row %A" row

do (System.Console.Out.WriteLine "Test Passed"; 
    printf "TEST PASSED OK" ; 
    exit 0)
