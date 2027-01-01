// Copyright (c) 2013 Anh-Dung Phan and Fantomas contributors. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from fsprojects/fantomas 6e286d12a12f023face10866c9b205cb92f4ed01, analyzers/Fantomas.Analyzers/AnnotationAnalyzer.fs.
module AnnotationAnalyzer

open System
open FSharp.Analyzers

let rec private typed (node: ISynPat) =
    match node with
    | :? ISynPatTyped -> true
    | :? ISynPatParen as parenthesized -> typed parenthesized.Pat
    | :? ISynPatAttrib as attributed -> typed attributed.Pat
    | :? ISynPatTuple as tuple ->
        let elements = tuple.ElementPats
        not elements.IsEmpty && List.forall typed elements
    | _ -> false

let rec private unitParameter (node: ISynPat) =
    match node with
    | :? ISynPatParen as parenthesized -> unitParameter parenthesized.Pat
    | :? ISynPatConst as pattern -> pattern.Constant :? ISynConstUnit
    | _ -> false

let private testBinding (node: ISynBinding) =
    node.Attributes
    |> List.collect _.Attributes
    |> List.exists (fun attr ->
        let name = Array.last (attr.TypeName.Text.Split '.')

        let name =
            if name.EndsWith("Attribute", StringComparison.Ordinal) then
                name.Substring(0, name.Length - 9)
            else
                name

        List.contains
            name
            [
                "Test"
                "TestCase"
                "TestCaseSource"
                "Theory"
                "Property"
                "SetUp"
                "TearDown"
                "OneTimeSetUp"
                "OneTimeTearDown"
                "Explicit"
                "Ignore"
            ])

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "FANTOMAS-ANNOTATE-001" {
                onSyntax (fun (c: Context<ISynBinding>) ->
                    let isLet =
                        List.contains c.Node.LeadingKeyword.SourceText [ "let"; "let rec"; "and"; "static let"; "static let rec" ]

                    if
                        isLet
                        && not (testBinding c.Node)
                        && not (
                            Syntax.ancestors c.Node
                            |> Seq.exists (function
                                | :? ISynBinding as binding -> testBinding binding
                                | _ -> false)
                        )
                    then
                        let annotated = c.Node.ReturnInfo.IsSome

                        match c.Node.HeadPat with
                        | :? ISynPatNamed as head when not annotated ->
                            let name = head.Ident
                            Diagnostic.create name.Span $"`{name.Text}` has no type annotation." |> c.Emit
                        | :? ISynPatLongIdent as head ->
                            match head.ArgPats with
                            | :? ISynArgPatsPats as args ->
                                let name = head.LongDotId
                                let nameText = Array.last (name.Text.Split '.')
                                let parameters = args.Pats

                                for parameter in parameters do
                                    if not (typed parameter || unitParameter parameter) then
                                        Diagnostic.create parameter.Span $"A parameter of `{nameText}` has no type annotation."
                                        |> c.Emit

                                if not annotated then
                                    let what = if parameters.IsEmpty then "type" else "return type"

                                    let span =
                                        { name.Span with
                                            StartColumn = name.Span.EndColumn - nameText.Length
                                        }

                                    Diagnostic.create span $"`{nameText}` has no {what} annotation." |> c.Emit
                            | _ -> ()
                        | _ -> ())
            }
        ]
