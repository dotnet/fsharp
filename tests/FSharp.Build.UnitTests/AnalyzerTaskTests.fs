// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.

namespace FSharp.Build.UnitTests

open System.IO

open Microsoft.Build.Framework
open Microsoft.Build.Utilities
open FSharp.Build
open Xunit

type AnalyzerTaskTests() =

    [<Fact>]
    member _.``Analyzers and their additional files are passed to the compiler``() =
        let analyzer = Path.Combine("a", "One.dll")

        let fsc =
            Fsc(Analyzers = [| TaskItem analyzer :> ITaskItem; TaskItem "Two.dll" |], AdditionalFiles = [| TaskItem "Banned.txt" |])

        let args = fsc.InternalGenerateResponseFileCommands()
        Assert.Contains($"--analyzer:{analyzer}\n--analyzer:Two.dll\n--additionalfile:Banned.txt", args.Replace("\r", ""))

    [<Fact>]
    member _.``Analyzer configs are repeatable compiler inputs preserving spaces``() =
        let config = Path.Combine("a b", "generated.editorconfig")

        let fsc =
            Fsc(AnalyzerConfigFiles = [| TaskItem ".editorconfig" :> ITaskItem; TaskItem config |])

        Assert.Contains(
            $"--analyzerconfig:.editorconfig\n--analyzerconfig:{config}",
            fsc.InternalGenerateResponseFileCommands().Replace("\r", "")
        )

    [<Theory>]
    [<InlineData("C:\\p\\a.fs(3,9): warning TON 618: Use x", "TON 618", "C:\\p\\a.fs", 3, 9, 0, false, "Use x")>]
    [<InlineData("a b.fs(1,2,1,5): typecheck error TON 618: Use x: y", "TON 618", "a b.fs", 1, 2, 5, true, "Use x: y")>]
    [<InlineData("warning A B: Load failed", "A B", "FSC", 0, 0, 0, false, "Load failed")>]
    [<InlineData("a.fs(3,9): warning APP0001: Use x", "APP0001", "a.fs", 3, 9, 0, false, "Use x")>]
    member _.``Analyzer diagnostics keep their full ID in MSBuild``
        (line: string, code: string, file: string, lineNumber: int, column: int, endColumn: int, isError: bool, message: string)
        =
        let engine = MockEngine()
        let fsc = Fsc(BuildEngine = engine)
        fsc.InternalLogEventsFromTextOutput line

        let actual =
            if isError then
                let e = Assert.Single engine.Errors
                e.Code, e.File, e.LineNumber, e.ColumnNumber, e.EndColumnNumber, e.Message
            else
                let w = Assert.Single engine.Warnings
                w.Code, w.File, w.LineNumber, w.ColumnNumber, w.EndColumnNumber, w.Message

        Assert.Equal((code, file, lineNumber, column, endColumn, message), actual)
