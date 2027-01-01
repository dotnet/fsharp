// Copyright (c) Binary Defense. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from BinaryDefense/BinaryDefense.FSharp.Analyzers f9c5393df188ca75d22da7b4db0f81cc01e9d562, src/BinaryDefense.FSharp.Analyzers.Hashing/Library.fs.
module WeakHashing

open System
open FSharp.Analyzers

let private inspect hash (c: Context<IExprNode>) =
    if not (c.Span.FileName.EndsWith("AssemblyInfo.fs", StringComparison.Ordinal)) then
        let callee =
            match c.Node with
            | :? IFSharpExprCall as call -> Some call.Member
            | :? IFSharpExprNewObject as creation -> Some creation.Constructor
            | :? IFSharpExprValue as value -> Some value.Value
            | _ -> None

        match callee with
        | Some symbol ->
            let name =
                match symbol.DeclaringEntity with
                | Some entity -> (entity.TryFullName |> Option.defaultValue "") + "." + symbol.DisplayName
                | None -> symbol.FullTypeSafe |> Option.map _.DisplayName |> Option.defaultValue ""

            if
                name.Contains($"System.Security.Cryptography.{hash}CryptoServiceProvider", StringComparison.Ordinal)
                || name.Contains($"System.Security.Cryptography.{hash}.Create", StringComparison.Ordinal)
            then
                c.Report $"{hash} shouldn't be used.  Consider changing to SHA256 or SHA512."
        | _ -> ()

[<AnalyzerExport>]
let register () =
    analyzer
        [
            for id, hash in [ "BDH0001", "MD5"; "BDH0002", "SHA1" ] do
                rule id {
                    onTypedKinds [ ExprKind.FSharpExprCall ] (inspect hash)
                    onTypedKinds [ ExprKind.FSharpExprNewObject ] (inspect hash)
                    onTypedKinds [ ExprKind.FSharpExprValue ] (inspect hash)
                }
        ]
