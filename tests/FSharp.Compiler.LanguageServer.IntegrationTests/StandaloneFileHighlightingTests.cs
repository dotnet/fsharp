// Copyright (c) Microsoft Corporation. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.IO;

using Microsoft.Test.Apex.Editor;
using Microsoft.Test.Apex.VisualStudio.Shell;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FSharp.Compiler.LanguageServer.IntegrationTests;

/// <summary>
/// Documents opened outside any project, which the F# LSP server classifies through synthetic projects.
/// </summary>
[TestClass]
public class StandaloneFileHighlightingTests : FSharpApexTestBase
{
    [TestMethod]
    [TestCategory("Integration")]
    public void LspSemanticHighlighting_ClassifiesStandaloneScriptAndItsLoadedFile()
    {
        var directory = CreateDirectory();
        File.WriteAllText(Path.Combine(directory, "Lib.fsx"), """
            module Lib

            type Greeter(name: string) =
                member _.Greet() = "Hello " + name
            """);

        var editor = OpenStandalone(Path.Combine(directory, "Script.fsx"), """
            #load "Lib.fsx"

            let greet name = (Lib.Greeter name).Greet()

            #if INTERACTIVE
            let mode = "interactive"
            #else
            let mode = "compiled"
            #endif
            """);

        AssertClassification(editor, "greet", ["FSharp.Function"]);
        AssertClassification(editor, "Greeter", ["class name"]);
        AssertClassification(editor, "Greet", ["method name"], occurrence: 2);
        AssertClassification(editor, "let mode = \"compiled\"", ["excluded code"]);
        // Scripts define INTERACTIVE, so this branch must stay active.
        AssertNotClassification(editor, "\"interactive\"", "excluded code");
    }

    [TestMethod]
    [TestCategory("Integration")]
    public void LspSemanticHighlighting_ClassifiesLooseSourceFile()
    {
        var editor = OpenStandalone(Path.Combine(CreateDirectory(), "Loose.fs"), """
            module Loose

            let helper x = x + 1
            let result = helper 41
            """);

        AssertClassification(editor, "helper", ["FSharp.Function"], occurrence: 2);
    }

    private static string CreateDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "FSharpLspApex", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>Opens a file outside any project, as File > Open does, with the LSP provider selected.</summary>
    private ITextEditorTestExtension OpenStandalone(string path, string contents)
    {
        File.WriteAllText(path, contents);
        SetSemanticClassificationProvider("lsp");
        RestartVisualStudioHost();

        return VsHost.ObjectModel.WindowManager.OpenDocument<TextEditorDocumentWindowTestExtension>(path).Editor;
    }
}
