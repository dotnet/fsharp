// Copyright (c) Microsoft Corporation.  All Rights Reserved.  See License.txt in the project root for license information.
//
// Apex counterpart of the xUnit/IdeFact test in
// vsintegration/tests/FSharp.Editor.IntegrationTests/AnalyzerTests.cs: a project that passes a
// compiler-hosted F# analyzer to the compiler gets that analyzer's fix in the light bulb.

using System;
using System.IO;
using System.Linq;
using FSharp.Editor.Apex.IntegrationTests.TestFramework;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FSharp.Editor.Apex.IntegrationTests
{
    [TestClass]
    public class AnalyzerTests : FSharpLanguageServiceApexTest
    {
        protected override bool AutomaticallyDismissMessageBoxes => false;

        [RetryTestMethod]
        [Timeout(ShortTimeoutMS)]
        [DeploymentItem(@"TestAnalyzer\FSharp.Editor.IntegrationTests.Analyzer.dll", "TestAnalyzer")]
        [Description("Verify the fix of an F# analyzer finding is offered on the light bulb and applies.")]
        [Owner("fsharptools")]
        [TestCategory("nightly"), TestCategory("Walkthrough")]
        public void AnalyzerFixApplies()
        {
            var analyzer = Path.Combine(
                Path.GetDirectoryName(typeof(AnalyzerTests).Assembly.Location), "TestAnalyzer", "FSharp.Editor.IntegrationTests.Analyzer.dll");
            // Visual Studio does not show an analyzer load failure, so check the file first.
            Assert.IsTrue(File.Exists(analyzer), analyzer);
            // The lab SDK predates Analyzer items, so pass the compiler option that the SDK targets generate from them.
            var project = this.Library.ProjectCreation.CreateFSharpProjectFromSdkTemplate(
                "classlib", "Library", $@"<PropertyGroup><OtherFlags>$(OtherFlags) --analyzer:""{analyzer}""</OtherFlags></PropertyGroup>");
            this.Library.Synchronization.WaitForSolutionCrawler();
            // A document opened before the project reaches the workspace stays in Miscellaneous Files, without light bulbs.
            this.Library.VisualStudio.ObjectModel.Solution.WaitForIntellisenseStage();

            var document = this.Library.OpenProjectFile(project, "Library.fs");
            document.ReplaceAllAndSave("module Library\n\nlet empty = \"\"\n");

            // A refactoring light bulb appears before the check finishes, so wait for the finding first.
            var errorList = this.Library.VisualStudio.ObjectModel.Shell.ErrorList;
            errorList.ShowAllItems();
            Assert.IsTrue(
                this.Library.Synchronization.TryWaitForCondition(
                    () => errorList.AllItems.Any(item => item.Description == "Use String.Empty"),
                    TimeSpan.FromSeconds(120)),
                "The analyzer finding did not reach the Error List. Items: "
                + string.Join("; ", errorList.AllItems.Select(item => $"{item.ErrorLevel} '{item.Description}'")));

            var lightBulb = this.MoveToExpressionAndExpandLightBulb(document, "\"\"");
            var fixes = lightBulb.Actions.Where(action => action.Text == "Use String.Empty").ToList();

            Assert.AreEqual(
                1,
                fixes.Count,
                "Offered actions: " + string.Join(", ", lightBulb.Actions.Select(action => $"'{action.Text}'")));

            fixes[0].Invoke();
            var expected = "module Library\n\nlet empty = System.String.Empty\n";
            this.Library.Synchronization.TryWaitForCondition(
                () => NormalizeSource(document.Contents) == NormalizeSource(expected),
                TimeSpan.FromSeconds(15));

            AssertSourceEquals(expected, document.Contents);
        }
    }
}
