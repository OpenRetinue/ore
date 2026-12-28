// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.RegularExpressions;

namespace Ore.Architecture.Tests;

/// <summary>The examples of docs/programming are parts of tests, so that they compile and run.</summary>
[TestClass]
public sealed partial class ProgrammingPagesTests
{
    [GeneratedRegex(@"^```(?:csharp|json)\n(.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Example();

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex EmptyLine();

    [TestMethod]
    public void EveryExampleIsPartOfATest()
    {
        string root = RefusalKindsPageTests.FindRoot();
        string[] sources =
        [
            .. Directory.EnumerateFiles(Path.Combine(root, "tests", "Ore.Narrative.Tests", "ProgrammingPages"), "*", SearchOption.AllDirectories)
                .Append(Path.Combine(root, "tests", "Ore.Godot.Tests", "GodotPageTests.cs"))
                .Append(Path.Combine(root, "tests", "Ore.Godot.Tests", "Game.cs"))
                .Append(Path.Combine(root, "examples", "DemoGame", "GameRules.cs"))
                .Select(file => WithoutIndents(File.ReadAllText(file))),
        ];
        (string Page, string Part)[] parts =
        [
            .. Directory.EnumerateFiles(Path.Combine(root, "docs", "programming"), "*.md")
                .SelectMany(page => Example().Matches(File.ReadAllText(page))
                    .SelectMany(match => EmptyLine().Split(match.Groups[1].Value))
                    .Select(part => (Path.GetFileName(page), WithoutIndents(part)))),
        ];

        Assert.IsGreaterThan(15, parts.Length, "The scan finds the examples.");
        string[] missing = [.. parts.Where(part => !sources.Any(source => Has(source, part.Part))).Select(part => $"{part.Page}:\n{part.Part}")];
        Assert.IsEmpty(missing, $"These examples differ from the tests:\n{string.Join("\n\n", missing)}");
    }

    [GeneratedRegex(@"public (?:static )?[\w<>?, ]+ (?<name>Add\w+)(?:<T>)?\(\s*this GameSetup ")]
    private static partial Regex SetupCall();

    [TestMethod]
    public void EveryCallOfTheSetupIsOnItsPage()
    {
        string root = RefusalKindsPageTests.FindRoot();
        string[] calls = [.. Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => SetupCall().Matches(File.ReadAllText(file))).Select(static match => match.Groups["name"].Value).Distinct()];
        string page = File.ReadAllText(Path.Combine(root, "docs", "programming", "setup.md"));

        Assert.IsGreaterThan(40, calls.Length, "The scan finds the calls.");
        Assert.IsEmpty(calls.Where(call => !page.Contains($"`{call}`", StringComparison.Ordinal)));
    }

    // A test may need more namespaces than the page shows.
    private static bool Has(string source, string part) =>
        part.StartsWith("using ", StringComparison.Ordinal) && !part.StartsWith("using (", StringComparison.Ordinal) && part.Split('\n').All(line => line.StartsWith("using ", StringComparison.Ordinal))
            ? part.Split('\n').All(line => source.Contains(line, StringComparison.Ordinal))
            : source.Contains(part, StringComparison.Ordinal);

    private static string WithoutIndents(string text) => string.Join('\n', text.Trim().Split('\n').Select(line => line.Trim()));
}
