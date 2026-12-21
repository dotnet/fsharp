// Copyright (c) Microsoft Corporation. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Test.Apex.VisualStudio.Solution;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FSharp.Compiler.LanguageServer.IntegrationTests;

[TestClass]
public class SemanticHighlightingTests : FSharpApexTestBase
{
    private const string Code = """
        namespace Sample

        module Test =
            let hello name =
                printfn "Hello %s" name
        """;

    [TestMethod]
    [TestCategory("Integration")]
    public void LspSemanticHighlighting_ClassifiesFunctionsLocalsAndPrintfSpecifier()
    {
        SetSemanticClassificationProvider("lsp");
        RestartVisualStudioHost();

        var solution = VsHost.ObjectModel.Solution;
        _ = solution.CreateProject(ProjectLanguage.FSharp, ProjectTemplate.Default);

        var document = VsHost.ObjectModel.WindowManager.ActiveDocumentWindowAsTextEditor;
        var editor = document.Editor;

        editor.Selection.SelectAll();
        editor.KeyboardCommands.Delete();
        editor.Edit.InsertTextInBuffer(Code);

        AssertClassification(editor, "Sample", ["namespace name"]);
        AssertClassification(editor, "Test", ["class name"]);
        AssertClassification(editor, "hello", ["FSharp.Function"]);
        AssertClassification(editor, "name", ["local name"], occurrence: 2);
        AssertClassification(editor, "printfn", ["FSharp.Function"]);
        AssertClassification(editor, "name", ["local name"], occurrence: 3);
        AssertClassification(editor, "%s", ["FSharp.Printf"]);
    }

    [TestMethod]
    [TestCategory("Integration")]
    public void LspSemanticHighlighting_UpdatesClassificationsAfterInPlaceEdits()
    {
        SetSemanticClassificationProvider("lsp");
        RestartVisualStudioHost();

        var solution = VsHost.ObjectModel.Solution;
        _ = solution.CreateProject(ProjectLanguage.FSharp, ProjectTemplate.Default);

        var document = VsHost.ObjectModel.WindowManager.ActiveDocumentWindowAsTextEditor;
        var editor = document.Editor;

        editor.Selection.SelectAll();
        editor.KeyboardCommands.Delete();
        editor.Edit.InsertTextInBuffer(Code);

        AssertClassification(editor, "hello", ["FSharp.Function"]);
        AssertClassification(editor, "%s", ["FSharp.Printf"]);

        editor.Edit.InsertTextInBuffer("\n    let greet person = hello person");

        AssertClassification(editor, "greet", ["FSharp.Function"]);
        AssertClassification(editor, "person", ["local name"], occurrence: 1);
        AssertClassification(editor, "hello", ["FSharp.Function"], occurrence: 2);
        AssertClassification(editor, "person", ["local name"], occurrence: 2);
        AssertClassification(editor, "%s", ["FSharp.Printf"]);
    }
}
