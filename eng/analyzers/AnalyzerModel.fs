// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.
module internal AnalyzerModel

open System
open System.Collections.Generic
open System.IO
open System.Reflection
open System.Text.Json.Nodes
open Microsoft.FSharp.Reflection

type Shape =
    | Primitive of string
    | Value of string * Type
    | Named of Type
    | UnavailableNamed of string
    | Enumeration of Type
    | Collection of string * Shape
    | Tuple of isStruct: bool * Shape list

type Field =
    {
        Source: string
        Slot: int
        Access: string option
        Shape: Shape
        Name: string
        Type: string
        Ownership: string
        Guard: string option
        FlattenGuard: bool
        Exclusion: string
        Alias: string option
    }

type Case =
    {
        Name: string
        Interface: string
        Kind: int
        Fields: Field list
        Hidden: bool
    }

type NodeType =
    {
        Name: string
        Raw: string
        TypeId: int
        Family: string
        Cases: Case list
        BaseType: string
        RangeProperty: bool
        IsUnion: bool
        IsRecord: bool
        IsEnum: bool
        Hidden: bool
    }

type ExprPattern = Case

type Model =
    {
        Types: NodeType list
        Patterns: ExprPattern list
        SpecialKinds: Map<string, int>
        OmittedTypes: Set<string>
        ConditionalSymbol: string
        ConditionalTypes: Set<string>
        ConditionalMembers: Map<string, string>
    }

let stringValue (node: JsonNode) (name: string) =
    match node[name] with
    | null -> ""
    | value -> value.GetValue<string>()

let boolValue (node: JsonNode) (name: string) =
    match node[name] with
    | null -> false
    | value -> value.GetValue<bool>()

let intValue (node: JsonNode) (name: string) =
    match node[name] with
    | null -> 0
    | value -> value.GetValue<int>()

let values (node: JsonNode) (name: string) =
    match node[name] with
    | null -> []
    | value -> value.AsArray() |> Seq.toList

let occurrenceKinds =
    [
        "Binding", "Definition"
        "Pattern", "Pattern"
        "UseInType", "Type"
        "UseInAttribute", "Attribute"
        "Implemented", "DispatchSlotImplementation"
        "Open", "OpenStatement"
        "Use", "Use"
    ]

let constantTypes =
    [
        "Boolean", "bool"
        "Byte", "byte"
        "SByte", "sbyte"
        "Int16", "int16"
        "UInt16", "uint16"
        "Int32", "int"
        "UInt32", "uint32"
        "Int64", "int64"
        "UInt64", "uint64"
        "NativeInt", "nativeint"
        "UNativeInt", "unativeint"
        "Single", "float32"
        "Double", "float"
        "Decimal", "decimal"
        "Char", "char"
        "String", "string"
    ]

let typedNames =
    set
        [
            "FSharpExpr"
            "FSharpImplementationFileDeclaration"
            "FSharpImplementationFileContents"
            "FSharpObjectExprOverride"
            "FSharpAssemblyContents"
        ]

let private valueTypes =
    Map
        [
            "span", "SourceSpan"
            "position", "SourcePosition"
            "token", "SyntaxToken"
            "identifier", "SyntaxToken"
            "longIdentifier", "SyntaxLongIdentifier"
            "access", "SyntaxAccess"
            "xml", "XmlDocumentation"
            "xmlText", "XmlDocumentation"
            "constant", "ConstantValue"
        ]

let family (t: Type) =
    if typedNames.Contains t.Name then
        "Typed"
    elif t.Namespace = "FSharp.Compiler.SyntaxTrivia" then
        "Trivia"
    elif t.Namespace = "FSharp.Compiler.Symbols" then
        "Symbols"
    else
        "Syntax"

let rec omitted (names: Set<string>) shape =
    match shape with
    | Named t
    | Enumeration t -> names.Contains t.Name
    | UnavailableNamed name -> names.Contains name
    | Collection(_, item) -> omitted names item
    | Tuple(_, items) -> List.forall (omitted names) items
    | _ -> false

let visibleItems names items =
    items |> List.filter (omitted names >> not)

let rec targetType names shape =
    match shape with
    | Primitive name -> name
    | Value(form, _) -> valueTypes[form]
    | Named t -> "I" + t.Name
    | UnavailableNamed name -> "I" + name
    | Enumeration t -> t.Name
    | Collection("ref", item) -> targetType names item
    | Collection("option", item) -> $"({targetType names item}) option"
    | Collection("set", item) -> $"Set<{targetType names item}>"
    | Collection(_, item) -> $"({targetType names item}) list"
    | Tuple(isStruct, items) ->
        match visibleItems names items |> List.map (targetType names) with
        | [] -> "unit"
        | [ item ] -> item
        | items -> (if isStruct then "struct " else "") + "(" + String.concat " * " items + ")"

let rec fcsType shape =
    match shape with
    | Primitive name -> name
    | Value("constant", _) -> "objnull"
    | Value(_, t)
    | Named t
    | Enumeration t -> t.FullName
    | UnavailableNamed name -> "FSharp.Compiler.Symbols." + name
    | Collection("sequence", item) -> $"System.Collections.Generic.IList<{fcsType item}>"
    | Collection("set", item) -> $"Set<{fcsType item}>"
    | Collection(form, item) -> $"({fcsType item}) " + (if form = "array" then "[]" else form)
    | Tuple(isStruct, items) ->
        (if isStruct then "struct " else "")
        + "("
        + (items |> List.map fcsType |> String.concat " * ")
        + ")"

let rec hasNodes omittedTypes expected shape =
    match shape with
    | Named t when not (omittedTypes |> Set.contains t.Name) ->
        let actual = family t

        (actual = "Syntax" || actual = "Typed" && t.Name <> "FSharpAssemblyContents")
        && (expected = "" || actual = expected)
    | Collection(_, item) -> hasNodes omittedTypes expected item
    | Tuple(_, items) -> items |> List.exists (hasNodes omittedTypes expected)
    | _ -> false

let exposed (fields: Field list) =
    fields |> List.filter (fun field -> field.Exclusion = "")

let rawFields (case: Case) =
    case.Fields
    |> List.filter (fun field -> not (field.Source.StartsWith("$", StringComparison.Ordinal)))

let kindName (case: Case) = case.Interface.Substring 1

let syntaxTypes model =
    model.Types |> List.filter (fun t -> t.Family = "Syntax" && not t.Hidden)

let publicPatterns model =
    model.Patterns |> List.filter (fun p -> not p.Hidden)

let publicCases (t: NodeType) =
    t.Cases |> List.filter (fun c -> not c.Hidden)

let leafTypes model =
    model.Types
    |> List.filter (fun t ->
        not t.Hidden
        && (t.Family = "Trivia" || t.Family = "Symbols" || t.Name = "FSharpAssemblyContents"))

let isNodeType (t: NodeType) =
    not t.Hidden && (t.Family = "Syntax" || t.Family = "Typed" && t.Name <> "FSharpAssemblyContents")

let otherTypedTypes model =
    model.Types
    |> List.filter (fun t ->
        not t.Hidden
        && t.Family = "Typed"
        && not (List.contains t.Name [ "FSharpExpr"; "FSharpAssemblyContents"; "FSharpImplementationFileContents" ]))

let load (policyPath: string) (assembly: Assembly) =
    let policy = JsonNode.Parse(File.ReadAllText policyPath)
    let conditional = policy["conditionalApi"]
    let conditionalTypes = values conditional "types"
    let conditionalMembers = values conditional "members"
    let conditionalNames = conditionalTypes |> List.map (fun entry -> stringValue entry "name") |> Set.ofList

    let omissions =
        [ for entry in values policy "omittedTypes" do
              for name in values entry "names" do
                  yield name.GetValue<string>(), stringValue entry "reason" ]

    let omittedTypes = omissions |> List.map fst |> Set.ofList

    let hiddenCases =
        values policy "hiddenCases"
        |> List.map (fun entry -> stringValue entry "name")
        |> Set.ofList

    let overrides =
        values policy "fields"
        |> List.map (fun entry -> stringValue entry "key", entry)
        |> Map.ofList

    let flags = BindingFlags.Public ||| BindingFlags.Instance
    let isUnion t = FSharpType.IsUnion(t, true)
    let isRecord t = FSharpType.IsRecord(t, true)

    let small (t: Type) =
        t.IsEnum
        || isUnion t
           && (FSharpType.GetUnionCases(t, true)
               |> Array.forall (fun c -> c.GetFields().Length = 0))

    let primitive =
        dict
            [
                typeof<bool>, "bool"
                typeof<byte>, "byte"
                typeof<sbyte>, "sbyte"
                typeof<int16>, "int16"
                typeof<uint16>, "uint16"
                typeof<int>, "int"
                typeof<uint32>, "uint32"
                typeof<int64>, "int64"
                typeof<uint64>, "uint64"
                typeof<nativeint>, "nativeint"
                typeof<unativeint>, "unativeint"
                typeof<float32>, "float32"
                typeof<float>, "float"
                typeof<decimal>, "decimal"
                typeof<char>, "char"
                typeof<string>, "string"
                typeof<unit>, "unit"
            ]

    let special =
        dict
            [
                "FSharp.Compiler.Text.Range", "span"
                "FSharp.Compiler.Text.Position", "position"
                "FSharp.Compiler.Syntax.Ident", "token"
                "FSharp.Compiler.Syntax.SynIdent", "identifier"
                "FSharp.Compiler.Syntax.SynLongIdent", "longIdentifier"
                "FSharp.Compiler.Syntax.SynAccess", "access"
                "FSharp.Compiler.Xml.PreXmlDoc", "xml"
                "FSharp.Compiler.Xml.XmlDoc", "xmlText"
                "System.Object", "constant"
            ]

    let seen = HashSet<Type>()

    let properties (t: Type) =
        t.GetProperties flags
        |> Array.filter (fun p -> p.GetIndexParameters().Length = 0 && p.DeclaringType = t)

    let cases (t: Type) =
        if t.IsEnum then
            Enum.GetNames t |> Array.map (fun name -> name, [||])
        elif isUnion t then
            FSharpType.GetUnionCases(t, true) |> Array.map (fun c -> c.Name, c.GetFields())
        elif isRecord t then
            [| "", FSharpType.GetRecordFields(t, true) |]
        else
            [| "", properties t |]

    let rec describe (t: Type) =
        match primitive.TryGetValue t, special.TryGetValue t.FullName with
        | (true, name), _ -> Primitive name
        | _, (true, form) -> Value(form, t)
        | _ when t.IsArray -> Collection("array", describe (t.GetElementType()))
        | _ when FSharpType.IsTuple t -> Tuple(t.IsValueType, FSharpType.GetTupleElements t |> Array.map describe |> Array.toList)
        | _ when t.IsGenericType ->
            let definition = t.GetGenericTypeDefinition()

            let form =
                if definition = typedefof<option<_>> then
                    "option"
                elif definition = typedefof<list<_>> then
                    "list"
                elif
                    definition = typedefof<IList<_>>
                    || definition = typedefof<IReadOnlyList<_>>
                    || definition = typedefof<IEnumerable<_>>
                then
                    "sequence"
                elif definition = typedefof<Set<_>> then
                    "set"
                elif definition = typedefof<ref<_>> then
                    "ref"
                else
                    invalidOp $"Unmapped generic FCS shape: {t}"

            Collection(form, describe t.GenericTypeArguments[0])
        | _ ->
            discover t
            if small t then Enumeration t else Named t

    and discover (t: Type) =
        if seen.Add t then
            if
                not (
                    List.contains
                        t.Namespace
                        [
                            "FSharp.Compiler.Syntax"
                            "FSharp.Compiler.SyntaxTrivia"
                            "FSharp.Compiler.Symbols"
                        ]
                )
            then
                invalidOp $"Unmapped reachable FCS shape: {t}"

            for _, fields in cases t do
                for field in fields do
                    describe field.PropertyType |> ignore

    discover (assembly.GetType("FSharp.Compiler.Syntax.ParsedInput", true))

    for t in assembly.GetExportedTypes() do
        if
            t.Namespace = "FSharp.Compiler.Symbols"
            && not t.IsNested
            && not (t.IsAbstract && t.IsSealed)
            && t.Name <> "FSharpDisplayContext"
        then
            discover t

    let reflectedPatterns =
        assembly.GetType("FSharp.Compiler.Symbols.FSharpExprPatterns", true).GetMethods(BindingFlags.Public ||| BindingFlags.Static)
        |> Array.filter (fun m -> m.Name.StartsWith("|", StringComparison.Ordinal))
        |> Array.map (fun m -> m.Name.Split('|')[1], describe m.ReturnType.GenericTypeArguments[0])
        |> Map.ofArray

    let observedKinds =
        set
            [
                for t in seen do
                    for name, _ in cases t do
                        $"{t.Name}.{name}"
            ]

    let observedFields =
        set
            [
                for t in seen do
                    for name, fields in cases t do
                        for field in fields do
                            $"{t.Name}.{name}.{field.Name}"
            ]

    let reviewedKinds =
        policy["kinds"].AsObject()
        |> Seq.map (fun (KeyValue(name, _)) -> name)
        |> Set.ofSeq

    let reservedKinds =
        values policy "reservedKinds"
        |> List.map (fun entry -> stringValue entry "name")
        |> Set.ofList

    let staleKinds =
        Set.difference reviewedKinds (Set.unionMany [ observedKinds; reservedKinds; conditionalNames |> Set.map (fun name -> name + ".") ])

    if not staleKinds.IsEmpty then
        invalidOp $"""Removed FCS kinds need a reviewed reservation: {String.concat ", " staleKinds}"""

    let conditionalFields =
        set [
            for entry in conditionalMembers -> $"""{stringValue entry "owner"}..{stringValue entry "name"}"""
            for entry in conditionalTypes do
                for field in values entry "fields" -> $"""{stringValue entry "name"}..{stringValue field "name"}"""
        ]
    let staleFields = Set.difference (overrides |> Map.keys |> Set.ofSeq) (Set.union observedFields conditionalFields)

    if not staleFields.IsEmpty then
        invalidOp $"""Removed FCS fields need policy review: {String.concat ", " staleFields}"""

    for name, reason in omissions @ [ for entry in values policy "hiddenCases" -> stringValue entry "name", stringValue entry "reason" ] do
        if String.IsNullOrWhiteSpace reason then
            invalidOp $"Missing exclusion reason for {name}."

    let pascal (name: string) =
        string (Char.ToUpperInvariant name[0]) + name.Substring 1

    let makeField typeName caseName slot (p: PropertyInfo) =
        let shape = describe p.PropertyType
        let entry = Map.tryFind $"{typeName}.{caseName}.{p.Name}" overrides

        let read name =
            entry
            |> Option.map (fun entry -> stringValue entry name)
            |> Option.defaultValue ""

        let enabled name =
            entry |> Option.exists (fun entry -> boolValue entry name)

        let guard =
            match entry |> Option.bind (fun entry -> Option.ofObj entry["guard"]) with
            | Some guard -> Some(guard.GetValue<string>())
            | None -> None

        let baseName = if read "name" = "" then pascal p.Name else read "name"

        let exclusion =
            if omitted omittedTypes shape then
                "Compiler-only state is omitted; see the type policy."
            else
                read "exclusion"

        let flatten = enabled "flattenGuard"
        let fieldType = targetType omittedTypes shape

        {
            Source = p.Name
            Slot = slot
            Access = None
            Shape = shape
            Name = baseName
            Type =
                if guard.IsSome && not flatten then
                    $"({fieldType}) option"
                else
                    fieldType
            Ownership =
                if exclusion <> "" then
                    "excluded"
                elif read "ownership" <> "" then
                    read "ownership"
                elif
                    hasNodes omittedTypes (if typedNames.Contains typeName then "Typed" else "Syntax") shape
                    && (typedNames.Contains typeName
                        || p.DeclaringType.Namespace = "FSharp.Compiler.Syntax")
                then
                    "owning"
                else
                    "value"
            Guard = guard
            FlattenGuard = flatten
            Exclusion = exclusion
            Alias = if read "alias" = "" then None else Some(read "alias")
        }

    let kinds = policy["kinds"]

    let nodeTypes =
        seen
        |> Seq.sortBy _.FullName
        |> Seq.map (fun t ->
            let rawCases = cases t

            let modeledCases =
                rawCases
                |> Array.map (fun (caseName, fields) ->
                    let key = $"{t.Name}.{caseName}"

                    let kind =
                        match kinds[key] with
                        | null -> invalidOp $"Unreviewed FCS kind {key}; add its stable number to Policy.json."
                        | kind -> kind.GetValue<int>()

                    let fields = fields |> Array.mapi (makeField t.Name caseName) |> Array.toList

                    let synthetic source name shape slot access =
                        {
                            Source = source
                            Name = name
                            Shape = shape
                            Slot = slot
                            Access = access
                            Type = targetType omittedTypes shape
                            Ownership = "value"
                            Guard = None
                            FlattenGuard = false
                            Exclusion = ""
                            Alias = None
                        }

                    let flattened =
                        fields
                        |> List.collect (fun field ->
                            match field.Shape with
                            | Named trivia when trivia.Namespace = "FSharp.Compiler.SyntaxTrivia" && isRecord trivia ->
                                FSharpType.GetRecordFields(trivia, true)
                                |> Array.map (fun inner ->
                                    let name = pascal inner.Name

                                    let name =
                                        if fields |> List.exists (fun f -> f.Name = name) then
                                            "Trivia" + name
                                        else
                                            name

                                    synthetic "$trivia" name (describe inner.PropertyType) field.Slot (Some inner.Name))
                                |> Array.toList
                            | _ -> [])

                    let fields =
                        fields
                        |> List.map (fun field ->
                            match field.Shape with
                            | Named trivia when trivia.Namespace = "FSharp.Compiler.SyntaxTrivia" && isRecord trivia ->
                                { field with
                                    Exclusion = "Parser trivia record flattened into its typed members."
                                    Ownership = "excluded"
                                }
                            | _ -> field)

                    let extras =
                        if List.contains t.Name [ "SynExpr"; "SynPat" ] && caseName = "Paren" then
                            [ synthetic "$needsParentheses" "NeedsParentheses" (Primitive "bool") -1 None ]
                        elif t.Name = "FSharpType" then
                            [ synthetic "$displayName" "DisplayName" (Primitive "string") -1 None ]
                        else
                            []

                    {
                        Name = caseName
                        Interface = "I" + t.Name + (if rawCases.Length > 1 then caseName else "")
                        Kind = kind
                        Fields = fields @ extras @ flattened
                        Hidden = hiddenCases.Contains $"{t.Name}.{caseName}"
                    })
                |> Array.toList

            {
                Name = t.Name
                Raw = t.FullName
                TypeId = -1
                Family = (if small t then "Enums" else family t)
                Cases = modeledCases
                BaseType =
                    if t.BaseType <> null && t.BaseType.Namespace = "FSharp.Compiler.Symbols" then
                        t.BaseType.Name
                    else
                        ""
                RangeProperty =
                    t.GetProperties flags
                    |> Array.exists (fun p ->
                        p.Name = "Range"
                        && (match describe p.PropertyType with
                            | Value("span", _) -> true
                            | _ -> false))
                IsUnion = isUnion t
                IsRecord = isRecord t
                IsEnum = t.IsEnum
                Hidden = omittedTypes.Contains t.Name
            })
        |> Seq.toList

    let rec conditionalShape (name: string) =
        if name.EndsWith(" list", StringComparison.Ordinal) then
            Collection("sequence", conditionalShape (name.Substring(0, name.Length - 5)))
        else
            match name with
            | "bool" | "string" -> Primitive name
            | "span" -> Value("span", assembly.GetType("FSharp.Compiler.Text.Range", true))
            | "constant" -> Value("constant", typeof<obj>)
            | name ->
                match assembly.GetType("FSharp.Compiler.Symbols." + name, false) with
                | null when conditionalNames.Contains name -> UnavailableNamed name
                | null -> invalidOp $"Unknown conditional FCS shape {name}."
                | t -> Named t

    let conditionalField slot (entry: JsonNode) =
        let name = stringValue entry "name"
        let shape = conditionalShape (stringValue entry "shape")
        { Source = name; Slot = slot; Access = None; Shape = shape; Name = name
          Type = targetType omittedTypes shape; Ownership = "value"; Guard = None
          FlattenGuard = false; Exclusion = ""; Alias = None }

    let conditionalSurface =
        [ for entry in conditionalTypes do
              let name = stringValue entry "name"
              yield name, nodeTypes |> List.exists (fun node -> node.Name = name)
          for entry in conditionalMembers do
              let owner, name = stringValue entry "owner", stringValue entry "name"
              yield owner + "." + name,
                    nodeTypes |> List.exists (fun node -> node.Name = owner && node.Cases |> List.exists (fun case -> case.Fields |> List.exists (fun field -> field.Source = name))) ]
    if conditionalSurface |> List.exists snd then
        for name, present in conditionalSurface do
            if not present then invalidOp $"Partially available conditional FCS API: {name}; review Policy.json."
        for entry in conditionalTypes do
            let node = nodeTypes |> List.find (fun node -> node.Name = stringValue entry "name")
            let expected = values entry "fields" |> List.mapi conditionalField |> List.map (fun field -> field.Source, field.Type)
            let actual = node.Cases.Head.Fields |> List.map (fun field -> field.Source, field.Type)
            if expected <> actual then invalidOp $"Conditional FCS type changed: {node.Name}; review Policy.json."

    let nodeTypes =
        [ yield! nodeTypes
          for entry in conditionalTypes do
              let name = stringValue entry "name"
              if nodeTypes |> List.exists (fun node -> node.Name = name) |> not then
                  yield {
                      Name = name; Raw = "FSharp.Compiler.Symbols." + name; TypeId = 0; Family = "Symbols"
                      Cases = [ { Name = ""; Interface = "I" + name; Kind = 0
                                  Fields = values entry "fields" |> List.mapi conditionalField; Hidden = false } ]
                      BaseType = stringValue entry "baseType"; RangeProperty = true
                      IsUnion = false; IsRecord = false; IsEnum = false; Hidden = false
                  } ]
        |> List.sortBy _.Raw
        |> List.map (fun node ->
            let members =
                conditionalMembers
                |> List.filter (fun entry -> stringValue entry "owner" = node.Name)
                |> List.sortBy (fun entry -> intValue entry "slot")
            let cases =
                node.Cases |> List.map (fun case ->
                    let mutable fields = case.Fields
                    for entry in members do
                        let slot = intValue entry "slot"
                        let expected = conditionalField slot entry
                        match fields |> List.tryFind (fun field -> field.Source = expected.Source) with
                        | Some actual when actual.Type = expected.Type && actual.Slot = slot -> ()
                        | Some _ -> invalidOp $"Conditional FCS member changed: {node.Name}.{expected.Source}."
                        | None ->
                            fields <- fields |> List.insertAt slot expected |> List.mapi (fun slot field -> { field with Slot = slot })
                    { case with Fields = fields })
            { node with Cases = cases })

    let typeIds =
        nodeTypes
        |> List.filter isNodeType
        |> List.sortBy (fun node -> node.Family <> "Syntax", node.Raw)
        |> List.mapi (fun index node -> node.Name, index)
        |> Map.ofList

    let nodeTypes =
        nodeTypes |> List.map (fun node -> { node with TypeId = defaultArg (typeIds.TryFind node.Name) -1 })

    let patterns =
        values policy "patterns"
        |> List.map (fun p ->
            let name = stringValue p "name"

            let shape =
                match Map.tryFind name reflectedPatterns with
                | Some shape -> shape
                | None -> invalidOp $"Removed FCS expression pattern {name}."

            let hidden = boolValue p "hidden"

            let items =
                match shape with
                | Tuple(_, items) -> items
                | shape -> [ shape ]

            let names = values p "fields" |> List.map (fun value -> value.GetValue<string>())

            if not hidden && items.Length <> names.Length then
                invalidOp $"Changed FCS expression pattern {name}; review its field names."

            let fields =
                if hidden then
                    []
                else
                    List.zip items names
                    |> List.mapi (fun slot (shape, name) ->
                        let exclusion =
                            if omitted omittedTypes shape then
                                "Compiler debug state is not declared source."
                            else
                                ""

                        {
                            Source = string slot
                            Slot = slot
                            Access = None
                            Shape = shape
                            Name = name
                            Type = targetType omittedTypes shape
                            Ownership =
                                if hasNodes omittedTypes "Typed" shape then
                                    "owning"
                                else
                                    "value"
                            Guard = None
                            FlattenGuard = false
                            Exclusion = exclusion
                            Alias = None
                        })

            {
                Name = name
                Kind = intValue p "kind"
                Interface = "IFSharpExpr" + name
                Hidden = hidden
                Fields = fields
            })

    if reflectedPatterns.Count <> patterns.Length then
        invalidOp "FCS expression patterns changed; review Policy.json."

    let specialKinds =
        policy["specialKinds"].AsObject()
        |> Seq.map (fun (KeyValue(name, value)) -> name, value.GetValue<int>())
        |> Map.ofSeq

    for family in [ "Syntax"; "Trivia"; "Typed" ] do
        let numbers =
            [
                for t in nodeTypes do
                    if t.Family = family && not t.Hidden then
                        for c in publicCases t do
                            if family = "Syntax" && c.Kind <= 0 then
                                invalidOp $"Expected a positive {family} kind number for {c.Interface}."
                            if c.Kind > 0 then
                                c.Kind
                if family = "Typed" then
                    for p in patterns do
                        if not p.Hidden then
                            p.Kind

                    yield! Map.values specialKinds
            ]

        if (Set.ofList numbers).Count <> numbers.Length then
            invalidOp $"Duplicate {family} kind number in Policy.json."

    {
        Types = nodeTypes
        Patterns = patterns
        SpecialKinds = specialKinds
        OmittedTypes = omittedTypes
        ConditionalSymbol = stringValue conditional "condition"
        ConditionalTypes = conditionalNames
        ConditionalMembers =
            conditionalMembers
            |> List.map (fun entry -> stringValue entry "owner" + "." + stringValue entry "name", stringValue entry "fallback")
            |> Map.ofList
    }
