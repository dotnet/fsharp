// Copyright (c) G-Research. See ../THIRD-PARTY-NOTICES.txt.
// Adapted from G-Research/fsharp-analyzers 7ab2d8906209560ed96808a27e57f41fe05000fa, src/FSharp.Analyzers/StringAnalyzer.fs.
module StringAnalyzer

open FSharp.Analyzers

let private typeName (expression: IFSharpExpr) = Types.fullName expression.Type.ErasedType

let private isString e = typeName e = Some "System.String"
let private isInt e = typeName e = Some "System.Int32"

let private stringRule id name (arguments: IFSharpExpr list -> bool) =
    rule id {
        onTyped (fun (c: Context<IFSharpExprCall>) ->
            let callee = c.Node.Member
            let assembly = callee.Assembly.SimpleName

            if
                (assembly = "System.Runtime" || assembly = "netstandard")
                && callee.TryFullName = Some $"System.String.{name}"
                && arguments c.Node.Args
            then
                c.Report
                    $"The usage of String.{name} with a single string argument is discouraged. Signal your intention explicitly by calling an overload.")
    }

let private single =
    function
    | [ s ] -> isString s
    | _ -> false

let private withPositions =
    function
    | [ s ] -> isString s
    | [ s; i ] -> isString s && isInt i
    | [ s; i; j ] -> isString s && isInt i && isInt j
    | _ -> false

[<AnalyzerExport>]
let register () =
    analyzer
        [
            stringRule "GRA-STRING-001" "EndsWith" single
            stringRule "GRA-STRING-002" "StartsWith" single
            stringRule "GRA-STRING-003" "IndexOf" withPositions
            stringRule "GRA-STRING-004" "LastIndexOf" withPositions
        ]
