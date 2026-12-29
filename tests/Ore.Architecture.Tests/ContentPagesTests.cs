// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.RegularExpressions;

namespace Ore.Architecture.Tests;

[TestClass]
public sealed partial class ContentPagesTests
{
    private static readonly string Root = RefusalKindsPageTests.FindRoot();

    [GeneratedRegex(@"^```.*?^```", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Example();

    [GeneratedRegex(@"\]\((?<path>[^)\s#:]*)(?:#(?<heading>[^)\s]+))?\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"^#+ (?<text>.+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex(@"[^\w\- ]")]
    private static partial Regex NotInAnAnchor();

    [GeneratedRegex("""\b(?:Add(?:Engine)?Rule|RuleDeclaration)(?:<[^>]*>)?\(\s*(?:"(?<name>[^"]+)"|(?<constant>\w+)\.Name)""")]
    private static partial Regex Rule();

    [GeneratedRegex(@"\b[Cc]ommands\.Add\(\s*(?:[\w.]+,\s*)*""(?<name>\w+)""|\bAdd\(commands, names, ""(?<name>\w+)""|const string GiveStatus = ""(?<name>\w+)""")]
    private static partial Regex Command();

    [GeneratedRegex(@"string (?:\w*Folder|folder|path)(?: \{ get; init; \})? = ""(?<name>[a-z_/.]+)""")]
    private static partial Regex Folder();

    [TestMethod]
    public void EveryLinkOfThePagesLeadsToAPageAndAHeading()
    {
        int found = 0;
        List<string> broken = [];
        foreach (string page in Directory.EnumerateFiles(Path.Combine(Root, "docs"), "*.md", SearchOption.AllDirectories)
            .Where(static page => Path.GetFileName(Path.GetDirectoryName(page)) is "content" or "programming" or "development"))
        {
            foreach (Match link in Link().Matches(Example().Replace(File.ReadAllText(page), "")))
            {
                found++;
                string target = link.Groups["path"].Length == 0 ? page : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(page)!, link.Groups["path"].Value));
                bool leads = link.Groups["heading"].Success ? File.Exists(target) && AnchorsOf(target).Contains(link.Groups["heading"].Value) : Path.Exists(target);
                if (!leads)
                {
                    broken.Add($"{Path.GetFileName(page)}: {link.Value[1..]}");
                }
            }
        }

        Assert.IsGreaterThan(300, found, "The scan finds the links.");
        Assert.IsEmpty(broken, $"These links lead nowhere:\n{string.Join('\n', broken)}");
    }

    [TestMethod]
    public void EveryRuleCommandAndFolderOfTheEngineIsOnAPage()
    {
        string[] sources = [.. Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(static file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText)];
        Dictionary<string, string> constants = sources.SelectMany(RefusalKindsPageTests.NamesOfRules).ToDictionary();
        HashSet<string> rules = [.. sources.SelectMany(static source => Rule().Matches(source))
            .Select(match => match.Groups["name"].Success ? match.Groups["name"].Value : constants[match.Groups["constant"].Value])];
        HashSet<string> commands = NamesIn(sources, Command());
        HashSet<string> folders = NamesIn(sources, Folder());
        string pages = string.Concat(Directory.EnumerateFiles(Path.Combine(Root, "docs", "content"), "*.md").Select(File.ReadAllText));

        Assert.IsGreaterThan(100, rules.Count, "The scan finds the rules.");
        Assert.IsGreaterThan(40, commands.Count, "The scan finds the commands.");
        Assert.IsGreaterThan(25, folders.Count, "The scan finds the folders.");
        string[] missing = [.. rules.Concat(commands).Concat(folders).Where(name => !pages.Contains($"`{name}`", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        Assert.IsEmpty(missing, $"docs/content lacks: {string.Join(", ", missing)}");
    }

    [GeneratedRegex(@"`(?:(?<path>[\w./-]+/[\w./-]*|\w[\w-]*\.(?:cs|json|md))|(?<code>[A-Za-z]\w*(?:\.[A-Z]\w*)+|[A-Z][a-z]\w*))`")]
    private static partial Regex NameOnAgentPage();

    [TestMethod]
    public void WhatTheAgentPageOfTheDemoNamesExists()
    {
        string demo = Path.Combine(Root, "examples", "DemoGame");
        string sources = string.Concat(Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(demo, "*.cs*", SearchOption.TopDirectoryOnly)).Select(File.ReadAllText));
        Match[] names = [.. NameOnAgentPage().Matches(File.ReadAllText(Path.Combine(demo, "AGENTS.md"))).Cast<Match>()];

        Assert.IsGreaterThan(12, names.Length, "The scan finds the names.");
        string[] missing = [.. names.Where(name => name.Groups["path"] is { Success: true, Value: string path }
            ? !Path.Exists(Path.Combine(path.StartsWith("docs/", StringComparison.Ordinal) ? Root : demo, path))
            : !name.Groups["code"].Value.Split('.').All(part => Regex.IsMatch(sources, $@"\b{part}\b")))
            .Select(static name => name.Value)];
        Assert.IsEmpty(missing, $"These do not exist: {string.Join(", ", missing)}");
    }

    private static HashSet<string> NamesIn(string[] sources, Regex names) =>
        [.. sources.SelectMany(source => names.Matches(source)).Select(static match => match.Groups["name"].Value)];

    // As GitHub makes them: a heading that stands twice on a page gets a number from its second time on.
    private static HashSet<string> AnchorsOf(string page)
    {
        HashSet<string> anchors = [];
        foreach (Match heading in Heading().Matches(Example().Replace(File.ReadAllText(page), "")))
        {
            string anchor = NotInAnAnchor().Replace(heading.Groups["text"].Value.Trim().ToLowerInvariant(), "").Replace(' ', '-');
            int times = 0;
            while (!anchors.Add(times == 0 ? anchor : $"{anchor}-{times}"))
            {
                times++;
            }
        }
        return anchors;
    }
}
