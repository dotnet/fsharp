module Program

// NativeAOT emits property metadata only for specialname accessors, and union field getters are not specialname,
// so UnionCaseInfo.GetFields cannot see union fields regardless of what the quotation roots.
let unionFieldReads = [ "single-case union field"; "union match"; "union match without helpers" ]

// Expr.TryGetReflectedDefinition looks definitions up by metadata token, which NativeAOT does not provide.
let reflectedDefinitions = [ "reflected definition"; "reflected static constructor" ]

[<EntryPoint>]
let main _ =
    match QuotationTests.run (unionFieldReads @ reflectedDefinitions) with
    | [] ->
        stdout.WriteLine "Finished"
        0
    | failures ->
        for failure in failures do
            stdout.WriteLine("FAILED: " + failure)
        1
