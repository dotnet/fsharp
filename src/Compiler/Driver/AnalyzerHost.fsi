// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

module internal FSharp.Compiler.AnalyzerHost

open System.Threading
open FSharp.Compiler.CompilerConfig
open FSharp.Compiler.CompilerImports
open FSharp.Compiler.NameResolution
open FSharp.Compiler.Syntax
open FSharp.Compiler.TcGlobals
open FSharp.Compiler.Text
open FSharp.Compiler.TypedTree

/// The diagnostic IDs that the analyzer assembly at the path declares, or none if it fails to load.
val declaredIds: path: string -> string list

/// Reports each analyzer of tcConfig.analyzerPaths that cannot load as warning FS3932, once per project.
val validate: tcConfig: TcConfig -> unit

val readSource: tcConfig: TcConfig -> fileName: string -> Lazy<ISourceText>

type AnalyzedFile =
    { Input: ParsedInput
      Source: Lazy<ISourceText>
      Typed: Lazy<AnalyzerProjection.FileData option>
      Declarations: Lazy<AnalyzerProjection.DeclarationData option> }

val captured: sink: TcResultsSinkImpl -> unit -> TcSymbolUseData seq * OpenDeclaration[]

/// None for an implementation file without typed contents.
val typed:
    tcGlobals: TcGlobals * tcImports: TcImports * ccu: CcuThunk * ccuSig: ModuleOrNamespaceType ->
        input: ParsedInput ->
        implFile: CheckedImplFile option ->
        captured: (unit -> TcSymbolUseData seq * OpenDeclaration[]) ->
            Lazy<AnalyzerProjection.FileData option>

val declarations:
    environment: TcGlobals * TcImports * CcuThunk * ModuleOrNamespaceType ->
        input: ParsedInput ->
        signature: ModuleOrNamespaceType option ->
        generatedAttributes: (CancellationToken -> range list) ->
            Lazy<AnalyzerProjection.DeclarationData option>

val checkedFile:
    environment: TcGlobals * TcImports * CcuThunk * ModuleOrNamespaceType ->
        input: ParsedInput ->
        source: Lazy<ISourceText> ->
        implFile: CheckedImplFile option ->
        ownSignature: ModuleOrNamespaceType option ->
        capture: (unit -> TcSymbolUseData seq * OpenDeclaration[]) ->
            AnalyzedFile

/// True when a subscription needs checked file contents retained for lazy navigation.
val needsTypedFiles: tcConfig: TcConfig -> fileName: string -> bool

val needsDeclarations: tcConfig: TcConfig -> fileName: string -> bool

val needsGeneratedAttributes: tcConfig: TcConfig -> bool

/// Runs file, signature and project callbacks with shared, demand-created views.
/// Analyzers that cannot load are skipped; a failing rule is reported as AD0001 and skipped for the file.
val run:
    tcConfig: TcConfig ->
    tcGlobals: TcGlobals * tcImports: TcImports * ccu: CcuThunk * ccuSig: ModuleOrNamespaceType ->
        files: AnalyzedFile list ->
        ct: CancellationToken ->
            unit

/// Analyzes only this file and its partial exported signature, without running whole-project callbacks.
val runFile:
    tcConfig: TcConfig ->
    environment: TcGlobals * TcImports * CcuThunk * ModuleOrNamespaceType ->
        input: ParsedInput ->
        source: ISourceText ->
        implFile: CheckedImplFile option ->
        ownSignature: ModuleOrNamespaceType ->
        sink: TcResultsSinkImpl ->
        ct: CancellationToken ->
            unit

/// Analysis of a closed compilation. Captures symbol uses only for checked-file or full-project callbacks.
[<Sealed>]
type CompilationAnalysis =
    new: tcConfig: TcConfig * tcGlobals: TcGlobals * inputs: ParsedInput list -> CompilationAnalysis

    member SinkOf: input: ParsedInput -> TcResultsSink

    member Run:
        tcImports: TcImports *
        tcState: ParseAndCheckInputs.TcState *
        implFiles: CheckedImplFile list *
        ct: CancellationToken ->
            unit
