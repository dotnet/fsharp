// Copyright (c) 2024-2026 ToolUp Analytics Ltd. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from ToolUp-Forge/toolup-forge dd04616f888256f56a0e3784af12debb56634a27, src/ToolUp.Remoting.Analyzers/{Analyzer,Extraction,Recognition}.fs.
module RemotingAuthAudit

open System
open FSharp.Analyzers

let private names (attributes: ISynAttributeList list) =
    attributes
    |> List.collect _.Attributes
    |> List.map (fun attribute ->
        let name = Array.last (attribute.TypeName.Text.Split '.')

        if name.Length > 9 && name.EndsWith("Attribute", StringComparison.Ordinal) then
            name.Substring(0, name.Length - 9)
        else
            name)
    |> Set.ofList

let rec private typeName (node: ISynType) =
    match node with
    | :? ISynTypeLongIdent as identifier -> Some(Array.last (identifier.LongDotId.Text.Split '.'))
    | :? ISynTypeApp as application -> typeName application.TypeName
    | :? ISynTypeParen as parenthesized -> typeName parenthesized.InnerType
    | _ -> None

let private inspect id (c: Context<'T>) =
    let records =
        Syntax.descendantsOfType<ISynTypeDefn> c.Node
        |> Seq.choose (fun node ->
            match node.TypeRepr with
            | :? ISynTypeDefnReprSimple as simple ->
                match simple.SimpleRepr with
                | :? ISynTypeDefnSimpleReprRecord as record ->
                    let fields =
                        record.RecordFieldsAndSpreads
                        |> List.choose (function
                            | :? ISynFieldOrSpreadField as field -> Some field.Field
                            | _ -> None)

                    Some(node.TypeInfo, fields)
                | _ -> None
            | _ -> None)
        |> Seq.toList

    let pii =
        records
        |> Seq.choose (fun (info, fields) ->
            if fields |> List.exists (fun field -> (names field.Attributes).Contains "PiiSafe") then
                info.SynType |> Option.bind typeName
            else
                None)
        |> Set.ofSeq

    for info, fields in records do
        if
            not ((names info.Attributes).Contains "NotRemotingApi")
            && not fields.IsEmpty
            && fields |> List.forall (fun field -> field.FieldType :? ISynTypeFun)
        then
            for field in fields do
                let attributes = names field.Attributes

                let classified =
                    [
                        "RequiresRole"
                        "RequiresClaim"
                        "TenantScoped"
                        "AllowAnonymous"
                        "PublicEndpoint"
                    ]
                    |> List.exists attributes.Contains

                let sensitive =
                    (match field.FieldType with
                     | :? ISynTypeFun as functionType -> typeName functionType.ArgType
                     | _ -> None)
                    |> Option.exists pii.Contains

                if
                    id = "TUR0001" && not classified
                    || id = "TUR0002" && sensitive && not (attributes.Contains "Audit")
                then
                    field.IdOpt
                    |> Option.iter (fun name ->
                        let insertion =
                            field.Attributes
                            |> List.tryHead
                            |> Option.map _.Span
                            |> Option.defaultValue name.Span

                        let insertion =
                            { insertion with
                                EndLine = insertion.StartLine
                                EndColumn = insertion.StartColumn
                            }

                        let message, replacement, severity =
                            if id = "TUR0001" then
                                $"API method '{name.Text}' carries no authorisation classification. Add one of [<RequiresRole>], [<RequiresClaim>], [<TenantScoped>], [<AllowAnonymous>], or [<PublicEndpoint>] — otherwise ToolUp.Remoting refuses to start when this record is composed (Phase 69d).",
                                "[<AllowAnonymous>] ",
                                Severity.Error
                            else
                                $"API method '{name.Text}' takes an input record with a [<PiiSafe>] field but carries no [<Audit(...)>]. Compliance-sensitive methods should opt into dispatcher-emitted audit (Phase 69h).",
                                "[<Audit(\"Custom:TODO\")>] ",
                                Severity.Warning

                        Diagnostic.create name.Span message
                        |> Diagnostic.withSeverity severity
                        |> Diagnostic.withFix
                            "Add a classification placeholder"
                            [
                                {
                                    Span = insertion
                                    NewText = replacement
                                }
                            ]
                        |> c.Emit)

[<AnalyzerExport>]
let register () =
    let auditEnabled () =
        match Environment.GetEnvironmentVariable "TOOLUP_REMOTING_ANALYZER_AUDIT" with
        | null -> false
        | value -> List.contains (value.Trim().ToLowerInvariant()) [ "1"; "true"; "yes"; "on" ]

    analyzer
        [
            rule "TUR0001" {
                severity Severity.Error
                onSyntaxKinds [ SyntaxKind.ParsedInputImplFile ] (inspect "TUR0001")
            }
            rule "TUR0002" {
                onSyntax (fun (c: Context<IParsedInputImplFile>) ->
                    if auditEnabled () then
                        inspect "TUR0002" c)
            }
        ]
