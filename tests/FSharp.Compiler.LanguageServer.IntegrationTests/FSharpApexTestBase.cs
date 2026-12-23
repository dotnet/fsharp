// Copyright (c) Microsoft Corporation. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System;
using System.Diagnostics;
using System.Linq;
using Microsoft.Test.Apex;
using Microsoft.Test.Apex.Editor;
using Microsoft.Test.Apex.VisualStudio;
using Microsoft.Test.Apex.VisualStudio.Shell;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using IReadOnlyCollection = System.Collections.Generic.IReadOnlyCollection<string>;

namespace FSharp.Compiler.LanguageServer.IntegrationTests;

/// <summary>
/// Base class for F# LSP integration tests that run inside Visual Studio.
/// Uses Apex to launch the RoslynDev experimental instance, where the locally-built F# VSIX is
/// deployed (build with -deployExtensions), matching FSharp.Editor.Apex.IntegrationTests.
/// </summary>
[TestClass]
public class FSharpApexTestBase : ApexTest
{
    private static readonly VisualStudioHostConfiguration s_configuration = CreateConfiguration();
    internal static VisualStudioHost VsHost = default!;

    private static VisualStudioHostConfiguration CreateConfiguration()
    {
        return new VisualStudioHostConfiguration
        {
            // A fresh hive (e.g. on CI) shows a blocking "Sign in to Visual Studio" dialog, so devenv
            // never registers its DTE and Apex times out waiting for it.
            // Must precede RootSuffix: setting RootSuffix splices "/rootSuffix <hive>" into
            // CommandLineArguments, which a later assignment would overwrite.
            CommandLineArguments = "/NoSigninPrompt",
            RootSuffix = "RoslynDev",
            SkipCodeMarkerInitialization = true,
            EnableUnifiedSettings = true,
            // Automatically dismiss unexpected dialogs (e.g., the file
            // recovery dialog that appears after a crash or forced kill).
            AutomaticallyDismissMessageBoxes = true,
        };
    }

    [TestInitialize]
    public void Initialize()
    {
        if (VsHost?.IsRunning == true)
        {
            return;
        }

        // Previous host may be a zombie (crashed but not disposed).
        // Dispose it before creating a new one.
        try { VsHost?.Stop(); } catch { /* best effort cleanup */ }

        StartVisualStudioHost();
    }

    protected void RestartVisualStudioHost()
    {
        if (VsHost?.IsRunning == true)
        {
            VsHost.Stop();
        }

        StartVisualStudioHost();
    }

    private void StartVisualStudioHost()
    {
        VsHost = Operations.CreateHost<VisualStudioHost>(s_configuration);
        VsHost.Start();
    }

    [TestCleanup]
    public override void TestCleanup()
    {
        try
        {
            if (VsHost?.IsRunning == true)
            {
                if (VsHost.ObjectModel.Solution?.IsOpen == true)
                {
                    // SaveAndClose avoids leaving unsaved recovery files that
                    // trigger a file-recovery dialog on the next VS launch.
                    VsHost.ObjectModel.Solution.SaveAndClose();
                }
            }
        }
        catch (Exception)
        {
            // VS may have crashed — mark the host as dead so Initialize
            // creates a fresh instance for the next test.
            VsHost = null!;
        }

        base.TestCleanup();
    }

    [AssemblyCleanup]
    public static void AssemblyCleanup()
    {
        if (VsHost?.IsRunning == true)
        {
            VsHost?.Stop();
        }
    }

    protected static void SetSemanticClassificationProvider(string provider)
    {
        var settings = VsHost.Get<UnifiedSettingsService>();
        settings.SetValue("fsharp.semanticClassificationProvider", provider);
    }

    protected static void AssertClassification(
        ITextEditorTestExtension editor,
        string text,
        IReadOnlyCollection expectedClassifications,
        int occurrence = 1)
    {
        var classification = WaitForClassification(editor, text, expectedClassifications, occurrence);

        Assert.IsTrue(
            IsExpectedClassification(classification.Name, expectedClassifications),
            $"Expected '{text}' occurrence {occurrence} to have one of classifications " +
            $"[{string.Join(", ", expectedClassifications)}], but got '{classification.Name}'. " +
            $"All classifications: {string.Join(", ", editor.Classification.GetAllClassifications().Select(c => $"{c.Contents}:{c.Name}"))}");
    }

    /// <summary>Checks the current classification, so call it once the document's classifications have arrived.</summary>
    protected static void AssertNotClassification(ITextEditorTestExtension editor, string text, string unexpectedClassification, int occurrence = 1)
    {
        var position = PositionOf(editor.Contents, text, occurrence);
        var classification = editor.Classification.GetClassification(editor.GetPositionFromBufferLocation(position));

        Assert.IsFalse(
            classification is not null && IsExpectedClassification(classification.Name, [unexpectedClassification]),
            $"Expected '{text}' occurrence {occurrence} not to be classified as '{unexpectedClassification}', but got '{classification?.Name}'.");
    }

    private static Classification WaitForClassification(
        ITextEditorTestExtension editor,
        string text,
        IReadOnlyCollection expectedClassifications,
        int occurrence)
    {
        var sw = Stopwatch.StartNew();
        Classification? lastClassification = null;

        while (sw.Elapsed < TimeSpan.FromSeconds(120))
        {
            var position = PositionOf(editor.Contents, text, occurrence);
            lastClassification = editor.Classification.GetClassification(editor.GetPositionFromBufferLocation(position));

            if (lastClassification is not null && IsExpectedClassification(lastClassification.Name, expectedClassifications))
            {
                return lastClassification;
            }

            System.Threading.Thread.Sleep(500);
        }

        Assert.Fail(
            $"Timed out waiting for '{text}' occurrence {occurrence} to have one of classifications " +
            $"[{string.Join(", ", expectedClassifications)}]. Last classification: '{lastClassification?.Name ?? "<none>"}'.");

        throw new InvalidOperationException("Unreachable");
    }

    private static bool IsExpectedClassification(string actualClassification, IReadOnlyCollection expectedClassifications)
    {
        var actualClassificationParts = actualClassification.Split(';');

        return expectedClassifications.Any(expectedClassification =>
            string.Equals(actualClassification, expectedClassification, StringComparison.Ordinal) ||
            actualClassificationParts.Any(part => string.Equals(part, expectedClassification, StringComparison.Ordinal)) ||
            actualClassificationParts.Any(part => string.Equals(part, $"Semantic - {expectedClassification}", StringComparison.Ordinal)) ||
            actualClassification.Contains($"Semantic - {expectedClassification}", StringComparison.Ordinal));
    }

    private static int PositionOf(string contents, string text, int occurrence)
    {
        var start = 0;

        for (var i = 0; i < occurrence; i++)
        {
            var index = contents.IndexOf(text, start, StringComparison.Ordinal);
            Assert.AreNotEqual(-1, index, $"Could not find occurrence {occurrence} of '{text}'.");
            start = index + text.Length;

            if (i == occurrence - 1)
            {
                return index;
            }
        }

        throw new InvalidOperationException("Unreachable");
    }
}
