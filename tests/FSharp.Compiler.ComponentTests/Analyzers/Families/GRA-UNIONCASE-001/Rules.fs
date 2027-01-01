// Copyright (c) G-Research. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from G-Research/fsharp-analyzers 7ab2d8906209560ed96808a27e57f41fe05000fa, src/FSharp.Analyzers/UnionCaseAnalyzer.fs.
module UnionCaseAnalyzer

open FSharp.Analyzers

let private names =
    set
        [
            yield! [ "None"; "Some"; "ValueNone"; "ValueSome"; "Ok"; "Error" ]
            for arity in 2..7 do
                for index in 1..arity -> $"Choice{index}Of{arity}"
        ]

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "GRA-UNIONCASE-001" {
                onTyped (fun (c: Context<IFSharpFile>) ->
                    let qualifiedAttributes =
                        c.Node.SymbolUses
                        |> List.choose (fun node ->
                            if node.Symbol.TryFullName = Some "Microsoft.FSharp.Core.RequireQualifiedAccessAttribute" then
                                Some node.Span
                            else
                                None)

                    for node in Syntax.descendantsOfType<ISynTypeDefn> c.Node.Syntax do
                        let info = node.TypeInfo

                        let qualified =
                            info.Attributes
                            |> List.collect _.Attributes
                            |> List.exists (fun attr ->
                                qualifiedAttributes
                                |> List.exists (fun span ->
                                    (attr.Span.StartLine, attr.Span.StartColumn)
                                    <= (span.StartLine, span.StartColumn)
                                    && (attr.Span.EndLine, attr.Span.EndColumn) >= (span.EndLine, span.EndColumn)))

                        if not qualified then
                            let union =
                                match node.TypeRepr with
                                | :? ISynTypeDefnReprSimple as simple ->
                                    match simple.SimpleRepr with
                                    | :? ISynTypeDefnSimpleReprUnion as union -> Some union
                                    | _ -> None
                                | _ -> None

                            match union with
                            | Some union ->
                                let keyword = node.LeadingKeyword

                                for case in union.UnionCases do
                                    let ident = case.Ident

                                    if names.Contains ident.Text then
                                        let span, text =
                                            if keyword.SourceText = "and" then
                                                { keyword.Span with
                                                    StartLine = keyword.Span.EndLine
                                                    StartColumn = keyword.Span.EndColumn
                                                },
                                                " [<RequireQualifiedAccess>]"
                                            else
                                                { keyword.Span with
                                                    EndLine = keyword.Span.StartLine
                                                    EndColumn = keyword.Span.StartColumn
                                                },
                                                "[<RequireQualifiedAccess>]\n" + String.replicate keyword.Span.StartColumn " "

                                        Diagnostic.create
                                            ident.Span
                                            "This discriminated union contains a case with the same name as a case from FSharp.Core. Consider renaming it or applying RequireQualifiedAccess to avoid clashes."
                                        |> Diagnostic.withFix "Require qualified access" [ { Span = span; NewText = text } ]
                                        |> c.Emit
                            | _ -> ())
            }
        ]
