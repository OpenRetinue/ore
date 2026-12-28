// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.RegularExpressions;

namespace Ore.Architecture.Tests;

[TestClass]
public sealed partial class RefusalKindsPageTests
{
    [GeneratedRegex("""Kind = new\("([^"]+)"\)""")]
    private static partial Regex WrittenKind();

    [GeneratedRegex("""Kind = new\((\w+)\.Name\)""")]
    private static partial Regex NamedKind();

    [GeneratedRegex(@"class (\w+)|const string Name = ""([^""]+)""")]
    private static partial Regex ClassOrName();

    [GeneratedRegex("""new\("([a-z]+:[^"]+)"\)""")]
    private static partial Regex ListedKind();

    [TestMethod]
    public void EveryRefusalKindOfTheEngineIsOnItsPage()
    {
        string root = FindRoot();
        string[] files = [.. Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))];
        string[] texts = [.. files.Select(File.ReadAllText)];
        Dictionary<string, string> names = texts.SelectMany(NamesOfRules).ToDictionary();
        HashSet<string> kinds = [.. texts.SelectMany(text => WrittenKind().Matches(text)).Select(match => match.Groups[1].Value)];
        kinds.UnionWith(texts.SelectMany(text => NamedKind().Matches(text)).Select(match => names[match.Groups[1].Value]));
        kinds.UnionWith(files.Where(file => Path.GetFileName(file) is "AbilityReasons.cs" or "ItemRefusals.cs")
            .SelectMany(file => ListedKind().Matches(File.ReadAllText(file))).Select(match => match.Groups[1].Value));
        string page = File.ReadAllText(Path.Combine(root, "docs", "content", "refusals.md"));

        Assert.IsGreaterThan(50, kinds.Count, "The scan finds the kinds of the engine.");
        string[] missing = [.. kinds.Where(kind => !page.Contains($"`{kind}`", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        Assert.IsEmpty(missing, $"docs/content/refusals.md lacks the kinds: {string.Join(", ", missing)}");
    }

    internal static IEnumerable<KeyValuePair<string, string>> NamesOfRules(string text)
    {
        string? current = null;
        foreach (Match match in ClassOrName().Matches(text))
        {
            if (match.Groups[1].Success)
            {
                current = match.Groups[1].Value;
            }
            else if (current is not null)
            {
                yield return new(current, match.Groups[2].Value);
            }
        }
    }

    internal static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Ore.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("Ore.slnx was not found above the tests.");
        }
        return directory.FullName;
    }
}
