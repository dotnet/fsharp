// Copyright (c) G-Research. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from G-Research/fsharp-analyzers 7ab2d8906209560ed96808a27e57f41fe05000fa, src/FSharp.Analyzers/ImmutableCollectionEqualityAnalyzer.fs.
module ImmutableCollectionEqualityAnalyzer

open FSharp.Analyzers

let private isImmutableType name (expression: IFSharpExpr) =
    let expression =
        match expression with
        | :? IFSharpExprCoerce as conversion -> conversion.Expr
        | expression -> expression

    Types.fullName expression.Type.ErasedType = Some name
    && (expression.Type.TryTypeDefinition |> Option.map _.Assembly.SimpleName) = Some "System.Collections.Immutable"

[<AnalyzerExport>]
let register () =
    analyzer
        [
            rule "GRA-IMMUTABLECOLLECTIONEQUALITY-001" {
                onTyped (fun (c: Context<IFSharpExprCall>) ->
                    let callee = c.Node.Member
                    let name, assembly = callee.TryFullName, callee.Assembly.SimpleName

                    let operands =
                        match c.Node.Args, c.Node.Object with
                        | [ arg ], Some target when
                            name = Some "System.Object.Equals"
                            && (assembly = "System.Runtime" || assembly = "netstandard")
                            ->
                            Some(arg, target)
                        | [ left; right ], _ when
                            (name = Some "Microsoft.FSharp.Core.Operators.(=)"
                             || name = Some "Microsoft.FSharp.Core.Operators.(<>)")
                            && assembly = "FSharp.Core"
                            ->
                            Some(left, right)
                        | _ -> None

                    let report typeName =
                        c.Report
                            $"{typeName} does not implement structural equality. Use Object.ReferenceEquals instead of .Equals, = or <> to emphasize this."

                    match operands with
                    | Some(a, b) when
                        isImmutableType "System.Collections.Immutable.ImmutableDictionary`2" a
                        && isImmutableType "System.Collections.Immutable.ImmutableDictionary`2" b
                        ->
                        report "System.Collections.Immutable.ImmutableDictionary"
                    | Some(a, b) when
                        isImmutableType "System.Collections.Immutable.ImmutableHashSet`1" a
                        && isImmutableType "System.Collections.Immutable.ImmutableHashSet`1" b
                        ->
                        report "System.Collections.Immutable.ImmutableHashSet"
                    | _ -> ())
            }
        ]
