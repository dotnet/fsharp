// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis.Testing;
using Microsoft.VisualStudio.Extensibility.Testing;
using Microsoft.VisualStudio.Shell;
using Xunit;

namespace FSharp.Editor.IntegrationTests;

[IdeSettings(MinVersion = VisualStudioVersion.VS2022, RootSuffix = "RoslynDev")]
public class AnalyzerTests : AbstractIntegrationTest
{
    [IdeFact]
    public async Task AnalyzerFindingIsListedAndItsCodeFixApplies()
    {
        var analyzer = Path.Combine(Path.GetDirectoryName(typeof(AnalyzerTests).Assembly.Location)!, "TestAnalyzer", "FSharp.Editor.IntegrationTests.Analyzer.dll");
        await SolutionExplorer.CreateStandaloneProjectSolutionAsync("Library", "net10.0",
            $@"<Analyzer Include=""{analyzer}"" /><AdditionalFiles Include=""Api.txt"" />", TestToken);
        var api = Path.Combine(await SolutionExplorer.GetDirectoryNameAsync(TestToken), "Library", "Api.txt");
        await SolutionExplorer.OpenFileAsync("Library", "Program.fs", TestToken);
        const string original = "module Program\n\nlet empty = \"\"\n";
        await Editor.SetTextAsync(original, TestToken);
        await Workspace.WaitForProjectSystemAsync(TestToken);

        while (!(await ErrorList.GetErrorCodesAsync(TestToken)).Contains("VSI0001"))
        {
            await Task.Delay(500, TestToken);
        }

        await ErrorList.NavigateToAsync("VSI0001", TestToken);
        var sets = await Editor.InvokeCodeActionListAsync(TestToken);
        var action = Assert.Single(sets.SelectMany(set => set.Actions).Where(action => action.DisplayText == "Use String.Empty"));
        Assert.NotNull(await action.GetPreviewAsync(TestToken));
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(TestToken);
        action.Invoke(TestToken);

        Assert.Contains("let empty = System.String.Empty", await Editor.GetTextAsync(TestToken));
        Assert.Equal("tracked\n", File.ReadAllText(api));

        await Editor.UndoAsync(TestToken);
        Assert.Equal(original, await Editor.GetTextAsync(TestToken));
        Assert.False(File.Exists(api));

        await Editor.PlaceCaretAsync("\"\"", TestToken);
        while (!await Editor.HasCodeFixAsync(TestToken))
        {
            await Task.Delay(500, TestToken);
        }
    }
}
