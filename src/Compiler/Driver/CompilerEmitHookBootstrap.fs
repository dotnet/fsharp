module internal FSharp.Compiler.CompilerEmitHookBootstrap

open FSharp.Compiler.CompilerConfig
open FSharp.Compiler.CompilerEmitHookState
open FSharp.Compiler.HotReloadEmitHook

let configureHotReloadEmitHook (tcConfigB: TcConfigBuilder) =
    tcConfigB.compilerEmitHook <- Some hotReloadCompilerEmitHook

let resolveCompilerEmitHookForCompile (tcConfig: TcConfig) =
    resolveCompilerEmitHook tcConfig.compilerEmitHook
