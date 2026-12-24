module internal FSharp.Compiler.HotReload.DeltaBuilder

open System

open FSharp.Compiler.AbstractIL.DeltaMetadataTypes
open FSharp.Compiler.HotReload.MemberSignatures
open FSharp.Compiler.HotReloadMetadataIdentity
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.TypedTree
open FSharp.Compiler.TypedTreeDiff

let private fileName (CheckedImplFile(qualifiedNameOfFile = name)) = name.Text

let private implementationFiles (CheckedAssemblyAfterOptimization files) = files |> List.map _.ImplFile

let private fileRudeEdit message =
    {
        SemanticEdits = []
        RudeEdits =
            [
                {
                    Symbol = None
                    Kind = RudeEditKind.Unsupported
                    Message = message
                }
            ]
    }

let diffImplementations (g: TcGlobals) (committed: CheckedAssemblyAfterOptimization) (fresh: CheckedAssemblyAfterOptimization) =
    let committedFiles =
        implementationFiles committed
        |> List.map (fun file -> fileName file, file)
        |> Map.ofList

    let freshFiles = implementationFiles fresh
    let freshNames = freshFiles |> List.map fileName |> Set.ofList

    let results =
        [
            for file in freshFiles do
                match Map.tryFind (fileName file) committedFiles with
                | Some committedFile -> diffImplementationFile g committedFile file
                | None -> fileRudeEdit $"File '{fileName file}' is new or renamed; full rebuild required."

            for KeyValue(name, _) in committedFiles do
                if not (freshNames.Contains name) then
                    fileRudeEdit $"File '{name}' was removed or renamed; full rebuild required."
        ]

    {
        SemanticEdits = results |> List.collect _.SemanticEdits
        RudeEdits = results |> List.collect _.RudeEdits
    }

// Nested types appear as "Outer+Nested" or "Outer.Nested" depending on the source of the name.
let private typePath (typeName: string) =
    typeName.Split([| '.'; '+' |], StringSplitOptions.RemoveEmptyEntries)
    |> Array.toList

let private methodName (symbol: SymbolId) =
    symbol.CompiledName |> Option.defaultValue symbol.LogicalName

let private describeSymbol (symbol: SymbolId) =
    let path =
        match symbol.Path with
        | [] -> "<global>"
        | path -> String.concat "." path

    $"{path}::{methodName symbol}"

let private describeMethod (key: MethodDefinitionKey) =
    $"{key.DeclaringType}::{key.Name}/{key.ParameterTypes.Length}`{key.GenericArity}"

[<RequireQualifiedAccess>]
type private TypeResolution =
    | Resolved of string
    | Missing
    | Ambiguous of string list

let private resolveTypeName (definitions: DefinitionTokens) (name: string) =
    let path = typePath name

    let candidates =
        definitions.Types.Keys
        |> Seq.filter (fun candidate -> typePath candidate = path)
        |> Seq.toList

    match candidates with
    | [] -> TypeResolution.Missing
    | [ resolved ] -> TypeResolution.Resolved resolved
    | ambiguous -> TypeResolution.Ambiguous ambiguous

let private resolveDeclaringType (definitions: DefinitionTokens) (edit: SemanticEdit) =
    let symbol = edit.Symbol

    match edit.ContainingEntity with
    | Some entity ->
        match resolveTypeName definitions entity with
        | TypeResolution.Resolved name -> Ok name
        | TypeResolution.Ambiguous matches ->
            Error $"Ambiguous containing entity '{entity}' for '{describeSymbol symbol}' (matches={matches}); full rebuild required."
        | TypeResolution.Missing ->
            Error $"Unable to resolve containing entity '{entity}' for '{describeSymbol symbol}'; full rebuild required."
    | None ->
        let suffixes =
            List.init symbol.Path.Length (fun skip -> symbol.Path |> List.skip skip |> String.concat ".")

        let resolved =
            suffixes
            |> List.collect (fun candidate ->
                match resolveTypeName definitions candidate with
                | TypeResolution.Resolved name -> [ name ]
                | TypeResolution.Ambiguous names -> names
                | TypeResolution.Missing -> [])
            |> List.distinct

        match resolved with
        | [ name ] -> Ok name
        | [] -> Error $"Unable to resolve the containing type of '{describeSymbol symbol}' (candidates={suffixes}); full rebuild required."
        | matches ->
            Error
                $"Ambiguous containing type for '{describeSymbol symbol}' (candidates={suffixes}, matches={matches}); full rebuild required."

let private fsharpUnit =
    RuntimeTypeIdentity.NamedType("Microsoft.FSharp.Core.Unit", [])

let private matchesSignature (symbol: SymbolId) (signature: MemberSignature) (key: MethodDefinitionKey) =
    // A member that takes unit compiles to a method without parameters.
    let parameterTypes =
        match symbol.TotalArgCount, signature.ParameterTypes with
        | Some 0, [ unitType ] when unitType = fsharpUnit -> []
        | _, parameterTypes -> parameterTypes

    String.Equals(key.Name, methodName symbol, StringComparison.Ordinal)
    && symbol.GenericArity = Some key.GenericArity
    && (key.ParameterTypes |> List.map ilTypeIdentity) = parameterTypes
    && ilTypeIdentity key.ReturnType = signature.ReturnType

let private resolveMethod (definitions: DefinitionTokens) (signatureOf: Stamp -> MemberSignature voption) (edit: SemanticEdit) =
    let symbol = edit.Symbol

    match resolveDeclaringType definitions edit, signatureOf symbol.Stamp with
    | Error message, _ -> Error message
    | Ok _, ValueNone ->
        Error $"Unable to resolve '{describeSymbol symbol}' because its runtime signature is unknown; full rebuild required."
    | Ok declaringType, ValueSome signature ->
        let declaringPath = typePath declaringType

        let candidates =
            definitions.Methods.Keys
            |> Seq.filter (fun key ->
                typePath key.DeclaringType = declaringPath
                && matchesSignature symbol signature key)
            |> Seq.toList

        match candidates with
        | [ key ] -> Ok key
        | [] ->
            Error
                $"Unable to resolve '{describeSymbol symbol}' to a unique method of the running module (type={declaringType}); full rebuild required."
        | ambiguous ->
            let matches = ambiguous |> List.map describeMethod |> String.concat "; "

            Error
                $"Ambiguous method mapping for '{describeSymbol symbol}' (type={declaringType}, matches=[{matches}]); full rebuild required."

let resolveUpdatedMethods (definitions: DefinitionTokens) (signatureOf: Stamp -> MemberSignature voption) (edits: SemanticEdit list) =
    let resolved =
        edits
        |> List.map (fun edit ->
            match edit.Kind, edit.Symbol.Kind with
            | SemanticEditKind.MethodBody, SymbolKind.Value -> resolveMethod definitions signatureOf edit
            | kind, _ -> Error $"The {kind} edit of '{describeSymbol edit.Symbol}' needs a rebuild.")

    let errors =
        resolved
        |> List.collect (function
            | Error message -> [ message ]
            | Ok _ -> [])

    match errors with
    | [] -> resolved |> List.choose Result.toOption |> List.distinct |> Ok
    | errors -> Error(List.distinct errors)
