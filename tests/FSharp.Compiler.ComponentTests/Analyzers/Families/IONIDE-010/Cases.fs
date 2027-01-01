module IONIDE_010Cases

module ``pipe map to map List`` =

    let a b =
        b
        |> List.map (fun x -> x)
        |> List.map (fun y -> y)

module ``pipe map to map Seq`` =

    let a b =
        b
        |> Seq.map (fun x -> x)
        |> Seq.map (fun y -> y)

module ``pipe map to map Array`` =

    let a b =
        b
        |> Array.map (fun x -> x)
        |> Array.map (fun y -> y)

module ``pipe map to map Set`` =

    let a b =
        b
        |> Set.map (fun x -> x)
        |> Set.map (fun y -> y)

module ``pipe filter to map List`` =

    let a b =
        b
        |> List.filter (fun x -> x)
        |> List.map (fun y -> y)

module ``pipe filter to map Seq`` =

    let a b =
        b
        |> Seq.filter (fun x -> x)
        |> Seq.map (fun y -> y)

module ``pipe filter to map Array`` =

    let a b =
        b
        |> Array.filter (fun x -> x)
        |> Array.map (fun y -> y)

module ``pipe filter to map Set`` =

    let a b =
        b
        |> Set.filter (fun x -> x)
        |> Set.map (fun y -> y)

module ``pipe map to filter List`` =

    let a b =
        b
        |> List.map (fun x -> x)
        |> List.filter (fun y -> y)

module ``pipe map to filter Seq`` =

    let a b =
        b
        |> Seq.map (fun x -> x)
        |> Seq.filter (fun y -> y)

module ``pipe map to filter Array`` =

    let a b =
        b
        |> Array.map (fun x -> x)
        |> Array.filter (fun y -> y)

module ``pipe map to filter Set`` =

    let a b =
        b
        |> Set.map (fun x -> x)
        |> Set.filter (fun y -> y)

