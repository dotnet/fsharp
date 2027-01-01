// Copyright (c) 2014-2026 FSharpLint contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/FSharpLint d2607f5c68fe0e8c0366e815692cb8d314e254a3, src/FSharpLint.Core/Rules/Conventions/CyclomaticComplexity.fs (MaxComplexity = 5, as in the upstream tests).
module CyclomaticComplexity

open FSharp.Analyzers

[<NoEquality; NoComparison>]
type private Scope =
    {
        Node: ISynBinding
        Span: SourceSpan
        Complexity: int
    }

let rec private cases (pattern: ISynPat) =
    match pattern with
    | :? ISynPatOr as alternatives -> 1 + cases alternatives.LhsPat
    | _ -> 1

let rec private operators count (nodes: ISyntaxNode list) =
    let identifier text =
        operators (
            count
            + if text = "op_BooleanOr" || text = "op_BooleanAnd" then
                  1
              else
                  0
        )

    let clauses (clauses: ISynMatchClause list) rest =
        operators
            count
            [
                for clause in clauses do
                    yield! clause.WhenExpr |> Option.toList |> List.map (fun expr -> expr :> ISyntaxNode)
                yield! rest
            ]

    match nodes with
    | first :: rest ->
        match first with
        | :? ISynExprApp as application -> operators count [ yield application.FuncExpr; yield application.ArgExpr; yield! rest ]
        | :? ISynExprParen as parenthesized -> operators count [ yield parenthesized.Expr; yield! rest ]
        | :? ISynExprIdent as name -> identifier name.Ident.Text rest
        | :? ISynExprLongIdent as name -> identifier name.LongDotId.Text rest
        | :? ISynExprMatch as matching -> clauses matching.Clauses rest
        | :? ISynExprMatchBang as matching -> clauses matching.Clauses rest
        | :? ISynExprMatchLambda as matching -> clauses matching.MatchClauses rest
        | _ -> count
    | [] -> count

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FL0071" {
                onSyntax (fun (c: Context<IParsedInputImplFile>) ->
                    let mutable stack: Scope list = []
                    let finished = ResizeArray<Scope>()

                    for node in Syntax.descendants c.Node do
                        match node with
                        | :? ISynBinding as binding ->
                            match stack with
                            | head :: tail when
                                not (
                                    Syntax.ancestors node
                                    |> Seq.exists (fun parent -> System.Object.Equals(parent, head.Node))
                                )
                                ->
                                stack <- tail

                                if head.Complexity > 5 then
                                    finished.Add head
                            | _ -> ()

                            stack <-
                                {
                                    Node = binding
                                    Span =
                                        { node.Span with
                                            EndLine = binding.Expr.Span.EndLine
                                            EndColumn = binding.Expr.Span.EndColumn
                                        }
                                    Complexity = 0
                                }
                                :: stack
                        | _ -> ()

                        let matchComplexity (clauses: ISynMatchClause list) =
                            (clauses |> List.sumBy (fun clause -> cases clause.Pat)) + operators 0 [ node ]

                        let increment =
                            match node with
                            | :? ISynExprFor
                            | :? ISynExprForEach -> 1
                            | :? ISynExprWhile as loop -> 1 + operators 0 [ loop.WhileExpr ]
                            | :? ISynExprIfThenElse as conditional -> 1 + operators 0 [ conditional.IfExpr ]
                            | :? ISynExprMatch as matching -> matchComplexity matching.Clauses
                            | :? ISynExprMatchBang as matching -> matchComplexity matching.Clauses
                            | :? ISynExprMatchLambda as matching -> matchComplexity matching.MatchClauses
                            | _ -> 0

                        match stack with
                        | head :: tail when increment <> 0 ->
                            stack <-
                                { head with
                                    Complexity = head.Complexity + increment
                                }
                                :: tail
                        | _ -> ()

                    let active =
                        stack
                        |> Seq.filter (fun scope -> scope.Complexity > 5)
                        |> Seq.sortByDescending _.Complexity
                        |> Seq.distinctBy (fun scope -> scope.Span.StartLine, scope.Span.StartColumn)

                    seq {
                        yield! active
                        yield! finished
                    }
                    |> Seq.distinctBy (fun scope -> scope.Span.StartLine, scope.Span.StartColumn, scope.Complexity)
                    |> Seq.sortBy (fun scope -> scope.Span.StartColumn, scope.Span.StartLine)
                    |> Seq.iter (fun scope ->
                        Diagnostic.create
                            scope.Span
                            $"The cyclomatic complexity of this section is {scope.Complexity}, which exceeds the maximum suggested complexity of 5."
                        |> c.Emit))
            }
        ]
