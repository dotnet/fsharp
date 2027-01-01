// Copyright (c) 2023 Ionide. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ionide/ionide-analyzers deed8db6196afcc7cde715aa16372bda0f2404bf, src/Ionide.Analyzers/Suggestion/StructDiscriminatedUnionAnalyzer.fs.
module StructDiscriminatedUnionAnalyzer

open FSharp.Analyzers

let private primitives =
    set
        [
            for name in
                [
                    "bool"
                    "byte"
                    "char"
                    "decimal"
                    "float"
                    "float32"
                    "int"
                    "int16"
                    "int64"
                    "sbyte"
                    "string"
                    "uint"
                    "uint16"
                ] -> "Microsoft.FSharp.Core." + name
            yield! [ "System.DateTime"; "System.Guid"; "System.TimeSpan" ]
        ]

let private primitiveCase (case: IFSharpUnionCase) =
    match case.Fields with
    | [] -> true
    | [ field ] ->
        let ty = field.FieldType

        not (ty.IsFunctionType || ty.IsAnonRecordType || ty.IsGenericParameter)
        && (defaultArg ty.TryGenericArguments []).IsEmpty
        && ty.BasicQualifiedName |> Option.exists primitives.Contains
    | _ -> false

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "IONIDE-012" {
                severity Severity.Info

                onTyped (fun (c: Context<IFSharpImplementationFileDeclarationEntity>) ->
                    let entity = c.Node.Entity

                    if entity.IsFSharpUnion && List.forall primitiveCase entity.UnionCases then
                        Typed.tryParent<IFSharpFile> c.Node
                        |> Option.map _.Syntax
                        |> Option.iter (fun syntax ->
                            Syntax.descendantsOfType<ISynTypeDefn> syntax
                            |> Seq.tryFind (fun node ->
                                (node.Span.StartLine, node.Span.StartColumn)
                                <= (c.Span.StartLine, c.Span.StartColumn)
                                && (node.Span.EndLine, node.Span.EndColumn) >= (c.Span.EndLine, c.Span.EndColumn))
                            |> Option.iter (fun node ->
                                let isStruct =
                                    node.TypeInfo.Attributes
                                    |> List.collect _.Attributes
                                    |> List.exists (fun attr ->
                                        let name = Array.last (attr.TypeName.Text.Split '.')
                                        name = "Struct" || name = "StructAttribute")

                                if not isStruct then
                                    let keyword = node.LeadingKeyword

                                    let span, text =
                                        if keyword.SourceText = "and" then
                                            { c.Span with
                                                EndLine = c.Span.StartLine
                                                EndColumn = c.Span.StartColumn
                                            },
                                            "[<Struct>] "
                                        else
                                            { keyword.Span with
                                                EndLine = keyword.Span.StartLine
                                                EndColumn = keyword.Span.StartColumn
                                            },
                                            "[<Struct>]\n" + String.replicate keyword.Span.StartColumn " "

                                    Diagnostic.create node.Span "Consider adding [<Struct>] to Discriminated Union"
                                    |> Diagnostic.withSeverity Severity.Info
                                    |> Diagnostic.withFix "Use a struct union" [ { Span = span; NewText = text } ]
                                    |> c.Emit)))
            }
        ]
