namespace FSharp.Compiler.Service.Tests.HotReload

open Xunit

open FSharp.Compiler.AbstractIL.DeltaMetadataTypes
open FSharp.Compiler.AbstractIL.IL
open FSharp.Compiler.HotReload
open FSharp.Compiler.HotReload.MemberSignatures
open FSharp.Compiler.HotReloadMetadataIdentity
open FSharp.Compiler.TypedTreeDiff

module DeltaBuilderTests =

    let private ilType name =
        mkILNonGenericBoxedTy (mkILTyRef (ILScopeRef.Local, name))

    let private identity name = RuntimeTypeIdentity.NamedType(name, [])

    let private methodKey declaringType name parameterType returnType =
        {
            DeclaringType = declaringType
            Name = name
            GenericArity = 0
            ParameterTypes = [ ilType parameterType ]
            ReturnType = ilType returnType
        }

    let private definitions (types: string list) (methods: MethodDefinitionKey list) =
        {
            Types = types |> List.mapi (fun index name -> name, 0x02000002 + index) |> Map.ofList
            Methods = methods |> List.mapi (fun index key -> key, 0x06000001 + index) |> Map.ofList
            Fields = Map.empty
        }

    let private body (path: string list) (name: string) (containingEntity: string option) (stamp: int64) =
        {
            Symbol =
                {
                    Path = path
                    LogicalName = name
                    Stamp = stamp
                    Kind = SymbolKind.Value
                    MemberKind = Some SymbolMemberKind.Method
                    IsSynthesized = false
                    CompiledName = None
                    TotalArgCount = Some 1
                    GenericArity = Some 0
                }
            Kind = SemanticEditKind.MethodBody
            BaselineHash = None
            UpdatedHash = None
            IsSynthesized = false
            ContainingEntity = containingEntity
        }

    let private intToString =
        ValueSome
            {
                ParameterTypes = [ identity "System.Int32" ]
                ReturnType = identity "System.String"
            }

    let private format = methodKey "Sample.Outer+Nested" "format" "System.Int32" "System.String"

    let private running =
        definitions
            [ "Sample.Outer"; "Sample.Outer.Nested" ]
            [ format; methodKey "Sample.Outer" "format" "System.Double" "System.String" ]

    [<Theory>]
    [<InlineData("Sample.Outer+Nested")>]
    [<InlineData("Sample.Outer.Nested")>]
    [<InlineData(null)>]
    let ``A body edit resolves its nested declaring type whichever separator names it`` (containingEntity: string) =
        let edit =
            body [ "Sample"; "Outer"; "Nested" ] "format" (Option.ofObj containingEntity) 1L

        Assert.Equal(Ok [ format ], DeltaBuilder.resolveUpdatedMethods running (fun _ -> intToString) [ edit ])

    let private signatureOf stamp =
        match stamp with
        | 1L -> intToString
        | 3L ->
            ValueSome
                {
                    ParameterTypes = [ identity "System.Int32" ]
                    ReturnType = identity "System.Int32"
                }
        | _ -> ValueNone

    let private refusedEdits =
        Map.ofList
            [
                "unknown containing entity", (body [ "Sample"; "Outer" ] "format" (Some "Sample.Other") 1L, "Unable to resolve containing entity")
                "unknown inferred type", (body [ "Sample"; "Other" ] "format" None 1L, "Unable to resolve the containing type")
                "unknown runtime signature", (body [ "Sample"; "Outer" ] "format" (Some "Sample.Outer") 2L, "runtime signature is unknown")
                "parameter mismatch", (body [ "Sample"; "Outer" ] "format" (Some "Sample.Outer") 1L, "to a unique method")
                "return mismatch", (body [ "Sample"; "Outer"; "Nested" ] "format" None 3L, "to a unique method")
                "non-body edit",
                ({ body [ "Sample"; "Outer" ] "format" (Some "Sample.Outer") 1L with
                    Kind = SemanticEditKind.Insert
                 },
                 "needs a rebuild")
            ]

    [<Theory>]
    [<InlineData("unknown containing entity")>]
    [<InlineData("unknown inferred type")>]
    [<InlineData("unknown runtime signature")>]
    [<InlineData("parameter mismatch")>]
    [<InlineData("return mismatch")>]
    [<InlineData("non-body edit")>]
    let ``An edit that does not resolve to one running method fails the whole update`` (case: string) =
        let edit, reason = refusedEdits[case]
        let resolvable = body [ "Sample"; "Outer"; "Nested" ] "format" None 1L

        match DeltaBuilder.resolveUpdatedMethods running signatureOf [ resolvable; edit ] with
        | Error [ message ] -> Assert.Contains(reason, message)
        | result -> failwith $"Expected one refusal, got %A{result}"

    [<Fact>]
    let ``Two running types with the same path make the declaring type ambiguous`` () =
        let ambiguous =
            definitions [ "Sample.Outer+Nested"; "Sample+Outer.Nested" ] [ format ]

        let edit =
            body [ "Sample"; "Outer"; "Nested" ] "format" (Some "Sample.Outer.Nested") 1L

        match DeltaBuilder.resolveUpdatedMethods ambiguous signatureOf [ edit ] with
        | Error [ message ] -> Assert.Contains("Ambiguous", message)
        | result -> failwith $"Expected an ambiguity refusal, got %A{result}"

    [<Fact>]
    let ``A body edit resolves the matching overload and generic arity`` () =
        let generic = { format with GenericArity = 1 }
        let overload = methodKey format.DeclaringType format.Name "System.Double" "System.String"
        let tokens = definitions [ format.DeclaringType ] [ format; generic; overload ]
        let edit = body [ "Sample"; "Outer"; "Nested" ] "format" None 1L
        Assert.Equal(Ok [ format ], DeltaBuilder.resolveUpdatedMethods tokens signatureOf [ edit ])

        let genericEdit = { edit with Symbol = { edit.Symbol with GenericArity = Some 1 } }
        Assert.Equal(Ok [ generic ], DeltaBuilder.resolveUpdatedMethods tokens signatureOf [ genericEdit ])

        let unknownArity = { edit with Symbol = { edit.Symbol with GenericArity = None } }
        match DeltaBuilder.resolveUpdatedMethods tokens signatureOf [ unknownArity ] with
        | Error [ message ] -> Assert.Contains("to a unique method", message)
        | result -> failwith $"Expected a refusal, got %A{result}"

    [<Fact>]
    let ``Ambiguous inferred type fails even when another suffix resolves`` () =
        let tokens =
            definitions [ "Sample.Outer+Nested"; "Sample+Outer.Nested"; "Outer.Nested" ] [ format ]

        let edit = body [ "Sample"; "Outer"; "Nested" ] "format" None 1L
        match DeltaBuilder.resolveUpdatedMethods tokens signatureOf [ edit ] with
        | Error [ message ] -> Assert.Contains("Ambiguous", message)
        | result -> failwith $"Expected an ambiguity refusal, got %A{result}"

    [<Fact>]
    let ``Overloads with the same runtime identity fail closed`` () =
        let modifier = mkILTyRef (ILScopeRef.Local, "Sample.Modifier")
        let modified = { format with ParameterTypes = [ ILType.Modified(true, modifier, List.head format.ParameterTypes) ] }
        let tokens = definitions [ format.DeclaringType ] [ format; modified ]
        let edit = body [ "Sample"; "Outer"; "Nested" ] "format" None 1L
        match DeltaBuilder.resolveUpdatedMethods tokens signatureOf [ edit ] with
        | Error [ message ] -> Assert.Contains("Ambiguous method mapping", message)
        | result -> failwith $"Expected an ambiguity refusal, got %A{result}"
