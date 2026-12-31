// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

/// Loads analyzer assemblies as Roslyn does: in place for the compiler, from shadow copies for IDE hosts.
module internal FSharp.Compiler.AnalyzerLoader

open System
open System.Reflection

val pathComparer: StringComparer

/// Makes this process load analyzers in place, as csc does; for the fsc process only. Other hosts load analyzers
/// from shadow copies that belong to the process, so the original files stay replaceable and a changed directory loads
/// again. Dependencies resolve from the analyzer's directory.
val loadInPlace: unit -> unit

val load: path: string -> Assembly

/// The analyzer, its directory and the DLLs beside it, which the shadow copy includes; a change of any invalidates results.
val dependencies: path: string -> string[]

/// The stamps of the --analyzer:<path> (with its dependencies), --additionalfile:<path> and --analyzerconfig:<path> options among compiler options; paths are relative to directory.
val optionStamps: directory: string -> options: string seq -> System.DateTime seq
