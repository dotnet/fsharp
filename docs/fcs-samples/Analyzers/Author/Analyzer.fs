module FSharp.Sample.Analyzers

open FSharp.Analyzers

let private simplifyBooleanIf =
    rule "SMPL0001" {
        title "Simplify a Boolean if"

        onSyntax (fun (c: Context<ISynExprIfThenElse>) ->
            let node = c.Node

            match node.ThenExpr, node.ElseExpr with
            | SynExpr.Const thenExpr, Some(SynExpr.Const elseExpr) ->
                match thenExpr.Constant, elseExpr.Constant with
                | SynConst.Bool thenValue, SynConst.Bool elseValue when
                    thenValue.Item
                    && not elseValue.Item
                    && not (node.IsElif || node.IsFromErrorRecovery || Syntax.containsDirectives node)
                    && not (Syntax.ancestors node |> Seq.exists (fun parent -> parent :? ISynExprQuote))
                    ->
                    // The annotation keeps the condition Boolean when only the if constrained its type.
                    // Generated code names the type by a path that code cannot redefine.
                    let edit = { Span = c.Span; NewText = $"({node.IfExpr.SourceText} : global.System.Boolean)" }

                    let diagnostic =
                        Diagnostic.create c.Span "Return the condition instead of a Boolean if expression."
                        |> Diagnostic.withFix "Use the condition" [ edit ]

                    c.Emit diagnostic
                | _ -> ()
            | _ -> ())
    }

[<AnalyzerExport>]
let rules () =
    analyzer
        [
            simplifyBooleanIf
            rule "SMPL0002" {
                severity Severity.Info

                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    if c.Node.Member.TryFullName = Some "Microsoft.FSharp.Collections.List.head" then
                        c.Report "List.head fails on an empty list; match on the list instead.")
            }
        ]
