// Parity: Upstream parse-only snippets have malformed Module headers and offside indentation corrected so the corpus compiles.
module FL0071Cases

module ``AtMaxComplexity ifElseExpressions`` =
    let f() =
        if true then ()
        elif true then ()
        elif true then ()
        elif true then ()
        elif true then ()

module ``ExceedsThreshold ifElseExpressions`` =
    let f() =
        if true then ()
        elif true then ()
        elif true then ()
        elif true then ()
        elif true then ()
        elif true then ()

module ``AtMaxComplexity forExpressions`` =
    let f() =
        for i = 0 to 1 do ()
        for i = 0 to 1 do ()
        for i = 0 to 1 do ()
        for i = 0 to 1 do ()
        for i = 0 to 1 do ()

module ``ExceedsThreshold forExpressions`` =
    let f() =
        for i = 0 to 1 do ()
        for i = 0 to 1 do ()
        for i = 0 to 1 do ()
        for i = 0 to 1 do ()
        for i = 0 to 1 do ()
        for i = 0 to 1 do ()

module ``AtMaxComplexity foreachExpressions`` =
    let f() =
        for _ in [] do ()
        for _ in [] do ()
        for _ in [] do ()
        for _ in [] do ()
        for _ in [] do ()

module ``ExceedsThreshold foreachExpressions`` =
    let f() =
        for _ in [] do ()
        for _ in [] do ()
        for _ in [] do ()
        for _ in [] do ()
        for _ in [] do ()
        for _ in [] do ()

module ``AtMaxComplexity whileExpressions`` =
    let f() =
        while false do ()
        while false do ()
        while false do ()
        while false do ()
        while false do ()

module ``ExceedsThreshold whileExpressions`` =
    let f() =
        while false do ()
        while false do ()
        while false do ()
        while false do ()
        while false do ()
        while false do ()

module ``AtMaxComplexity matchExpression`` =
    let f() =
        match "dummyString" with
        | "1" -> ()
        | "2" -> ()
        | "3" -> ()
        | "4" -> ()
        | _ -> ()

module ``ExceedsThreshold matchExpression`` =
    let f() =
        match "dummyString" with
        | "1" -> ()
        | "2" -> ()
        | "3" -> ()
        | "4" -> ()
        | "5" -> ()
        | _ -> ()

module ``AtMaxComplexity matchExpressionWithCombinedPatterns`` =
    let f() =
        match "dummyString" with
        | "1"
        | "2"
        | "3"
        | "4"
        | _ -> ()

module ``ExceedsThreshold matchExpressionWithCombinedPatterns`` =
    let f() =
        match "dummyString" with
        | "1"
        | "2"
        | "3"
        | "4"
        | "5"
        | _ -> ()

module ``AtMaxComplexity matchFunction`` =
    let f =
        function
        | "1"
        | "2"
        | "3"
        | "4"
        | _ -> ()
    f "dummyString"

module ``ExceedsThreshold matchFunction`` =
    let f =
        function
        | "1"
        | "2"
        | "3"
        | "4"
        | "5"
        | _ -> ()
    f "dummyString"

module ``AtMaxComplexity matchBang`` =
    let a =
        async {
            match! async { return "dummyString" } with
            | "1"
            | "2"
            | "3"
            | "4"
            | _ -> ()
        }

module ``ExceedsThreshold matchBang`` =
    let a =
        async {
            match! async { return "dummyString" } with
            | "1"
            | "2"
            | "3"
            | "4"
            | "5"
            | _ -> ()
        }

module ``AtMaxComplexity ifThenExpressionWithMultipleAndConditionals`` =
    let f() =
        if true && true && true && true && true then ()

module ``ExceedsThreshold ifThenExpressionWithMultipleAndConditionals`` =
    let f() =
        if true && true && true && true && true && true then ()

module ``AtMaxComplexity ifThenExpressionWithMultipleOrConditionals`` =
    let f() =
        if true || true || true || true || true then ()

module ``ExceedsThreshold ifThenExpressionWithMultipleOrConditionals`` =
    let f() =
        if true || true || true || true || true || true then ()

module ``AtMaxComplexity whileWithBooleanOperatorsInConditionExpressions`` =
    let f() =
        while true && true && true && true && true do ()

module ``ExceedsThreshold whileWithBooleanOperatorsInConditionExpressions`` =
    let f() =
        while true && true && true && true && true && true do ()

module ``TestLogicalOperatorsInMatch`` =
    let f() =
        match "dummyString" with
        | x when x = "6" || x = "7" -> ()
        | x when x = "12" || x = "13" -> ()
        | x when x = "18" || x = "19" -> ()
        | x when x = "24" || x = "25" -> ()
        | x when x = "30" || x = "31" -> ()
        | _ -> ()

module ``TestMultipleLogicalOperatorsInSingleMatchClause`` =
    let f() =
        match "dummyString" with
        | x when x = "1" || x = "2" || x = "3" || x = "4" || x = "5" || x = "6" -> ()
        | _ -> ()

module ``EnsureNoErrorWhenLogicalExpressionOutsideCondition`` =
    let f() =
        let t = true || false || false || false || false || false || false 
        ()

module ``EnsureComplexityOfFunctionsWithLowComplexityAreIndependent`` =
    let f() =
        match "dummyString" with
        | x when x = "2" || x = "3" -> ()
        | _ -> ()
    let g() =
        match "dummyString" with
        | x when x = "2" || x = "3" -> ()
        | _ -> ()

module ``EnsureComplexityOfFunctionsAreIndependent`` =
    let f() =
        match "dummyString" with
        | "1" -> ()
        | "2" -> ()
        | "3" -> ()
        | "4" -> ()
        | "5" -> ()
        | _ -> ()
    let g() =
        match "dummyString" with
        | "1" -> ()
        | "2" -> ()
        | "3" -> ()
        | "4" -> ()
        | _ -> ()

module ``EnsureComplexityOfNestedFunctionsWithLowComplexityAreIndependent`` =
    let f() =
        let g() =
            match "dummyString" with
            | "1" -> ()
            | "2" -> ()
            | "3" -> ()
            | "4" -> ()
            | _ -> ()
        let h() =
            match "dummyString" with
            | "1" -> ()
            | "2" -> ()
            | "3" -> ()
            | "4" -> ()
            | _ -> ()
        ()

module ``EnsureComplexityOfNestedFunctionsAreIndependent`` =
    let f() =
        let g() =
            match "dummyString" with
            | "1" -> ()
            | "2" -> ()
            | "3" -> ()
            | "4" -> ()
            | "5" -> ()
            | _ -> ()
        let h() =
            match "dummyString" with
            | "1" -> ()
            | "2" -> ()
            | "3" -> ()
            | "4" -> ()
            | _ -> ()
        match "dummyString" with
        | "1" -> ()
        | "2" -> ()
        | "3" -> ()
        | "4" -> ()
        | "5" -> ()
        | _ -> ()

module ``EnsureRedundantWarningsNotReported`` =
    let f (str: string) =
        match str with
        | "1" ->
            match str with
            | "A" -> ()
            | "B" -> ()
        | "2" ->
            match str with
            | "A" -> ()
            | "B" -> ()
        | "3" ->
            match str with
            | "A" -> ()
            | "B" -> ()
        | "4" ->
            match str with
            | "A" -> ()
            | "B" -> ()
        | "5" ->
            match str with
            | "A" -> ()
            | "B" -> ()
        | "6" ->
            match str with
            | "A" -> ()
            | "B" -> ()
        | "7" ->
            match str with
            | "A" -> ()
            | "B" -> ()
        | "8" ->
            match str with
            | "A" -> ()
            | "B" -> ()
        | "9" ->
            match str with
            | "A" -> ()
            | "B" -> ()
        | "10" ->
            match str with
            | "A" -> ()
            | "B" -> ()

