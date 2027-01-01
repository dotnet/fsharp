// Copyright (c) 2025 Patrick Stevens. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from Smaug123/WoofWare.FSharpAnalyzers bb09a06c936fd07e9ced75fdcedab7715615033d, WoofWare.FSharpAnalyzers/MissingCancellationTokenAnalyzer.fs.
module MissingCancellationTokenAnalyzer

open FSharp.Analyzers

let private groups (symbol: IFSharpMemberOrFunctionOrValue) =
    symbol.CurriedParameterGroups |> List.map (List.map _.Type)

let private cancellationToken ty =
    Types.fullName ty = Some "System.Threading.CancellationToken"

let private hasToken symbol =
    groups symbol |> List.exists (List.exists cancellationToken)

let private typesMatch binders1 binders2 =
    let rec strip (ty: IFSharpType) =
        if ty.IsAbbreviation then
            ty.TryAbbreviatedType |> Option.map strip |> Option.defaultValue ty
        else
            ty

    let binderIndex (binders: IFSharpGenericParameter list) (parameter: IFSharpGenericParameter) =
        binders |> List.tryFindIndex (fun binder -> binder.Name = parameter.Name)

    let rec compare a b =
        let a, b = strip a, strip b

        let arguments () =
            let a, b = defaultArg a.TryGenericArguments [], defaultArg b.TryGenericArguments []

            a.Length = b.Length && List.forall2 compare a b

        if a.IsGenericParameter && b.IsGenericParameter then
            match a.TryGenericParameter, b.TryGenericParameter with
            | Some a, Some b ->
                match binderIndex binders1 a, binderIndex binders2 b with
                | Some i, Some j -> i = j
                | None, None -> a.Name = b.Name
                | _ -> false
            | _ -> false
        elif a.HasTypeDefinition && b.HasTypeDefinition then
            a.TryTypeDefinition = b.TryTypeDefinition && arguments ()
        elif a.IsTupleType && b.IsTupleType then
            a.IsStructTupleType = b.IsStructTupleType && arguments ()
        elif a.IsFunctionType && b.IsFunctionType then
            arguments ()
        elif a.IsAnonRecordType && b.IsAnonRecordType then
            let names (ty: IFSharpType) =
                ty.TryAnonRecordTypeDetails |> Option.map _.SortedFieldNames

            names a = names b && arguments ()
        else
            false

    compare

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "WOOF-MISSING-CT" {
                severity Severity.Info

                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    let symbol = c.Node.Member
                    let returnType (symbol: IFSharpMemberOrFunctionOrValue) = symbol.ReturnParameter.Type

                    let isTask =
                        returnType symbol
                        |> Types.fullName
                        |> Option.exists (fun name ->
                            List.contains
                                name
                                [
                                    "System.Threading.Tasks.Task"
                                    "System.Threading.Tasks.Task`1"
                                    "System.Threading.Tasks.ValueTask"
                                    "System.Threading.Tasks.ValueTask`1"
                                ])

                    let entity = symbol.DeclaringEntity

                    if isTask && not (hasToken symbol) then
                        let signature symbol =
                            groups symbol
                            |> List.map (List.filter (cancellationToken >> not))
                            |> List.filter (List.isEmpty >> not)

                        let current = signature symbol

                        let matches =
                            entity
                            |> Option.exists (fun entity ->
                                entity.MembersFunctionsAndValues
                                |> List.exists (fun other ->
                                    let b1, b2 = other.GenericParameters, symbol.GenericParameters

                                    let candidate = signature other

                                    other.CompiledName = symbol.CompiledName
                                    && other.IsInstanceMember = symbol.IsInstanceMember
                                    && b1.Length = b2.Length
                                    && hasToken other
                                    && candidate.Length = current.Length
                                    && List.forall2
                                        (fun (a: IFSharpType list) (b: IFSharpType list) ->
                                            a.Length = b.Length && List.forall2 (typesMatch b1 b2) a b)
                                        candidate
                                        current
                                    && typesMatch b1 b2 (returnType other) (returnType symbol)))

                        if matches then
                            let name = symbol.DisplayName

                            let name =
                                if name.Contains '.' then
                                    name
                                else
                                    entity
                                    |> Option.map (fun entity -> entity.DisplayName + "." + name)
                                    |> Option.defaultValue name

                            c.Report(
                                $"Method '{name}' returns a Task but is called without a CancellationToken. "
                                + "An overload exists that accepts a CancellationToken. "
                                + "Consider using the overload to enable proper cancellation."
                            ))
            }
        ]
