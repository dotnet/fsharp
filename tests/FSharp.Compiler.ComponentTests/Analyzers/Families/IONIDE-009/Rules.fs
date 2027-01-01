// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Performance/ReturnStructPartialActivePatternAnalyzer.fs.
module ReturnStructPartialActivePatternAnalyzer

open System
open FSharp.Analyzers

let rec private terminalCases (node: ISynExpr) =
    let clauses (clauses: ISynMatchClause list) =
        clauses |> List.collect (fun clause -> terminalCases clause.ResultExpr)

    match node with
    | :? ISynExprApp as application ->
        match application.FuncExpr with
        | :? ISynExprIdent as identifier when identifier.Ident.Text = "Some" -> [ identifier.Ident ]
        | _ -> []
    | :? ISynExprIdent as identifier when identifier.Ident.Text = "None" -> [ identifier.Ident ]
    | :? ISynExprTryFinally as guarded ->
        [
            yield! terminalCases guarded.TryExpr
            yield! terminalCases guarded.FinallyExpr
        ]
    | :? ISynExprIfThenElse as conditional when conditional.ElseExpr.IsSome ->
        [
            yield! terminalCases conditional.ThenExpr
            yield! terminalCases conditional.ElseExpr.Value
        ]
    | :? ISynExprSequential as sequential -> [ yield! terminalCases sequential.Expr1; yield! terminalCases sequential.Expr2 ]
    | :? ISynExprMatch as matching -> clauses matching.Clauses
    | :? ISynExprMatchBang as matching -> clauses matching.Clauses
    | :? ISynExprMatchLambda as matching -> clauses matching.MatchClauses
    | :? ISynExprTryWith as guarded -> [ yield! terminalCases guarded.TryExpr; yield! clauses guarded.WithCases ]
    | :? ISynExprLetOrUse as binding -> terminalCases binding.Item.Body
    | :? ISynExprParen as parenthesized -> terminalCases parenthesized.Expr
    | :? ISynExprTyped as annotated -> terminalCases annotated.Expr
    | _ -> []

let private returnStruct (binding: ISynBinding) =
    binding.Attributes
    |> List.collect _.Attributes
    |> List.exists (fun attribute ->
        (attribute.Target |> Option.map _.Text) = Some "return"
        && List.contains (Array.last (attribute.TypeName.Text.Split '.')) [ "Struct"; "StructAttribute" ])

let private supportsStructActivePatterns version =
    List.contains version [ "preview"; "latest"; "latestmajor"; "default" ]
    || (match Double.TryParse(version, Globalization.NumberStyles.Number, Globalization.CultureInfo.InvariantCulture) with
        | true, version -> version >= 6.0
        | _ -> false)

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-009" {
                severity Severity.Info

                onTyped (fun (c: Context<IFSharpFile>) ->
                    if supportsStructActivePatterns c.Project.LanguageVersion then
                        for declaration in Syntax.descendantsOfType<ISynModuleDeclLet> c.Node.Syntax do
                            for binding in declaration.Bindings do
                                if not (returnStruct binding) then
                                    let name =
                                        match binding.HeadPat with
                                        | :? ISynPatNamed as pattern -> Some(pattern.Ident.Text, pattern.Ident.Span)
                                        | :? ISynPatLongIdent as pattern -> Some(pattern.LongDotId.Text, pattern.LongDotId.Span)
                                        | _ -> None

                                    match name with
                                    | Some(name, span) when name.EndsWith("|_|", StringComparison.Ordinal) ->
                                        let symbol =
                                            c.Node.SymbolUses
                                            |> List.tryPick (fun usage ->
                                                if (usage.Span.EndLine, usage.Span.EndColumn) = (span.EndLine, span.EndColumn) then
                                                    match usage.Symbol with
                                                    | :? IFSharpMemberOrFunctionOrValue as symbol when symbol.IsActivePattern ->
                                                        Some symbol
                                                    | _ -> None
                                                else
                                                    None)

                                        match symbol with
                                        | Some symbol when
                                            not symbol.ReturnParameter.Type.IsFunctionType
                                            && symbol.ReturnParameter.Type.BasicQualifiedName
                                               <> Some "Microsoft.FSharp.Core.voption`1"
                                            ->
                                            let keyword = binding.LeadingKeyword

                                            let insertion =
                                                { keyword.Span with
                                                    EndLine = keyword.Span.StartLine
                                                    EndColumn = keyword.Span.StartColumn
                                                }

                                            let optionType =
                                                binding.ReturnInfo
                                                |> Option.bind (fun annotation ->
                                                    match annotation.TypeName with
                                                    | :? ISynTypeApp as application ->
                                                        match application.TypeName with
                                                        | :? ISynTypeLongIdent as identifier when identifier.LongDotId.Text = "option" ->
                                                            Some identifier.LongDotId.Span
                                                        | _ -> None
                                                    | _ -> None)

                                            let edits =
                                                [
                                                    yield
                                                        {
                                                            Span = insertion
                                                            NewText = "[<return: Struct>]\n" + String.replicate insertion.StartColumn " "
                                                        }
                                                    match optionType with
                                                    | Some span -> yield { Span = span; NewText = "voption" }
                                                    | None -> ()
                                                    for token in terminalCases binding.Expr ->
                                                        {
                                                            Span = token.Span
                                                            NewText = "Value" + token.Text
                                                        }
                                                ]

                                            Diagnostic.create span "Consider adding [<return: Struct>] to partial active pattern."
                                            |> Diagnostic.withSeverity Severity.Info
                                            |> Diagnostic.withFix "Use a struct partial active pattern" edits
                                            |> c.Emit
                                        | _ -> ()
                                    | _ -> ())
            }
        ]
