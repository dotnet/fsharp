// Copyright (c) 2025-2026 e-St. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from e-St/fspure 8510d33e183a7d53ba21d6c958e4afe2247e006a, src/FSharp.PureAnalyzer/{Analyzer,Analysis,Name,PureSet,PureManifestLoader}.fs and src/FSharp.PureSchema/{PureFileIO,PureResourceReader,PureOverrides}.fs.
module PureAnalyzer

open System
open System.IO
open System.Text.Json
open System.Text.RegularExpressions
open System.Reflection.Metadata
open System.Reflection.PortableExecutable
open System.Collections.Generic
open System.Runtime.CompilerServices
open FSharp.Analyzers

let private normalize (name: string) =
    Regex.Replace((name.Split '(')[0], @"`\d*", "")

let private fuzzy (name: string) =
    let name = normalize name
    (if name.Contains '.' then name else "." + name).ToLowerInvariant()

[<NoEquality; NoComparison>]
type private Index =
    {
        Exact: HashSet<string>
        Normalized: HashSet<string>
        Fuzzy: HashSet<string>
    }

let private change add (index: Index) name =
    let update (set: HashSet<string>) value =
        if add then
            set.Add value |> ignore
        else
            set.Remove value |> ignore

    update index.Exact name
    update index.Normalized (normalize name)
    update index.Fuzzy (fuzzy name)

    if not add then
        index.Exact.Remove(normalize name) |> ignore

let private manifestNames text =
    try
        use document = JsonDocument.Parse(text: string)
        let root = document.RootElement

        let required (name: string) =
            root.GetProperty(name).GetString()
            |> fun value -> not (String.IsNullOrWhiteSpace value)

        if
            root.GetProperty("schemaVersion").GetString().Trim() <> "1.0"
            || not (List.forall required [ "packageId"; "packageVersion"; "generator"; "generatedAt" ])
            || not (DateTimeOffset.TryParse(root.GetProperty("generatedAt").GetString()) |> fst)
        then
            []
        else
            let methods = root.GetProperty("pureMethods").EnumerateArray() |> Seq.toList

            if
                methods
                |> List.exists (fun method ->
                    String.IsNullOrWhiteSpace(method.GetProperty("fullName").GetString())
                    || not (
                        List.exists
                            (fun origin ->
                                String.Equals(method.GetProperty("origin").GetString(), origin, StringComparison.OrdinalIgnoreCase))
                            [ "automatic"; "manual" ]
                    ))
            then
                []
            else
                methods
                |> List.map (fun method -> method.GetProperty("fullName").GetString().Trim())
    with _ ->
        []

let private embeddedNames path =
    try
        use stream = File.OpenRead path
        use pe = new PEReader(stream)
        let metadata = pe.GetMetadataReader()
        let rva = pe.PEHeaders.CorHeader.ResourcesDirectory.RelativeVirtualAddress

        [
            for handle in metadata.ManifestResources do
                let resource = metadata.GetManifestResource handle

                if
                    resource.Implementation.IsNil
                    && rva <> 0
                    && metadata.GetString(resource.Name).EndsWith(".pure.json", StringComparison.OrdinalIgnoreCase)
                then
                    let block = pe.GetSectionData rva
                    let offset = int resource.Offset

                    if offset >= 0 && offset <= block.Length - 4 then
                        let mutable reader = block.GetReader(offset, block.Length - offset)
                        let length = reader.ReadInt32()

                        if length >= 0 && length <= reader.RemainingBytes then
                            yield! System.Text.Encoding.UTF8.GetString(reader.ReadBytes length) |> manifestNames
        ]
    with _ ->
        []

let private truthy (value: string) =
    not (isNull value)
    && List.contains (value.Trim().ToLowerInvariant()) [ "1"; "true"; "yes"; "on" ]

let private parseOverrides text =
    try
        use document = JsonDocument.Parse(text: string)

        let property name =
            document.RootElement.EnumerateObject()
            |> Seq.tryFindBack (fun property -> String.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            |> Option.map _.Value

        let names field =
            property field
            |> Option.filter (fun value -> value.ValueKind <> JsonValueKind.Null)
            |> Option.map (fun values ->
                [
                    for value in values.EnumerateArray() do
                        let name = value.GetString()

                        if not (String.IsNullOrWhiteSpace name) then
                            yield name.Trim()
                ])
            |> Option.defaultValue []

        if
            property "schemaVersion"
            |> Option.exists (fun value -> value.GetString().Trim() = "1.0")
        then
            let foundational =
                property "useFoundational"
                |> Option.filter (fun value -> value.ValueKind <> JsonValueKind.Null)
                |> Option.forall _.GetBoolean()

            Some(foundational, names "remove", names "add")
        else
            None
    with _ ->
        None

let private loadIndex (project: ProjectContext) (root: IFSharpProject) =
    let index =
        {
            Exact = HashSet(StringComparer.Ordinal)
            Normalized = HashSet(StringComparer.Ordinal)
            Fuzzy = HashSet(StringComparer.Ordinal)
        }

    let overrides =
        let candidate name =
            try
                if File.Exists name then
                    Some(File.ReadAllText name)
                else
                    None
            with _ ->
                None

        [
            yield!
                Environment.GetEnvironmentVariable "FSPURE_OVERRIDES_PATH"
                |> Option.ofObj
                |> Option.bind candidate
                |> Option.toList
            yield!
                candidate (Path.Combine(project.Directory, "fspure.overrides.json"))
                |> Option.toList
            for file in project.AdditionalFiles do
                if String.Equals(Path.GetFileName file.Path, "fspure.overrides.json", StringComparison.OrdinalIgnoreCase) then
                    yield file.Text
            yield!
                candidate (Path.Combine(Environment.CurrentDirectory, "fspure.overrides.json"))
                |> Option.toList
        ]
        |> List.tryHead
        |> Option.bind parseOverrides

    let foundational =
        not (truthy (Environment.GetEnvironmentVariable "FSPURE_DISABLE_FOUNDATIONAL"))
        && (overrides |> Option.forall (fun (foundational, _, _) -> foundational))

    for file in project.AdditionalFiles do
        if foundational || Path.GetFileName file.Path <> "CasesFoundational.txt" then
            for name in manifestNames file.Text do
                change true index name

    for assembly in root.ReferencedAssemblies do
        assembly.FileName
        |> Option.iter (fun path ->
            for name in embeddedNames path do
                change true index name)

    overrides
    |> Option.iter (fun (_, remove, add) ->
        for name in remove do
            change false index name

        for name in add do
            change true index name)

    index

let private knownPure index name =
    let normalized = normalize name
    let memberName = (fuzzy name).Split '.' |> Array.last

    let operator =
        List.contains
            memberName
            [
                "op_piperight"
                "op_pipeleft"
                "op_composeright"
                "op_composeleft"
                "op_coloncolon"
                "op_append"
                "op_range"
                "op_rangestep"
                "op_booleanand"
                "op_booleanor"
                "op_bitwiseand"
                "op_bitwiseor"
                "op_exclusiveor"
                "op_logicalnot"
                "op_leftshift"
                "op_rightshift"
                "op_unaryplus"
                "op_unarynegation"
                "op_concatenate"
                "op_addition"
                "op_subtraction"
                "op_multiply"
                "op_division"
                "op_modulus"
                "op_equality"
                "op_inequality"
                "op_lessthan"
                "op_greaterthan"
                "op_lessthanorequal"
                "op_greaterthanorequal"
            ]

    let invoke =
        not (
            normalized.StartsWith("System.Reflection", StringComparison.Ordinal)
            || normalized.StartsWith("System.Delegate", StringComparison.Ordinal)
            || normalized.Contains("DynamicInvoke", StringComparison.Ordinal)
            || normalized.Contains("InvokeMember", StringComparison.Ordinal)
        )
        && (normalized.Contains("Microsoft.FSharp.Core.FSharpFunc", StringComparison.Ordinal)
            || normalized.Contains("Microsoft.FSharp.Core.OptimizedClosures", StringComparison.Ordinal))
        && (normalized.EndsWith(".Invoke", StringComparison.Ordinal)
            || normalized.Contains(".InvokeFast", StringComparison.Ordinal))

    invoke
    || operator
    || index.Exact.Contains name
    || index.Normalized.Contains normalized
    || index.Exact.Contains normalized
    || index.Fuzzy.Contains(fuzzy name)

let private fullName (symbol: IFSharpMemberOrFunctionOrValue) =
    let entity =
        symbol.DeclaringEntity |> Option.bind _.TryFullName |> Option.defaultValue ""

    let name =
        if String.IsNullOrEmpty symbol.CompiledName then
            symbol.LogicalName
        else
            symbol.CompiledName

    if entity = "" then name else entity + "." + name

let private callable (symbol: IFSharpMemberOrFunctionOrValue) =
    symbol.IsFunction
    || symbol.IsMember
    || symbol.IsConstructor
    || symbol.IsProperty
    || symbol.IsPropertyGetterMethod
    || symbol.IsPropertySetterMethod

let private analyze (project: ProjectContext) (root: IFSharpProject) =
    let index = loadIndex project root
    let graph = Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
    let mutation = HashSet<string>(StringComparer.Ordinal)
    let sites = ResizeArray<string * string * SourceSpan>()

    let refAllocation (node: IFSharpExpr) =
        match node with
        | :? IFSharpExprCall as call ->
            let symbol = call.Member
            let name = fullName symbol
            let logical = symbol.LogicalName

            logical = "ref"
            || logical = "Ref"
            || name.EndsWith(".ref", StringComparison.Ordinal)
            || name.EndsWith(".Ref", StringComparison.Ordinal)
            || name.Contains("Operators.ref", StringComparison.OrdinalIgnoreCase)
        | _ -> false

    for file in root.Files do
        for declaration in Typed.descendantsOfType<IFSharpImplementationFileDeclaration> file do
            let target =
                match declaration with
                | :? IFSharpImplementationFileDeclarationMemberOrFunctionOrValue as memberDeclaration ->
                    Some(Some memberDeclaration.Value, memberDeclaration.Body)
                | :? IFSharpImplementationFileDeclarationInitAction as initialization -> Some(None, initialization.Action)
                | _ -> None

            match target with
            | Some(symbol, body) ->

                symbol
                |> Option.iter (fun symbol ->
                    if not (graph.ContainsKey(fullName symbol)) then
                        graph.Add(fullName symbol, HashSet(StringComparer.Ordinal)))

                let caller = symbol |> Option.filter callable |> Option.map fullName
                let locals = HashSet<IFSharpMemberOrFunctionOrValue>()
                let skip = HashSet<IExprNode>()

                let mark () =
                    caller |> Option.iter (fun name -> mutation.Add name |> ignore)

                Typed.visit
                    (fun node ->
                        if skip.Contains node then
                            false
                        else
                            let call =
                                match node with
                                | :? IFSharpExprCall as call -> Some(call.Member, call.Args)
                                | :? IFSharpExprNewObject as creation -> Some(creation.Constructor, creation.Args)
                                | _ -> None

                            call
                            |> Option.iter (fun (callee, args) ->
                                let name = fullName callee

                                let assignment =
                                    callee.LogicalName = "op_ColonEquals"
                                    || name.EndsWith(".op_ColonEquals", StringComparison.Ordinal)

                                if assignment then
                                    match args with
                                    | (:? IFSharpExprValue as first) :: _ when locals.Contains first.Value -> ()
                                    | _ -> mark ()
                                elif callable callee then
                                    caller
                                    |> Option.iter (fun caller ->
                                        if caller <> name then
                                            graph[caller].Add name |> ignore

                                        sites.Add(caller, name, node.Span)))

                            match node with
                            | :? IFSharpExprLet as binding ->
                                let variable, rhs = binding.Binding

                                let refCell =
                                    refAllocation rhs
                                    || (match rhs with
                                        | :? IFSharpExprApplication as application -> refAllocation application.Function
                                        | _ -> false)

                                if variable.IsMutable || refCell then
                                    locals.Add variable |> ignore
                            | :? IFSharpExprLetRec as recursive ->
                                for variable, rhs in recursive.Bindings do
                                    if variable.IsMutable || refAllocation rhs then
                                        locals.Add variable |> ignore
                            | :? IFSharpExprValueSet as assignment ->
                                if not (locals.Contains assignment.Variable) then
                                    mark ()
                            | :? IFSharpExprFSharpFieldSet as assignment ->
                                let localRef =
                                    (assignment.Object
                                     |> Option.exists (function
                                         | :? IFSharpExprValue as value -> locals.Contains value.Value
                                         | _ -> false))
                                    && assignment.Field.Name.Contains("contents", StringComparison.OrdinalIgnoreCase)

                                if not localRef then
                                    mark ()
                            | :? IFSharpExprAddressSet
                            | :? IFSharpExprILFieldSet
                            | :? IFSharpExprUnionCaseSet -> mark ()
                            | :? IFSharpExprTryWith as handled -> skip.Add handled.Filter |> ignore
                            | :? IFSharpExprObjectExpr as expression ->

                                for child in node.Children do
                                    if not (System.Object.Equals(expression.BaseCall, child)) then
                                        skip.Add child |> ignore
                            | _ -> ()

                            true)
                    ignore
                    body
            | _ -> ()

    let rec isPure visited name =
        if Set.contains name visited then
            true
        elif mutation.Contains name then
            false
        elif knownPure index name then
            true
        else
            match graph.TryGetValue name with
            | true, callees -> callees |> Seq.forall (isPure (Set.add name visited))
            | _ -> false

    let impure = graph.Keys |> Seq.filter (isPure Set.empty >> not) |> Set.ofSeq

    [
        let calls = HashSet<string * string * int * int>()

        for caller, callee, span in sites do
            if
                impure.Contains callee
                && calls.Add(caller, callee, span.StartLine, span.StartColumn)
            then
                yield "PURE001", span, $"Call to '{callee}' inside '{caller}' is not known to be pure."

        for file in root.Files do
            let seen = HashSet<string>(StringComparer.Ordinal)

            for usage in file.SymbolUses do
                if usage.IsFromDefinition then
                    match usage.Symbol with
                    | :? IFSharpMemberOrFunctionOrValue as symbol when callable symbol ->
                        let name = fullName symbol

                        if graph.ContainsKey name && seen.Add name then
                            if impure.Contains name then
                                yield "PURE002", usage.Span, $"Function '{name}' is not transitively pure."
                            else
                                yield "PURE003", usage.Span, $"Function '{name}' is transitively pure."
                    | _ -> ()
    ]

[<AnalyzerExport>]
let register () =
    let results =
        ConditionalWeakTable<IFSharpProject, Lazy<(string * SourceSpan * string) list>>()

    analyzer
        [
            for id in [ "PURE001"; "PURE002"; "PURE003" ] do
                rule id {
                    severity Severity.Info

                    onProject (fun (c: Context<IFSharpProject>) ->
                        for code, span, message in results.GetValue(c.Node, fun root -> lazy (analyze c.Project root)).Value do
                            if code = id then
                                Diagnostic.create span message
                                |> Diagnostic.withSeverity Severity.Info
                                |> c.Emit)
                }
        ]
