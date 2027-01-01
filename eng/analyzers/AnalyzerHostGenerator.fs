// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module internal AnalyzerHostGenerator

open System.Collections.Generic
open AnalyzerModel

type private Environment =
    {
        Frame: string option
        Owner: string
        Projection: string
        Slot: int
        Family: string
        IsUnit: string
        Single: bool
    }

let private pattern (t: NodeType) (c: Case) names =
    let name = if c.Name = t.Name then t.Name else t.Name + "." + c.Name

    name
    + (if List.isEmpty names then
           ""
       else
           "(" + String.concat ", " names + ")")

let private fieldNames c =
    rawFields c |> List.mapi (fun index _ -> "_field" + string index)

let private bindSlots slots names =
    names |> List.mapi (fun index name -> if Set.contains index slots then name else "_")

let private single = function Named _ -> true | _ -> false

let private valueConverter = function
    | "span" | "position" | "token" | "identifier" | "longIdentifier" | "access" | "xml" | "xmlText" as name -> name
    | name -> invalidOp $"Unmapped value conversion {name}"

let private rangeExpression (t: NodeType) (c: Case) names value fallback =
    if t.RangeProperty then
        None, value + ".Range"
    else
        let isSpan (field: Field) =
            match field.Shape with
            | Value("span", _) -> true
            | _ -> false

        rawFields c
        |> List.tryFind (fun field -> isSpan field && field.Name = "Range")
        |> Option.orElseWith (fun () -> rawFields c |> List.tryFind isSpan)
        |> Option.map (fun field -> Some field.Slot, List.item field.Slot names)
        |> Option.defaultValue (None, fallback)

let generate (model: Model) =
    let documents = ResizeArray<string * string>()

    let emit name lines =
        documents.Add("src/Compiler/Driver/" + name + ".Generated.fs", String.concat "\n" lines)

    let byName = model.Types |> List.map (fun t -> t.Name, t) |> Map.ofList
    let exprType = byName["FSharpExpr"]
    let fileType = byName["FSharpImplementationFileContents"]
    let nodeCount = model.Types |> List.filter isNodeType |> List.length
    let symbolUseTag, projectTag, fileTag = nodeCount, nodeCount + 1, nodeCount + 2
    let declaredSymbolTag = nodeCount + 3
    let declarationFileTag = nodeCount + 4
    let leaves =
        leafTypes model
        |> List.filter (fun t -> t.Name <> "FSharpAccessibilityRights" && t.Name <> "FSharpAssemblyContents")
    let leafNames = leaves |> List.map _.Name |> Set.ofList

    let nodes shape family =
        hasNodes model.OmittedTypes family shape

    let mutable serial = 0

    let fresh () =
        serial <- serial + 1
        "_item" + string serial

    let environment frame owner projection slot family shape =
        {
            Frame = frame
            Owner = owner
            Projection = projection
            Slot = slot
            Family = family
            IsUnit = "false"
            Single = single shape
        }

    let leaf name expression env =
        if not (leafNames.Contains name) then
            invalidOp $"Unmapped leaf adapter {name}; review the new FCS field."

        $"AnalyzerSymbolAdapters.{name}({env.Owner}, {env.Projection}, {expression})"

    let rec convert shape expression env =
        match shape with
        | Primitive _ -> expression
        | Value("constant", _) ->
            $"AnalyzerSymbolAdapters.Constant({env.Owner}, {env.Projection}, {expression}, {env.IsUnit})"
        | Value(form, _) -> $"({valueConverter form} ({expression}))"
        | Enumeration raw ->
            let t = byName[raw.Name]

            let cases =
                t.Cases
                |> List.map (fun c -> $"| {t.Raw}.{c.Name} -> FSharp.Analyzers.{t.Name}.{c.Name}")
                |> String.concat " "

            let fallback =
                if t.IsEnum then
                    " | _ -> invalidOp \"Unknown FCS enum _value.\""
                else
                    ""

            $"(match {expression} with {cases}{fallback})"
        | Named raw ->
            let t = byName[raw.Name]

            if isNodeType t then
                if raw.IsValueType then
                    invalidOp $"Owning node must be a reference type: {raw.FullName}."

                match env.Frame with
                | Some frame when env.Single && nodes shape env.Family ->
                    $"(owningChild<I{t.Name}> ({frame}) {t.TypeId} {env.Slot} 0 ({expression} :> obj))"
                | Some frame when nodes shape env.Family ->
                    $"(let child = {frame}.Child({t.TypeId}, {env.Slot}, occurrence, ({expression} :> obj)) in occurrence <- occurrence + 1; child.Node :?> I{t.Name})"
                | _ -> $"({env.Projection}.AdaptNode({t.TypeId}, ({expression} :> obj)) :?> I{t.Name})"
            else
                leaf t.Name expression env
        | UnavailableNamed name -> leaf name expression env
        | Collection("ref", item) -> convert item $"({expression}).Value" env
        | Collection(form, item) ->
            let collection =
                match form with
                | "option" -> "Option"
                | "list" -> "List"
                | "set" -> "Set"
                | _ -> "Seq"

            let suffix =
                if form = "array" || form = "sequence" then
                    " |> Seq.toList"
                else
                    ""

            let map =
                match item with
                | Value(form, _) when form <> "constant" -> valueConverter form
                | _ ->
                    let variable = fresh ()
                    $"(fun ({variable}: {fcsType item}) -> {convert item variable env})"

            $"({collection}.map {map} ({expression}){suffix})"
        | Tuple(isStruct, items) ->
            let names = items |> List.map (fun _ -> fresh ())
            let structure = if isStruct then "struct " else ""

            let converted =
                List.zip items names
                |> List.choose (fun (item, name) ->
                    if omitted model.OmittedTypes item then
                        None
                    else
                        Some(convert item name env))

            let result =
                match converted with
                | [] -> "()"
                | [ item ] -> item
                | items -> structure + "(" + String.concat ", " items + ")"

            $"""(let {structure}({String.concat ", " names}) = {expression} in {result})"""

    let rec collect shape expression slot indent family =
        if not (nodes shape family) then
            []
        else
            match shape with
            | Named t ->
                [
                    $"{indent}collector.Add({byName[t.Name].TypeId}, {slot}, occurrence, ({expression} :> obj))"
                    indent + "occurrence <- occurrence + 1"
                ]
            | Collection("ref", item) -> collect item $"({expression}).Value" slot indent family
            | Collection("option", item) ->
                let variable = fresh ()

                [
                    $"{indent}match {expression} with"
                    $"{indent}| Some {variable} ->"
                    yield! collect item variable slot (indent + "    ") family
                    $"{indent}| None -> ()"
                ]
            | Collection(_, item) ->
                let variable = fresh ()

                [
                    $"{indent}for {variable} in {expression} do"
                    yield! collect item variable slot (indent + "    ") family
                ]
            | Tuple(isStruct, items) ->
                let names = items |> List.map (fun _ -> fresh ())
                let structure = if isStruct then "struct " else ""

                [
                    $"""{indent}let {structure}({String.concat ", " names}) = {expression}"""
                    for item, name in List.zip items names do
                        yield! collect item name slot indent family
                ]
            | _ -> invalidOp $"Unmapped owning shape {shape}"

    let collectField shape expression slot indent family =
        if not (nodes shape family) then
            invalidOp $"Unmapped owning shape {shape} in {family}."

        match shape with
        | Named t ->
            [ $"{indent}collector.Add({byName[t.Name].TypeId}, {slot}, 0, ({expression} :> obj))" ]
        | Collection("list", Named t) -> [ $"{indent}collectList collector {byName[t.Name].TypeId} {slot} ({expression})" ]
        | Collection("option", Named t) -> [ $"{indent}collectOption collector {byName[t.Name].TypeId} {slot} ({expression})" ]
        | _ ->
            [
                yield indent + "let mutable occurrence = 0"
                yield! collect shape expression slot indent family
            ]

    let collectCase family header indent (fields: Field list) names =
        let body =
            [
                for field in fields do
                    let expression = List.item field.Slot names
                    if field.Alias = Some "bindingReturnType" then
                        $"{indent}if not (collector.IsReturnTypeAlias({expression} :> obj)) then"
                        yield! collectField field.Shape expression field.Slot (indent + "    ") family
                    else
                        yield! collectField field.Shape expression field.Slot indent family
            ]

        match header, body with
        | Some header, [] -> [ header + " ()" ]
        | Some header, _ -> header :: body
        | None, [] -> [ indent + "()" ]
        | None, _ -> body

    let collectTypes family types =
        [
            for t in types do
                $"    | {t.TypeId} ->"
                $"        let _value = unbox<{t.Raw}> raw"

                if t.IsUnion then
                    "        match _value with"

                for c in publicCases t do
                    let owning =
                        rawFields c
                        |> exposed
                        |> List.filter (fun f -> f.Ownership = "owning" || f.Ownership = "conditional")

                    if t.IsUnion then
                        let names = fieldNames c
                        let bindings = bindSlots (owning |> List.map _.Slot |> Set.ofList) names
                        yield! collectCase family (Some $"        | {pattern t c bindings} ->") "            " owning names
                    else
                        yield! collectCase family None "        " owning (rawFields c |> List.map (fun field -> "_value." + field.Source))

                if t.IsUnion && (t.Cases |> List.exists _.Hidden) then
                    "        | _ -> invalidOp \"Unnormalized syntax debug wrapper.\""
        ]

    let accessor (t: NodeType) (c: Case) (field: Field) frame owner projection value =
        if field.Source = "$needsParentheses" then
            let child, predicate =
                if t.Name = "SynExpr" then
                    "expr", "FSharp.Compiler.Syntax.SynExpr.shouldBeParenthesizedInContext frame.Projection.Source.Line path expr"
                else
                    "pat", "FSharp.Compiler.Syntax.SynPat.shouldBeParenthesizedInContext path pat"

            [
                $"            match {value} with"
                $"            | {t.Name}.Paren({child} = {child}) -> pathOf frame.Parent |> Option.forall (fun path -> {predicate})"
                "            | _ -> invalidOp \"Invalid parenthesis wrapper.\""
            ]
        else
            let names = fieldNames c
            let family = if t.Family = "Typed" then "Typed" else "Syntax"
            let env = environment frame owner projection field.Slot family field.Shape

            let source =
                if field.Source = "$displayName" then
                    value + ".Format FSharp.Compiler.Symbols.FSharpDisplayContext.Empty"
                elif t.IsRecord then
                    match field.Access with
                    | Some access -> value + "." + (List.item field.Slot (rawFields c)).Source + "." + access
                    | None -> value + "." + field.Source
                elif not t.IsUnion then
                    value + "." + field.Source
                else
                    List.item field.Slot names
                    + (field.Access
                       |> Option.map (fun access -> "." + access)
                       |> Option.defaultValue "")

            let mapped = convert field.Shape source env

            let result =
                match field.Guard with
                | None -> mapped
                | Some "" -> $"guarded (fun () -> {mapped})"
                | Some guard -> $"(if {value}.{guard} then Some({mapped}) else None)"

            let result =
                if field.FlattenGuard then
                    $"({result} |> Option.flatten)"
                else
                    result

            let lines =
              [
                if frame.IsSome && not env.Single && nodes field.Shape family then
                    "            let mutable occurrence = 0"
                if t.IsUnion then
                    let arm = $"| {pattern t c (bindSlots (Set.singleton field.Slot) names)} -> {result}"
                    let fallback = $"| _ -> invalidOp \"Invalid {c.Interface} wrapper.\""
                    let head = $"match {value} with"
                    let compact = if t.Cases.Length > 1 then $"{head} {arm} {fallback}" else $"{head} {arm}"
                    if compact.Length <= 148 then
                        "            " + compact
                    else
                        "            " + head
                        "            " + arm
                        if t.Cases.Length > 1 then "            " + fallback
                else
                    "            " + result
              ]

            match model.ConditionalMembers.TryFind(t.Name + "." + field.Source) with
            | None -> lines
            | Some fallback ->
                [ "#if " + model.ConditionalSymbol; yield! lines; "#else"; "            " + fallback; "#endif" ]

    let memberLines (header: string) (lines: string list) =
        match lines with
        | [ line ] when header.Length + line.Length <= 172 -> [ header + " " + line.TrimStart() ]
        | lines -> header :: lines

    let nodeAdapters baseType types =
        [
            for t in types do
                for c in publicCases t do
                    let fields = exposed c.Fields
                    $"type private {kindName c}Adapter(frame: Frame, _value: {t.Raw}) ="
                    $"    inherit {baseType}(frame)"
                    $"    interface {c.Interface}" + (if fields.IsEmpty then "" else " with")

                    for field in fields do
                        yield! memberLines $"        member _.{field.Name} =" (accessor t c field (Some "frame") "Some frame" "frame.Projection" "_value")

                    ""
        ]

    let syntax =
        [
            "module internal FSharp.Compiler.AnalyzerSyntaxAdapters"
            ""
            "open FSharp.Analyzers"
            "open FSharp.Compiler.AnalyzerTree"
            "open FSharp.Compiler.AnalyzerProjection"
            "open FSharp.Compiler.Syntax"
            "open FSharp.Compiler.Text"
            ""
            "let normalize typeId (raw: obj) ="
            $"""    if typeId = {byName["SynExpr"].TypeId} then"""
            "        let rec strip (_value: SynExpr) ="
            "            match _value with | SynExpr.DebugPoint(_, _, inner) -> strip inner | _ -> _value"
            "        strip (unbox raw) :> obj"
            "    else raw"
            ""
            yield! nodeAdapters "SyntaxAdapter" (syntaxTypes model)
            "let describe typeId (raw: obj) _fallback ="
            "    match typeId with"
            for t in syntaxTypes model do
                $"    | {t.TypeId} ->"
                $"        let _value = unbox<{t.Raw}> raw"

                if t.IsUnion then
                    "        match _value with"

                    for c in publicCases t do
                        let names = fieldNames c
                        let slot, sourceRange = rangeExpression t c names "_value" "_fallback"
                        let bindings = bindSlots (Set.ofList (Option.toList slot)) names
                        $"""        | {pattern t c bindings} -> struct ({c.Kind}, {sourceRange})"""

                    if t.Cases |> List.exists _.Hidden then
                        "        | _ -> invalidOp \"Unnormalized syntax debug wrapper.\""
                else
                    let c = t.Cases.Head
                    let names = rawFields c |> List.map (fun field -> "_value." + field.Source)
                    let _, sourceRange = rangeExpression t c names "_value" "_fallback"
                    $"        struct ({c.Kind}, {sourceRange})"
            "    | _ -> invalidOp \"Unmapped syntax type.\""
            ""
            "let collect typeId (raw: obj) (collector: ICollector) ="
            "    match typeId with"
            yield! collectTypes "Syntax" (syntaxTypes model)
            "    | _ -> invalidOp \"Unmapped syntax type.\""
            ""
            "let wrap (frame: Frame) : IAnalysisNode ="
            "    match frame.Kind with"
            for t in syntaxTypes model do
                for c in publicCases t do
                    $"    | {c.Kind} -> {kindName c}Adapter(frame, unbox<{t.Raw}> frame.Value) :> IAnalysisNode"
            "    | _ -> invalidOp \"Unmapped syntax kind.\""
        ]

    emit "AnalyzerSyntaxAdapters" syntax

    let symbolAdapters =
        let symbol = byName["FSharpSymbol"]
        let derived = leaves |> List.filter (fun t -> t.BaseType = "FSharpSymbol")
        let baseMembers = exposed symbol.Cases.Head.Fields
        let shadowed =
            derived |> List.collect (fun t -> publicCases t |> List.collect (fun c -> exposed c.Fields |> List.map _.Name)) |> Set.ofList

        let baseAccessor field =
            accessor symbol symbol.Cases.Head field None "_owner" "_projection" "(_value :> FSharpSymbol)"

        [
            "namespace FSharp.Compiler"
            ""
            "open System"
            "open FSharp.Analyzers"
            "open FSharp.Compiler.AnalyzerTree"
            "open FSharp.Compiler.AnalyzerProjection"
            "open FSharp.Compiler.Symbols"
            "open FSharp.Compiler.Syntax"
            "open FSharp.Compiler.SyntaxTrivia"
            "open FSharp.Compiler.Text"
            ""
            "type internal AnalyzerSymbolAdapters ="
            "    static member Constant(_owner, _projection, _value: objnull, isUnit) ="
            "        let kind, typeValue ="
            "            match _value with"
            "            | null -> (if isUnit then ConstantKind.Unit else ConstantKind.Null), None"
            for name, fieldType in constantTypes do
                $"            | :? {fieldType} -> ConstantKind.{name}, None"
            "            | :? FSharpType as ty -> ConstantKind.Type, Some(AnalyzerSymbolAdapters.FSharpType(_owner, _projection, ty))"
            "            | :? Array -> ConstantKind.Array, None"
            "            | _ -> invalidOp $\"Unsupported FCS constant payload: {_value.GetType().FullName}\""
            "        let arrayValue ="
            "            lazy (match _value with"
            "                  | :? Array as values -> Some [ for item in values -> AnalyzerSymbolAdapters.Constant(_owner, _projection, item, false) ]"
            "                  | _ -> None)"
            "        ConstantValue(kind, _value, typeValue, arrayValue)"
            ""
            for t in leaves do
                if model.ConditionalTypes.Contains t.Name then "#if " + model.ConditionalSymbol
                $"    static member {t.Name}(_owner: Frame option, _projection: IProjection, _value: {t.Raw}) : I{t.Name} ="

                if t.Name = symbol.Name then
                    "        match _value with"
                    for child in derived do
                        if model.ConditionalTypes.Contains child.Name then "#if " + model.ConditionalSymbol
                        $"        | :? {child.Raw} as _value -> {kindName child.Cases.Head}Adapter(_owner, _projection, _value) :> IFSharpSymbol"
                        if model.ConditionalTypes.Contains child.Name then "#endif"
                    "        | _ -> FSharpSymbolAdapter(_owner, _projection, _value) :> IFSharpSymbol"
                elif t.IsUnion then
                    "        match _value with"
                    for c in publicCases t do
                        $"""        | {pattern t c (rawFields c |> List.map (fun _ -> "_"))} -> {kindName c}Adapter(_owner, _projection, _value) :> I{t.Name}"""
                else
                    $"        {kindName t.Cases.Head}Adapter(_owner, _projection, _value) :> I{t.Name}"

                if model.ConditionalTypes.Contains t.Name then "#endif"
                ""
            "and private SymbolAdapter<'T when 'T :> FSharpSymbol>(_owner: Frame option, _projection: IProjection, _value: 'T) ="
            "    member _.Owner = _owner"
            "    member _.Projection = _projection"
            "    member _.Value = _value"
            "    override _.Equals other ="
            "        match other with | :? SymbolAdapter<'T> as other -> _value.IsEffectivelySameAs other.Value | _ -> false"
            "    override _.GetHashCode() = _value.GetEffectivelySameAsHash()"
            for field in baseMembers do
                if shadowed.Contains field.Name then
                    yield! memberLines $"    member _.Base{field.Name} =" (baseAccessor field)
            "    interface IFSharpSymbol with"
            for field in baseMembers do
                if shadowed.Contains field.Name then
                    $"        member this.{field.Name} = this.Base{field.Name}"
                else
                    yield! memberLines $"        member _.{field.Name} =" (baseAccessor field)
            ""
            "and private FSharpSymbolAdapter(_owner, _projection, _value) ="
            "    inherit SymbolAdapter<FSharpSymbol>(_owner, _projection, _value)"
            ""
            for t in leaves do
              if t.Name <> symbol.Name then
                if model.ConditionalTypes.Contains t.Name then "#if " + model.ConditionalSymbol
                for c in publicCases t do
                    let fields = exposed c.Fields
                    let derived = t.BaseType = symbol.Name
                    $"and private {kindName c}Adapter(_owner: Frame option, _projection: IProjection, _value: {t.Raw}) ="

                    if derived then
                        $"    inherit SymbolAdapter<{t.Raw}>(_owner, _projection, _value)"
                    elif t.Family = "Trivia" then
                        let fallback = "(_owner |> Option.map _.Range |> Option.defaultValue Range.range0)"

                        let m =
                            if t.IsUnion then
                                let names = fieldNames c
                                let slot, sourceRange = rangeExpression t c names "_value" fallback
                                let bindings = bindSlots (Set.ofList (Option.toList slot)) names

                                let fallbackCase =
                                    if t.Cases.Length > 1 then
                                        "| _ -> invalidOp \"Invalid trivia wrapper.\""
                                    else
                                        ""

                                $"(match _value with | {pattern t c bindings} -> {sourceRange} {fallbackCase})"
                            else
                                rangeExpression t c (rawFields c |> List.map (fun f -> "_value." + f.Source)) "_value" fallback
                                |> snd

                        $"    inherit ValueAdapter(_owner, _projection.Source, {m})"

                    if t.Name = "FSharpType" then
                        "    member private _.Value = _value"
                        "    override _.Equals other ="
                        "        match other with | :? FSharpTypeAdapter as other -> sameType _value other.Value | _ -> false"
                        "    override _.GetHashCode() = typeHash _value"
                        "    interface ITypeIdentity with"
                        "        member _.IsCoreLibraryDefinition = _value.IsCoreLibraryType"

                    if t.Family = "Trivia" && t.Cases.Length > 1 then
                        $"    interface I{t.Name} with"
                        $"        member _.Kind = TriviaKind.{kindName c}"

                    if derived then
                        let duplicates = baseMembers |> List.filter (fun baseMember -> fields |> List.exists (fun field -> field.Name = baseMember.Name))
                        if not duplicates.IsEmpty then
                            "    interface IFSharpSymbol with"
                            for field in duplicates do
                                $"        member this.{field.Name} = this.Base{field.Name}"

                    $"    interface {c.Interface}" + (if fields.IsEmpty then "" else " with")

                    for field in fields do
                        let self, owner, projection, value =
                            if derived then "this", "this.Owner", "this.Projection", "this.Value"
                            else "_", "_owner", "_projection", "_value"
                        yield! memberLines $"        member {self}.{field.Name} =" (accessor t c field None owner projection value)

                    if t.Name = "FSharpAssemblySignature" then
                        "        member _.FindEntityByPath path ="
                        "            _value.FindEntityByPath path |> Option.map (fun entity -> AnalyzerSymbolAdapters.FSharpEntity(_owner, _projection, entity))"

                    ""
                if model.ConditionalTypes.Contains t.Name then "#endif"
        ]

    emit "AnalyzerSymbolAdapters" symbolAdapters

    let patternNames (p: ExprPattern) =
        p.Fields |> List.mapi (fun index _ -> "_field" + string index)

    let expressionPattern (p: ExprPattern) names =
        p.Name
        + " "
        + (if List.length names = 1 then
               List.head names
           else
               "(" + String.concat ", " names + ")")

    let rawExpressionPattern (p: ExprPattern) names =
        let name, names =
            match p.Name with
            | "Call" -> p.Name, [ yield! List.insertAt 4 "_" names; "_" ]
            | "NewObject" -> p.Name, [ yield! names; "_" ]
            | "FastIntegerForLoop" -> "IntegerForLoop", names
            | name -> name, names

        expressionPattern { p with Name = "E." + name } names

    let fileFields = exposed fileType.Cases.Head.Fields

    let typedPrelude =
        [
            "module internal FSharp.Compiler.AnalyzerTypedAdapters"
            ""
            "open FSharp.Analyzers"
            "open FSharp.Compiler.AnalyzerTree"
            "open FSharp.Compiler.AnalyzerProjection"
            "open FSharp.Compiler.NameResolution"
            "open FSharp.Compiler.Symbols"
            "open FSharp.Compiler.Symbols.FSharpExprPatterns"
            "open FSharp.Compiler.Text"
            ""
            "let normalize typeId (raw: obj) ="
            $"    if typeId = {exprType.TypeId} then"
            "        let rec strip (_value: FSharpExpr) ="
            "            match _value.E with | E.DebugPoint(_, inner) -> strip inner | _ -> _value"
            "        strip (unbox raw) :> obj"
            "    else raw"
            ""
        ]

    let expressionAdapters =
        [
            "type private FSharpExprAdapter(frame: Frame, expression: FSharpExpr) ="
            "    inherit TypedAdapter(frame)"
            "    member _.Expression = expression"
            "    interface IFSharpExpr with"
            "        member this.Type = AnalyzerSymbolAdapters.FSharpType(Some this.Frame, this.Frame.Projection, expression.Type)"
            "        member _.IsConstructorInitializer = expression.IsConstructorInitializer"
            ""
            for p in publicPatterns model do
                let names = patternNames p

                let constructorFields =
                    p.Fields
                    |> List.mapi (fun index field -> $"_field{index}: {fcsType field.Shape}")
                    |> String.concat ", "

                $"type private {p.Interface.Substring 1}Adapter(frame: Frame, expression: FSharpExpr, {constructorFields}) ="
                "    inherit FSharpExprAdapter(frame, expression)"
                if p.Name = "Call" || p.Name = "NewObject" then
                    "    let mutable arguments: CallArgument list option = None"
                $"    interface {p.Interface} with"

                for field in exposed p.Fields do
                    let env =
                        { environment (Some "this.Frame") "Some this.Frame" "this.Frame.Projection" field.Slot "Typed" field.Shape with
                            IsUnit =
                                if p.Name = "Const" then
                                    "this.Expression.Type.IsUnitType"
                                else
                                    "false"
                        }

                    let result = convert field.Shape names[field.Slot] env
                    let self = if result.Contains "this." then "this" else "_"
                    yield! memberLines $"        member {self}.{field.Name} =" [
                        if not env.Single && nodes field.Shape "Typed" then
                            "            let mutable occurrence = 0"
                        $"            {result}"
                    ]

                if p.Name = "Call" || p.Name = "NewObject" then
                    "        member this.Arguments ="
                    "            lock this.Frame.Projection.Gate (fun () ->"
                    "                match arguments with"
                    "                | Some cached -> cached"
                    "                | None ->"
                    $"                    let node = this :> {p.Interface}"
                    "                    let args = node.Args"
                    let memberName, instanceCall =
                        if p.Name = "Call" then "node.Member", "node.Object.IsSome"
                        else "node.Constructor", "false"
                    $"                    let result = if args.IsEmpty then [] else AnalyzerArguments.create {memberName} args node.Syntax node.Span {instanceCall}"
                    "                    arguments <- Some result"
                    "                    result)"

                ""
        ]

    let fileAdapters =
        [
            "type private DeclarationFileAdapter(frame: Frame) ="
            "    inherit TypedAdapter(frame)"
            "    interface IFSharpDeclarationFile with"
            "        member _.FileName = frame.Projection.Source.FileName"
            ""
            "type private DeclaredSymbolAdapter(frame: Frame, value: AnalyzerDeclaredSymbols.Declaration) ="
            "    inherit TypedAdapter(frame)"
            "    interface IFSharpDeclaredSymbol with"
            "        member _.Symbol = AnalyzerSymbolAdapters.FSharpSymbol(Some frame, frame.Projection, value.Symbol)"
            ""
            "type private SymbolUseAdapter(parent: Frame, index: int, _value: SymbolUseData) ="
            "    override _.Equals other ="
            "        match other with"
            "        | :? SymbolUseAdapter as other -> index = other.Index && parent.SameOccurrence other.Parent"
            "        | _ -> false"
            $"    override _.GetHashCode() = ((parent.OccurrenceHash * 397) ^^^ {symbolUseTag}) * 397 ^^^ 99 * 31 ^^^ index"
            "    member private _.Index = index"
            "    member private _.Parent = parent"
            "    interface IAnalysisNode with"
            "        member _.Span = span _value.Range"
            "        member _.SourceText = parent.Projection.Source.Text _value.Range"
            "        member _.Parent = Some parent.Node"
            "        member _.Children = []"
            "    interface IExprNode with"
            "        member _.Kind = ExprKind.FSharpSymbolUse"
            "        member this.Syntax = parent.Projection.SyntaxFor(this :> IAnalysisNode)"
            "        member _.Parent = Some(parent.Node :?> IExprNode)"
            "        member _.Children = []"
            "    interface IFSharpSymbolUse with"
            "        member _.Symbol = AnalyzerSymbolAdapters.FSharpSymbol(Some parent, parent.Projection, _value.Symbol)"
            "        member _.Occurrence ="
            "            match _value.Occurrence with"
            for raw, name in occurrenceKinds do
                $"            | ItemOccurrence.{raw} -> SymbolUseKind.{name}"
            "            | _ -> SymbolUseKind.Other"
            for raw, name in occurrenceKinds do
                $"        member _.IsFrom{name} = _value.Occurrence = ItemOccurrence.{raw}"
            "        member _.IsFromNameOf = parent.Projection.IsFromNameOf(span _value.Range)"
            ""
            "let private symbolUses (frame: Frame) (data: FileViewData) ="
            "    data.SymbolUses.Value |> List.mapi (fun index value ->"
            "        SymbolUseAdapter(frame, index, value) :> IFSharpSymbolUse)"
            ""
            "type private ImplementationContentsAdapter(frame: Frame, contents: Lazy<FSharpImplementationFileContents>, declarations: Lazy<FSharpImplementationFileDeclaration list>, declarationOwner: Lazy<Frame>) ="
            "    inherit TypedAdapter(frame)"
            "    interface IFSharpImplementationFileContents with"
            for field in fileFields do
                $"        member _.{field.Name} ="
                if field.Name = "Declarations" then
                    "            let frame = declarationOwner.Value"
                    "            let mutable occurrence = 0"
                    let env = environment (Some "frame") "Some frame" "frame.Projection" field.Slot "Typed" field.Shape
                    $"""            {convert field.Shape "declarations.Value" env}"""
                else
                    "            let _value = contents.Value"
                    yield! accessor fileType fileType.Cases.Head field (Some "frame") "Some frame" "frame.Projection" "_value"
            ""
            "type private ImplementationFileAdapter(frame: Frame, data: FileViewData) ="
            $"    inherit ImplementationContentsAdapter(frame, lazy data.File.Contents.Value.Value, data.Declarations, lazy (frame.Child({fileType.TypeId}, 0, 0, data)))"
            "    interface IFSharpFile with"
            "        member _.Syntax = data.Syntax.Value"
            "        member _.Signature = AnalyzerSymbolAdapters.FSharpAssemblySignature(Some frame, frame.Projection, data.File.Signature.Value)"
            "        member _.OpenDeclarations = data.File.OpenDeclarations.Value |> List.map (fun item -> AnalyzerSymbolAdapters.FSharpOpenDeclaration(Some frame, frame.Projection, item))"
            "        member _.SymbolUses = symbolUses frame data"
            ""
            "type private SignatureFileAdapter(frame: Frame, data: FileViewData) ="
            "    inherit TypedAdapter(frame)"
            "    interface IFSharpFile with"
            "        member _.Syntax = data.Syntax.Value"
            "        member _.Signature = AnalyzerSymbolAdapters.FSharpAssemblySignature(Some frame, frame.Projection, data.File.Signature.Value)"
            "        member _.OpenDeclarations = data.File.OpenDeclarations.Value |> List.map (fun item -> AnalyzerSymbolAdapters.FSharpOpenDeclaration(Some frame, frame.Projection, item))"
            "        member _.SymbolUses = symbolUses frame data"
            "    interface IFSharpSignatureFile"
            ""
            "type private ProjectSignatureAdapter(frame: Frame, _value: ProjectSignatureData) ="
            "    inherit TypedAdapter(frame)"
            "    interface IFSharpProjectSignature with"
            "        member _.Assembly = AnalyzerSymbolAdapters.FSharpAssemblySignature(Some frame, frame.Projection, _value.Assembly.Value)"
            "        member _.SourceFiles = _value.SourceFiles"
            "        member _.ReferencedAssemblies = _value.ReferencedAssemblies.Value |> List.map (fun item -> AnalyzerSymbolAdapters.FSharpAssembly(Some frame, frame.Projection, item))"
            ""
            "type private ProjectAdapter(frame: Frame, _value: ProjectData) ="
            "    inherit ProjectSignatureAdapter(frame, _value.Signature)"
            "    override _.Children = _value.Files.Value |> List.map (fun file -> file :> IExprNode)"
            "    interface IFSharpProject with"
            "        member _.Files = _value.Files.Value"
            "        member _.OutputKind = _value.OutputKind"
            "        member _.EntryPoint = _value.EntryPoint.Value"
            "        member _.GetTypeByMetadataName metadataName = _value.GetTypeByMetadataName metadataName"
            ""
        ]

    let typedDescriptions =
        [
            "let describe typeId (raw: obj) _fallback ="
            "    match typeId with"
            $"    | {exprType.TypeId} ->"
            "        let _value = unbox<FSharpExpr> raw"
            "        let m = _value.Range"
            "        match _value.E with"
            for p in publicPatterns model do
                $"""        | {rawExpressionPattern p (p.Fields |> List.map (fun _ -> "_"))} -> struct ({p.Kind}, m)"""
            "        | E.WitnessArg _ -> struct (0, m)"
            "        | _ -> invalidOp \"Unmapped checked expression.\""
            for t in otherTypedTypes model do
                $"    | {t.TypeId} ->"
                $"        let value = unbox<{t.Raw}> raw"

                if t.IsUnion then
                    "        match value with"

                    for c in publicCases t do
                        let names = fieldNames c

                        let m =
                            if c.Name = "Entity" || c.Name = "MemberOrFunctionOrValue" then
                                names.Head + ".DeclarationLocation"
                            else
                                names.Head + ".Range"

                        $"        | {pattern t c names} -> struct ({c.Kind}, {m})"
                else
                    $"        struct ({t.Cases.Head.Kind}, value.Body.Range)"
            $"    | {fileType.TypeId} ->"
            "        match raw with"
            $"        | :? FileViewData -> struct ({fileType.Cases.Head.Kind}, _fallback)"
            $"        | :? FSharpImplementationFileContents -> struct ({fileType.Cases.Head.Kind}, _fallback)"
            "        | _ -> invalidOp \"Invalid checked file.\""
            $"""    | {fileTag} -> struct ((if (unbox<FileViewData> raw).File.IsSignature then {model.SpecialKinds["SignatureFile"]} else {model.SpecialKinds["ImplementationFile"]}), _fallback)"""
            $"""    | {symbolUseTag} -> struct ({model.SpecialKinds["SymbolUse"]}, (unbox<SymbolUseData> raw).Range)"""
            $"""    | {declaredSymbolTag} -> struct ({model.SpecialKinds["DeclaredSymbol"]}, (unbox<AnalyzerDeclaredSymbols.Declaration> raw).Range)"""
            $"""    | {declarationFileTag} -> struct ({model.SpecialKinds["DeclarationFile"]}, _fallback)"""
            $"""    | {projectTag} -> struct ({model.SpecialKinds["Project"]}, Range.rangeCmdArgs)"""
            "    | _ -> invalidOp \"Unmapped typed type.\""
            ""
        ]

    let typedCollections =
        [
            "let collect typeId (raw: obj) (collector: ICollector) ="
            "    match typeId with"
            $"    | {exprType.TypeId} ->"
            "        match (unbox<FSharpExpr> raw).E with"
            for p in publicPatterns model do
                let names = patternNames p
                let owning = exposed p.Fields |> List.filter (fun f -> f.Ownership = "owning")
                let bindings = bindSlots (owning |> List.map _.Slot |> Set.ofList) names
                yield! collectCase "Typed" (Some $"        | {rawExpressionPattern p bindings} ->") "            " owning names
            "        | E.WitnessArg _ -> ()"
            "        | _ -> invalidOp \"Unmapped checked expression.\""
            yield! collectTypes "Typed" (otherTypedTypes model)
            $"    | {fileType.TypeId} ->"
            $"""        if collector.WantsType {byName["FSharpImplementationFileDeclaration"].TypeId} then"""
            "            let declarations ="
            "                match raw with"
            "                | :? FileViewData as data -> data.Declarations.Value"
            "                | :? FSharpImplementationFileContents as contents -> AnalyzerDeclarations.normalize contents.Declarations"
            "                | _ -> invalidOp \"Invalid checked file.\""
            let declarations = fileFields |> List.find (fun f -> f.Name = "Declarations")
            yield! collectField declarations.Shape "declarations" declarations.Slot "            " "Typed"
            $"    | {fileTag} ->"
            "        let data = unbox<FileViewData> raw"
            $"        if not data.File.IsSignature && collector.WantsType {fileType.TypeId} then"
            $"            collector.Add({fileType.TypeId}, 0, 0, data)"
            $"        if collector.WantsType {symbolUseTag} then"
            $"            collectList collector {symbolUseTag} 99 data.SymbolUses.Value"
            $"    | {declarationFileTag} ->"
            $"        if collector.WantsType {declaredSymbolTag} then"
            $"            collectList collector {declaredSymbolTag} 0 ((unbox<DeclarationViewData> raw).Symbols collector.CancellationToken)"
            $"    | {declaredSymbolTag} ->"
            $"        collectList collector {declaredSymbolTag} 0 (unbox<AnalyzerDeclaredSymbols.Declaration> raw).Children"
            $"    | {symbolUseTag} | {projectTag} -> ()"
            "    | _ -> invalidOp \"Unmapped typed type.\""
            ""
        ]

    let typedWrappers =
        [
            "let wrap (frame: Frame) : IAnalysisNode ="
            "    match frame.TypeId with"
            $"    | {exprType.TypeId} ->"
            "        let value = unbox<FSharpExpr> frame.Value"
            "        match value with"
            for p in publicPatterns model do
                let names = patternNames p
                $"""        | {expressionPattern p names} -> {p.Interface.Substring 1}Adapter(frame, value, {String.concat ", " names}) :> IAnalysisNode"""
            "        | _ -> invalidOp \"Unmapped checked expression.\""
            for t in otherTypedTypes model do
                $"    | {t.TypeId} ->"
                $"        let value = unbox<{t.Raw}> frame.Value"

                if t.IsUnion then
                    "        match value with"

                    for c in publicCases t do
                        $"""        | {pattern t c (rawFields c |> List.map (fun _ -> "_"))} -> {kindName c}Adapter(frame, value) :> IAnalysisNode"""
                else
                    $"        {kindName t.Cases.Head}Adapter(frame, value) :> IAnalysisNode"
            $"    | {fileType.TypeId} ->"
            "        match frame.Value with"
            "        | :? FileViewData as data ->"
            "            ImplementationContentsAdapter(frame, lazy data.File.Contents.Value.Value, data.Declarations, lazy frame) :> IAnalysisNode"
            "        | :? FSharpImplementationFileContents as value -> ImplementationContentsAdapter(frame, lazy value, lazy (AnalyzerDeclarations.normalize value.Declarations), lazy frame) :> IAnalysisNode"
            "        | _ -> invalidOp \"Invalid checked file.\""
            $"    | {fileTag} ->"
            "        let data = unbox<FileViewData> frame.Value"
            "        if data.File.IsSignature then SignatureFileAdapter(frame, data) :> IAnalysisNode"
            "        else ImplementationFileAdapter(frame, data) :> IAnalysisNode"
            $"    | {symbolUseTag} -> SymbolUseAdapter(frame.Parent.Value, frame.Index, unbox<SymbolUseData> frame.Value) :> IAnalysisNode"
            $"    | {declaredSymbolTag} -> DeclaredSymbolAdapter(frame, unbox<AnalyzerDeclaredSymbols.Declaration> frame.Value) :> IAnalysisNode"
            $"    | {declarationFileTag} -> DeclarationFileAdapter(frame) :> IAnalysisNode"
            $"    | {projectTag} ->"
            "        match frame.Value with"
            "        | :? ProjectSignatureData as data -> ProjectSignatureAdapter(frame, data) :> IAnalysisNode"
            "        | :? ProjectData as data -> ProjectAdapter(frame, data) :> IAnalysisNode"
            "        | _ -> invalidOp \"Invalid project view.\""
            "    | _ -> invalidOp \"Unmapped typed type.\""
        ]

    emit
        "AnalyzerTypedAdapters"
        (List.concat
            [
                typedPrelude
                expressionAdapters
                nodeAdapters "TypedAdapter" (otherTypedTypes model)
                fileAdapters
                typedDescriptions
                typedCollections
                typedWrappers
            ])

    let rec referenced family shape =
        match shape with
        | Named t when nodes shape family -> [ byName[t.Name].TypeId ]
        | Collection(_, item) -> referenced family item
        | Tuple(_, items) -> items |> List.collect (referenced family)
        | _ -> []

    let reachable family =
        let own = Dictionary<int, int list>()
        let edges = Dictionary<int, int list>()

        for t in model.Types do
            if isNodeType t then
                own[t.TypeId] <-
                    if t.Family <> family then
                        []
                    elif t.Name = "FSharpExpr" then
                        publicPatterns model |> List.map _.Kind
                    else
                        publicCases t |> List.map _.Kind |> List.filter ((<) 0)

                let fields =
                    if t.Name = "FSharpExpr" then
                        publicPatterns model |> List.collect _.Fields
                    else
                        publicCases t |> List.collect _.Fields

                edges[t.TypeId] <-
                    exposed fields
                    |> List.filter (fun f -> f.Ownership = "owning" || f.Ownership = "conditional")
                    |> List.collect (fun f -> referenced family f.Shape)

        if family = "Typed" then
            own[fileTag] <- [ model.SpecialKinds["SignatureFile"]; model.SpecialKinds["ImplementationFile"] ]
            edges[fileTag] <- [ fileType.TypeId; symbolUseTag ]
            own[symbolUseTag] <- [ model.SpecialKinds["SymbolUse"] ]
            edges[symbolUseTag] <- []
            own[projectTag] <- [ model.SpecialKinds["Project"] ]
            edges[projectTag] <- []
            own[declaredSymbolTag] <- [ model.SpecialKinds["DeclaredSymbol"] ]
            edges[declaredSymbolTag] <- [ declaredSymbolTag ]
            own[declarationFileTag] <- [ model.SpecialKinds["DeclarationFile"] ]
            edges[declarationFileTag] <- [ declaredSymbolTag ]

        [
            for id in 0..declarationFileTag do
                let kinds = HashSet<int>()
                let seen = HashSet<int>()

                let rec visit id =
                    if seen.Add id then
                        match own.TryGetValue id with
                        | true, values ->
                            for value in values do
                                kinds.Add value |> ignore
                        | _ -> ()

                        match edges.TryGetValue id with
                        | true, values ->
                            for value in values do
                                visit value
                        | _ -> ()

                visit id
                kinds |> Seq.sort |> Seq.toList
        ]

    let branches family =
        let ownsChildren fields =
            exposed fields
            |> List.exists (fun field ->
                (field.Ownership = "owning" || field.Ownership = "conditional") && nodes field.Shape family)

        let kinds =
            [ for t in model.Types do
                  if not t.Hidden && t.Family = family then
                      if t.Name = "FSharpExpr" then
                          for p in publicPatterns model do
                              yield p.Kind, ownsChildren p.Fields
                      else
                          for c in publicCases t do
                              if c.Kind > 0 then yield c.Kind, ownsChildren c.Fields
              if family = "Typed" then
                  yield model.SpecialKinds["SignatureFile"], true
                  yield model.SpecialKinds["ImplementationFile"], true
                  yield model.SpecialKinds["SymbolUse"], false
                  yield model.SpecialKinds["Project"], false
                  yield model.SpecialKinds["DeclaredSymbol"], true
                  yield model.SpecialKinds["DeclarationFile"], true ]
        let flags = Array.zeroCreate (1 + (kinds |> List.map fst |> List.max))
        for kind, hasChildren in kinds do
            flags[kind] <- hasChildren
        flags |> Array.map (fun value -> if value then "true" else "false") |> String.concat "; "

    let projection =
        [
            "module internal FSharp.Compiler.AnalyzerGeneratedProjection"
            ""
            "open FSharp.Analyzers"
            "open FSharp.Compiler.AnalyzerTree"
            "open FSharp.Compiler.AnalyzerProjection"
            "open FSharp.Compiler.Text"
            ""
            for name, family in [ "syntaxKinds", "Syntax"; "typedKinds", "Typed" ] do
                let rows = reachable family
                let distinct = rows |> List.distinct |> List.mapi (fun index values -> values, $"r{index}")
                let names = Map.ofList distinct
                $"let private {name} ="
                for values, binding in distinct do
                    $"""    let {binding} = [| {values |> List.map string |> String.concat "; "} |]"""
                "    [|"
                for group in List.chunkBySize 16 rows do
                    $"""        {group |> List.map (fun values -> names[values]) |> String.concat "; "}"""
                "    |]"
            $"""let private syntaxBranches = [| {branches "Syntax"} |]"""
            $"""let private typedBranches = [| {branches "Typed"} |]"""
            ""
            "type Projection(source: Source, syntax: bool, ?syntaxRoot: System.Lazy<ISyntaxNode>, ?nameOfOperators: System.Lazy<range list>) ="
            "    let gate = obj ()"
            "    let syntaxLinks = lazy (syntaxRoot |> Option.map (fun root -> AnalyzerSyntaxLinks.Index(root.Value)))"
            "    let nameOfOperands ="
            "        lazy"
            "            (match nameOfOperators with"
            "             | Some operators when not operators.Value.IsEmpty ->"
            "                 syntaxLinks.Value |> Option.map (fun links -> links.NameOfOperands(List.map span operators.Value)) |> Option.defaultValue []"
            "             | _ -> [])"
            "    interface IProjection with"
            "        member _.Source = source"
            "        member _.Gate = gate"
            "        member _.IsSyntax = syntax"
            $"        member _.ExpressionTypeId = {exprType.TypeId}"
            "        member _.ReachableKinds = if syntax then syntaxKinds else typedKinds"
            "        member _.Branches = if syntax then syntaxBranches else typedBranches"
            "        member _.IsFromNameOf location = nameOfOperands.Value |> List.exists (fun operand -> AnalyzerSyntaxLinks.contains operand location)"
            "        member _.SyntaxFor node ="
            "            match node with"
            "            | :? IFSharpFile as file -> Some file.Syntax"
            "            | :? IFSharpImplementationFileContents -> syntaxRoot |> Option.map _.Value"
            "            | _ ->"
            "                let kind ="
            "                    match node with"
            "                    | :? IFSharpExpr -> AnalyzerSyntaxLinks.Expression"
            "                    | :? IFSharpImplementationFileDeclarationMemberOrFunctionOrValue -> AnalyzerSyntaxLinks.Binding"
            "                    | :? IFSharpImplementationFileDeclarationEntity -> AnalyzerSyntaxLinks.Entity"
            "                    | _ -> AnalyzerSyntaxLinks.Other"
            "                syntaxLinks.Value |> Option.bind (fun links -> links.Find(node.Span, kind))"
            "        member _.Normalize(typeId, value) ="
            "            if syntax then AnalyzerSyntaxAdapters.normalize typeId value else AnalyzerTypedAdapters.normalize typeId value"
            "        member _.Describe(typeId, value, fallback) ="
            "            if syntax then AnalyzerSyntaxAdapters.describe typeId value fallback else AnalyzerTypedAdapters.describe typeId value fallback"
            "        member _.Collect(typeId, value, collector) ="
            "            if syntax then AnalyzerSyntaxAdapters.collect typeId value collector else AnalyzerTypedAdapters.collect typeId value collector"
            "        member _.Wrap frame ="
            "            if syntax then AnalyzerSyntaxAdapters.wrap frame else AnalyzerTypedAdapters.wrap frame"
            "        member this.AdaptNode(typeId, _value) ="
            $"            let rawSyntax = typeId < {(syntaxTypes model).Length}"
            "            let projection = if rawSyntax = syntax then this else Projection(source, rawSyntax)"
            "            Frame(projection, typeId, _value, None, 0, 0, Range.range0).Node"
            ""
            "let syntaxView (input: FSharp.Compiler.Syntax.ParsedInput) source ="
            $"""    View<ISyntaxNode>(Frame(Projection(source, true), {byName["ParsedInput"].TypeId}, input, None, 0, 0, Range.range0))"""
            ""
            "let fileView (file: FileData) source syntax ="
            "    let data = FileViewData(file, syntax)"
            "    let projection = Projection(source, false, syntaxRoot = syntax, nameOfOperators = file.NameOfOperators)"
            $"    View<IExprNode>(Frame(projection, {fileTag}, data, None, 0, 0, Range.rangeN source.FileName 1))"
            ""
            "let declarationView (data: DeclarationData) source syntax ="
            "    let projection = Projection(source, false, syntaxRoot = syntax)"
            $"    View<IExprNode>(Frame(projection, {declarationFileTag}, DeclarationViewData(data), None, 0, 0, Range.rangeN source.FileName 1))"
            ""
            "let signatureView (data: ProjectSignatureData) ="
            $"    Frame(Projection(emptySource, false), {projectTag}, data, None, 0, 0, Range.rangeCmdArgs).Node :?> IFSharpProjectSignature"
            ""
            "let projectView (data: ProjectData) ="
            $"    Frame(Projection(emptySource, false), {projectTag}, data, None, 0, 0, Range.rangeCmdArgs).Node :?> IFSharpProject"
        ]

    emit "AnalyzerGeneratedProjection" projection
    List.ofSeq documents
