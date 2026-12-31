// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module internal AnalyzerContractsGenerator

open AnalyzerModel

let private fields values =
    values
    |> List.map (fun (name, fieldType) ->
        let documentation =
            match name, fieldType with
            | "IsFromNameOf", _ -> "    /// True for an unevaluated intrinsic nameof operand; IsFromUse retains its original source-reference meaning.\n"
            | "IsConstructorInitializer", _ -> "    /// True for a base/self constructor initializer or object-expression base, not an ordinary object creation.\n"
            | "Syntax", "ISyntaxNode option" -> "    /// The associated source occurrence, resolved lazily from the shared file syntax view.\n"
            | "Arguments", "CallArgument list" -> "    /// Checked arguments in formal parameter order, including any extension receiver; metadata is computed only when requested.\n"
            | "EntryPoint", "ProjectEntryPoint option" -> "    /// None for libraries/netmodules; implicit main has no fabricated member symbol.\n"
            | "GetTypeByMetadataName", _ -> "    /// Case-sensitive CLR name (nested types use +, generic arity uses `).\n    /// Searches this compilation, its core library, then its references.\n    /// Missing or ambiguous names return None; both hits and misses are cached.\n"
            | _ -> ""
        documentation + $"    abstract {name}: {fieldType}")
    |> String.concat "\n"

let private interfaceText first name baseName members =
    (if first then
         "[<Interface>]\ntype "
     else
         "and [<Interface>] ")
    + name
    + " =\n"
    + (if baseName = "" then "" else $"    inherit {baseName}\n")
    + fields members
    + "\n"

let private fieldMembers values =
    exposed values |> List.map (fun field -> field.Name, field.Type)

let private root = "src/FSharp.Analyzers.Contracts/"

let generate (model: Model) =
    let documents = ResizeArray<string * string>()

    let emit name lines =
        documents.Add(root + name, String.concat "\n" lines)

    let types family =
        model.Types |> List.filter (fun t -> not t.Hidden && t.Family = family)

    let kindTypes =
        [ "SyntaxKind", "Syntax"; "TriviaKind", "Trivia"; "ExprKind", "Typed" ]

    let enums =
        [
            "namespace FSharp.Analyzers"
            ""
            for name, family in kindTypes do
                "[<RequireQualifiedAccess>]"
                $"type {name} ="

                for t in types family do
                    for c in publicCases t do
                        if c.Kind > 0 then
                            $"    | {kindName c} = {c.Kind}"

                if family = "Typed" then
                    for p in publicPatterns model do
                        $"    | {p.Interface.Substring 1} = {p.Kind}"

                    for KeyValue(name, number) in model.SpecialKinds do
                        $"    | FSharp{name} = {number}"

                ""
            for t in types "Enums" do
                "[<RequireQualifiedAccess>]"
                $"type {t.Name} ="

                for c in publicCases t do
                    $"    | {c.Name} = {c.Kind}"

                ""
        ]

    emit "Kinds.Generated.fs" enums

    let syntax =
        [
            "namespace FSharp.Analyzers\n"
            "/// Syntax views preserve source occurrences and expose only declared syntax, not compiler debug state."
            interfaceText
                true
                "ISyntaxNode"
                "IAnalysisNode"
                [
                    "Kind", "SyntaxKind"
                    "Parent", "ISyntaxNode option"
                    "Children", "ISyntaxNode list"
                ]
            interfaceText false "ISyntaxValue" "IAnalysisNode" []
            for t in model.Types do
                if not t.Hidden && (t.Family = "Syntax" || t.Family = "Trivia") then
                    let baseName =
                        if t.Family = "Syntax" then
                            "ISyntaxNode"
                        else
                            "ISyntaxValue"

                    if t.Cases.Length > 1 then
                        interfaceText
                            false
                            ("I" + t.Name)
                            baseName
                            (if t.Family = "Trivia" then
                                 [ ("Kind", "TriviaKind") ]
                             else
                                 [])

                    for c in publicCases t do
                        interfaceText false c.Interface (if t.Cases.Length > 1 then "I" + t.Name else baseName) (fieldMembers c.Fields)
        ]

    emit "Syntax.Generated.fs" syntax

    let mutable firstSymbol = true

    let symbols =
        [
            "namespace FSharp.Analyzers\n"
            "/// Immutable symbol views retain FCS semantic equality."
            "/// Hosts built without type providers return false for provider flags and [] for StaticParameters."
            for t in types "Symbols" do
                let baseName = if t.BaseType = "" then "ISymbolView" else "I" + t.BaseType

                if t.Cases.Length > 1 then
                    interfaceText firstSymbol ("I" + t.Name) baseName []
                    firstSymbol <- false

                for c in publicCases t do
                    interfaceText firstSymbol c.Interface (if t.Cases.Length > 1 then "I" + t.Name else baseName)
                        [ yield! fieldMembers c.Fields
                          if t.Name = "FSharpAssemblySignature" then
                              "FindEntityByPath", "string list -> IFSharpEntity option" ]
                    firstSymbol <- false
        ]

    emit
        "Symbols.Generated.fs"
        [
            yield! symbols
            "and [<Sealed>] ConstantValue internal (kind: ConstantKind, value: objnull, typeValue: IFSharpType option, arrayValue: System.Lazy<ConstantValue list option>) ="
            "    member _.Kind = kind"
            for name, fieldType in constantTypes do
                $"    member _.Try{name} = tryUnbox<{fieldType}> value"
            "    member _.TryType = typeValue"
            "    member _.TryArray = arrayValue.Value"
            "    member internal _.RawValue = value"
            "    override _.Equals other ="
            "        match other with | :? ConstantValue as other -> System.Object.Equals(value, other.RawValue) | _ -> false"
            "    override _.GetHashCode() = if isNull value then 0 else value.GetHashCode()"
        ]

    let typed =
        [
            "namespace FSharp.Analyzers\n"
            "/// Checked, pre-optimization source views omit compiler witnesses and debug state."
            interfaceText
                true
                "IExprNode"
                "IAnalysisNode"
                [
                    "Kind", "ExprKind"
                    "Parent", "IExprNode option"
                    "Children", "IExprNode list"
                    "Syntax", "ISyntaxNode option"
                ]
            interfaceText false "IFSharpExpr" "IExprNode" [ ("Type", "IFSharpType"); ("IsConstructorInitializer", "bool") ]
            interfaceText
                false
                "IFSharpFile"
                "IExprNode"
                [
                    "Syntax", "ISyntaxNode"
                    "Signature", "IFSharpAssemblySignature"
                    "OpenDeclarations", "IFSharpOpenDeclaration list"
                    "SymbolUses", "IFSharpSymbolUse list"
                ]
            for t in types "Typed" do
                if t.Name <> "FSharpExpr" then
                    let baseName =
                        if t.Name = "FSharpAssemblyContents" then
                            "ISymbolView"
                        else
                            "IExprNode"

                    if t.Cases.Length > 1 then
                        interfaceText false ("I" + t.Name) baseName []

                    for c in publicCases t do
                        interfaceText false c.Interface (if t.Cases.Length > 1 then "I" + t.Name else baseName) (fieldMembers c.Fields)
            for p in publicPatterns model do
                interfaceText false p.Interface "IFSharpExpr"
                    [ yield! fieldMembers p.Fields
                      if p.Name = "Call" || p.Name = "NewObject" then "Arguments", "CallArgument list" ]
            interfaceText false "IFSharpSignatureFile" "IFSharpFile" []
            interfaceText false "IFSharpDeclarationFile" "IExprNode" [ "FileName", "string" ]
            interfaceText false "IFSharpDeclaredSymbol" "IExprNode" [ "Symbol", "IFSharpSymbol" ]
            interfaceText
                false
                "IFSharpSymbolUse"
                "IExprNode"
                [
                    "Symbol", "IFSharpSymbol"
                    "Occurrence", "SymbolUseKind"
                    for _, name in occurrenceKinds do
                        "IsFrom" + name, "bool"
                    "IsFromNameOf", "bool"
                ]
            interfaceText
                false
                "IFSharpProjectSignature"
                "IExprNode"
                [
                    "Assembly", "IFSharpAssemblySignature"
                    "SourceFiles", "string list"
                    "ReferencedAssemblies", "IFSharpAssembly list"
                ]
            interfaceText false "IFSharpProject" "IFSharpProjectSignature"
                [ "Files", "IFSharpFile list"
                  "OutputKind", "OutputKind"
                  "EntryPoint", "ProjectEntryPoint option"
                  "GetTypeByMetadataName", "metadataName: string -> IFSharpEntity option" ]
            "/// Argument kind distinguishes explicit input, an omitted optional default and expanded param-array input; IsNamed is independent."
            "and [<Struct; NoEquality; NoComparison>] CallArgument ="
            "    { Expression: IFSharpExpr"
            "      Parameter: IFSharpParameter option"
            "      Kind: ArgumentKind"
            "      IsNamed: bool"
            "      IsExtensionReceiver: bool }"
        ]

    emit "Typed.Generated.fs" typed

    let patterns =
        let category name input (cases: (string * string) list) =
            [
                "[<RequireQualifiedAccess>]"
                $"module {name} ="
                for caseName, interfaceName in cases do
                    "    [<return: Struct>]"
                    $"    let (|{caseName}|_|) (node: {input}) = tryAs<{interfaceName}> node"
                ""
            ]

        [
            "namespace FSharp.Analyzers"
            ""
            "[<AutoOpen>]"
            "module private PatternHelpers ="
            "    let inline tryAs<'T> (node: obj) = match node with | :? 'T as value -> ValueSome value | _ -> ValueNone"
            ""
            "/// Allocation-free partial patterns narrow category views to their concrete typed fields."
            for t in model.Types do
                if
                    not t.Hidden
                    && t.Cases.Length > 1
                    && List.contains t.Family [ "Syntax"; "Trivia"; "Typed" ]
                then
                    let input =
                        if t.Family = "Syntax" then "ISyntaxNode"
                        elif t.Family = "Trivia" then "ISyntaxValue"
                        else "IExprNode"

                    yield! category t.Name input [ for c in publicCases t -> c.Name, c.Interface ]
            yield! category "FSharpExpr" "IExprNode" [ for p in publicPatterns model -> p.Name, p.Interface ]
        ]

    emit "Patterns.Generated.fs" patterns

    let kindArray prefix cases =
        cases |> List.map (fun c -> prefix + "." + kindName c) |> String.concat "; "

    let singletonRows prefix entries =
        entries
        |> List.map (fun (name, kind) -> $"typeof<{name}>, [| {prefix}.{kind} |]")
        |> List.chunkBySize 2
        |> List.map (fun rows -> "        " + String.concat "; " rows)

    let table =
        [
            "namespace FSharp.Analyzers"
            ""
            "module internal KindTable ="
            "    let syntaxTypes : (System.Type * SyntaxKind[])[] = [|"
            for t in syntaxTypes model do
                let cases = publicCases t
                $"""        typeof<I{t.Name}>, [| {kindArray "SyntaxKind" cases} |]"""

                if t.Cases.Length > 1 then
                    yield! singletonRows "SyntaxKind" [ for c in cases -> c.Interface, kindName c ]
            $"""        typeof<ISyntaxNode>, [| {syntaxTypes model |> List.collect publicCases |> kindArray "SyntaxKind"} |]"""
            "    |]"
            "    let typedTypes : (System.Type * ExprKind[])[] = [|"
            for t in
                otherTypedTypes model
                @ (types "Typed"
                   |> List.filter (fun t -> t.Name = "FSharpImplementationFileContents")) do
                $"""        typeof<I{t.Name}>, [| {kindArray "ExprKind" (publicCases t)} |]"""

                if t.Cases.Length > 1 then
                    yield! singletonRows "ExprKind" [ for c in publicCases t -> c.Interface, kindName c ]
            yield! singletonRows "ExprKind" [ for p in publicPatterns model -> p.Interface, p.Interface.Substring 1 ]
            let exprKinds =
                publicPatterns model
                |> List.map (fun p -> "ExprKind." + p.Interface.Substring 1)
                |> String.concat "; "

            $"        typeof<IFSharpExpr>, [| {exprKinds} |]"
            "        typeof<IFSharpSignatureFile>, [| ExprKind.FSharpSignatureFile |]"
            "        typeof<IFSharpSymbolUse>, [| ExprKind.FSharpSymbolUse |]"
            "        typeof<IFSharpDeclaredSymbol>, [| ExprKind.FSharpDeclaredSymbol |]"
            "        typeof<IFSharpDeclarationFile>, [| ExprKind.FSharpDeclarationFile |]"
            "        typeof<IFSharpFile>, [| ExprKind.FSharpImplementationFile; ExprKind.FSharpSignatureFile |]"

            let all =
                [
                    for t in otherTypedTypes model do
                        for c in publicCases t do
                            "ExprKind." + kindName c
                    "ExprKind.FSharpImplementationFileContents"
                    exprKinds
                    "ExprKind.FSharpImplementationFile"
                    "ExprKind.FSharpSignatureFile"
                    "ExprKind.FSharpSymbolUse"
                ]
                |> String.concat "; "

            $"        typeof<IExprNode>, [| {all} |]"
            "    |]"
            "    let declarationKinds = [| ExprKind.FSharpDeclarationFile; ExprKind.FSharpDeclaredSymbol |]"

            let syntaxCount =
                syntaxTypes model
                |> List.collect publicCases
                |> List.map _.Kind
                |> List.max
                |> (+) 1

            $"    let syntaxCount = {syntaxCount}"
            $"    let typedCount = {model.SpecialKinds |> Map.values |> Seq.max |> (+) 1}"
        ]

    emit "KindTable.Generated.fs" table
    List.ofSeq documents
