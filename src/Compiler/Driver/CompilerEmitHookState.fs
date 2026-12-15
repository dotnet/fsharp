module internal FSharp.Compiler.CompilerEmitHookState

open FSharp.Compiler.CompilerConfig

let resolveCompilerEmitHook (explicitHook: ICompilerEmitHook option) =
    explicitHook |> Option.defaultValue defaultCompilerEmitHook
