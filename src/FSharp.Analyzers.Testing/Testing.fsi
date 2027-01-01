// Copyright (c) Microsoft Corporation. All Rights Reserved. See License.txt in the project root for license information.

namespace FSharp.Analyzers.Testing

open FSharp.Analyzers

/// A finding reported by an analyzer or by the compiler.
type Finding =
    {
        Id: string
        Severity: Severity
        Message: string
        /// The relative input file name, or the compiler's location for a project-wide finding.
        File: string
        /// Lines start at one. Columns start at zero.
        Span: SourceSpan
        FixTitles: string list
    }

/// The ordered sources and analyzer inputs of a test library.
type TestProject

[<RequireQualifiedAccess>]
module TestProject =
    /// Creates a project with one file named Source.fs.
    val ofSource: source: string -> TestProject

    /// Creates a project with the given relative file names and texts, in compile order.
    val ofFiles: files: (string * string) list -> TestProject

    /// Adds or replaces an additional analyzer input at a relative file name.
    val withAdditionalFile: name: string -> text: string -> TestProject -> TestProject

    /// Sets the root editorconfig for the project.
    val withEditorConfig: text: string -> TestProject -> TestProject

    /// Appends compiler options such as --warnon:APP0001.
    val withOptions: options: string list -> TestProject -> TestProject

    /// Selects an analyzer by assembly name or the path to its DLL.
    val withAnalyzer: nameOrPath: string -> TestProject -> TestProject

[<AbstractClass; Sealed>]
type Analyzer =
    /// Checks Source.fs and returns all findings, including hidden ones.
    static member Check: source: string -> Finding list

    /// Checks the project and returns all findings, including hidden ones.
    static member Check: project: TestProject -> Finding list

    /// Checks Source.fs against the expected findings in its markup.
    static member Verify: source: string -> unit

    /// Checks analyzer findings, compiler errors and marked compiler warnings against the markup.
    static member Verify: project: TestProject -> unit

    /// Applies fixes to Source.fs and checks the result against the unmarked expected text.
    /// Rejects compiler errors and analyzer failures before, between and after fixes.
    static member VerifyFix: before: string * after: string * ?title: string -> unit

    /// Applies fixes in diagnostic ID order and checks all resulting files against the unmarked expected project.
    /// By default, each finding uses its first fix. Supply a title to select a different fix.
    /// Rejects compiler errors and analyzer failures before, between and after fixes.
    static member VerifyFix: before: TestProject * after: TestProject * ?title: string -> unit
