// Copyright (c) 2013 Anh-Dung Phan and Fantomas contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/fantomas 6e286d12a12f023face10866c9b205cb92f4ed01, analyzers/Fantomas.Analyzers/XmlDocAnalyzer.fs.
module XmlDocAnalyzer

open FSharp.Analyzers

let private declarationName (node: ISyntaxNode) =
    match node with
    | :? ISynBinding as binding ->
        match binding.HeadPat with
        | :? ISynPatNamed as pattern -> Some(binding.XmlDoc, pattern.Ident.Span)
        | :? ISynPatLongIdent as pattern -> Some(binding.XmlDoc, pattern.LongDotId.Span)
        | _ -> None
    | :? ISynComponentInfo as info ->
        info.SynType
        |> Option.bind (fun ty ->
            seq {
                yield ty :> ISyntaxNode
                yield! Syntax.descendants ty
            }
            |> Seq.tryPick (function
                | :? ISynTypeLongIdent as identifier -> Some(info.XmlDoc, identifier.LongDotId.Span)
                | _ -> None))
    | :? ISynUnionCase as case -> Some(case.XmlDoc, case.Ident.Span)
    | :? ISynEnumCase as case -> Some(case.XmlDoc, case.Ident.Span)
    | :? ISynField as field -> field.IdOpt |> Option.map (fun name -> field.XmlDoc, name.Span)
    | _ -> None

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FANTOMAS-XMLDOC-001" {
                onTyped (fun (c: Context<IFSharpFile>) ->
                    for node in Syntax.descendants c.Node.Syntax do
                        match declarationName node with
                        | Some(doc, name) when not doc.Lines.IsEmpty ->
                            let inSignature =
                                c.Node.SymbolUses
                                |> List.exists (fun usage ->
                                    (usage.Span.EndLine, usage.Span.EndColumn) = (name.EndLine, name.EndColumn)
                                    && (match usage.Symbol.SignatureLocation, usage.Symbol.TryDeclarationLocation with
                                        | Some signature, Some declaration -> signature.FileName <> declaration.FileName
                                        | _ -> false))

                            if inSignature then
                                Diagnostic.create
                                    doc.Span
                                    "Move this documentation comment to the signature file. Keeping a copy in both is a second one to keep in step, and the signature is the one readers and tooling see."
                                |> c.Emit
                        | _ -> ())
            }
        ]
