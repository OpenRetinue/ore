// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Ore.Architecture.Tests;

[TestClass]
public sealed partial class ModuleDependencyTests
{
    private const string Host = "Ore.Godot";

    private static readonly Dictionary<string, string[]> AllowedModules = new()
    {
        ["Ore.Content"] = [],
        ["Ore.Physics"] = [],
        ["Ore.Physics.Bepu"] = ["Ore.Physics"],
        ["Ore.Navigation"] = [],
        ["Ore.Navigation.DotRecast"] = ["Ore.Navigation"],
        ["Ore.Characters"] = ["Ore.Content"],
        ["Ore.Simulation"] = ["Ore.Characters", "Ore.Content", "Ore.Navigation", "Ore.Physics"],
        ["Ore.AI"] = ["Ore.Characters", "Ore.Content", "Ore.Navigation", "Ore.Physics", "Ore.Simulation"],
        ["Ore.Dialogue"] = ["Ore.Content", "Ore.Navigation", "Ore.Simulation"],
        ["Ore.Dialogue.YarnSpinner"] = ["Ore.Content", "Ore.Dialogue", "Ore.Simulation"],
        ["Ore.Dialogue.YarnSpinner.Compiler"] = ["Ore.Content", "Ore.Dialogue", "Ore.Dialogue.YarnSpinner", "Ore.Simulation"],
        ["Ore.Narrative"] = ["Ore.Content", "Ore.Simulation"],
        ["Ore.Presentation"] = ["Ore.AI", "Ore.Characters", "Ore.Content", "Ore.Dialogue", "Ore.Narrative", "Ore.Navigation", "Ore.Simulation"],
        [Host] =
        [
            "Ore.AI", "Ore.Characters", "Ore.Content", "Ore.Dialogue", "Ore.Narrative", "Ore.Navigation", "Ore.Physics", "Ore.Presentation",
            "Ore.Simulation",
        ],
    };

    // Packages each module below the host may reference, with the reason they were chosen.
    private static readonly Dictionary<string, string[]> AllowedPackages = new()
    {
        // Rigid bodies, collision and spatial queries in pure C#; Apache-2.0, maintained.
        ["Ore.Physics.Bepu"] = ["BepuPhysics"],

        // Recast and Detour in C#, the navigation mesh library most engines use; Zlib, maintained.
        ["Ore.Navigation.DotRecast"] = ["DotRecast.Recast", "DotRecast.Detour"],

        // The language for written talks that most engines have, with editors and tools for writers; MIT, maintained.
        ["Ore.Dialogue.YarnSpinner"] = ["YarnSpinner"],

        // Its compiler, apart from it so that a game can leave it out; MIT, with packages under BSD-3-Clause, MIT and Apache-2.0.
        ["Ore.Dialogue.YarnSpinner.Compiler"] = ["YarnSpinner", "YarnSpinner.Compiler"],

        // ILogger, the standard interface for logs in .NET, so a game chooses where they go; MIT, part of .NET.
        ["Ore.Simulation"] = ["Microsoft.Extensions.Logging.Abstractions"],
    };

    // Packages whose types are part of a module's public API, so whatever uses the module needs them too.
    // Analyzers that any module may run in its build. Only with PrivateAssets="all", so that they never reach a game.
    private static readonly string[] AnalyzerPackages = ["Microsoft.CodeAnalysis.BannedApiAnalyzers"];

    private static readonly Dictionary<string, string[]> PublicPackages = new()
    {
        // A game gives the world an ILogger.
        ["Ore.Simulation"] = ["Microsoft.Extensions.Logging.Abstractions"],
    };

    private static readonly string[] CodeFolders = ["src", "tests", "examples", "benchmarks", "tools"];

    private static readonly string SourceDirectory = FindSourceDirectory();

    private static readonly ConcurrentDictionary<(string Module, string Options), Lazy<Task<string>>> Evaluations = new();

    public static IEnumerable<string> Modules => AllowedModules.Keys;

    public static IEnumerable<string> ModulesBelowHost => AllowedModules.Keys.Where(module => module != Host);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void EveryProjectInSourceIsInTheModuleMap()
    {
        var projects = Directory.EnumerateFiles(SourceDirectory, "*.csproj", SearchOption.AllDirectories)
            .Select(path => Path.GetFileNameWithoutExtension(path));

        Assert.AreSequenceEqual(AllowedModules.Keys.Order(), projects.Order());
    }

    [TestMethod]
    [TestCategory("Slow")]
    [DynamicData(nameof(Modules))]
    public async Task ModuleReferencesOnlyTheModulesInTheMap(string module)
    {
        using var evaluation = await EvaluateAsync(module);

        var forbidden = ReferencedModules(evaluation).Except(AllowedModules[module]);

        Assert.IsEmpty(forbidden, $"{module} may not reference: {string.Join(", ", forbidden)}");
        Assert.AreEqual(
            "true",
            evaluation.RootElement.GetProperty("Properties").GetProperty("DisableTransitiveProjectReferences").GetString(),
            $"{module} must not see modules it does not declare");
    }

    [TestMethod]
    [TestCategory("Slow")]
    [DynamicData(nameof(ModulesBelowHost))]
    public async Task ModuleBelowTheHostReferencesNoGameEngine(string module)
    {
        using var evaluation = await EvaluateAsync(module);

        var analyzers = evaluation.RootElement.GetProperty("Items").GetProperty("PackageReference").EnumerateArray()
            .Where(package => package.TryGetProperty("PrivateAssets", out var assets) && assets.GetString() == "all")
            .Select(package => package.GetProperty("Identity").GetString()!)
            .Intersect(AnalyzerPackages, StringComparer.OrdinalIgnoreCase);
        var forbidden = Items(evaluation, "PackageReference")
            .Except(AllowedPackages.GetValueOrDefault(module, []).Concat(analyzers), StringComparer.OrdinalIgnoreCase)
            .Concat(Items(evaluation, "Reference"));

        Assert.IsEmpty(forbidden, $"{module} may not reference: {string.Join(", ", forbidden)}");
    }

    [TestMethod]
    [TestCategory("Slow")]
    [DynamicData(nameof(ModulesBelowHost))]
    public async Task ModuleBelowTheHostPassesOnOnlyItsPublicPackages(string module)
    {
        using var evaluation = await EvaluateAsync(module);

        var exposed = evaluation.RootElement.GetProperty("Items").GetProperty("PackageReference").EnumerateArray()
            .Where(package => !package.TryGetProperty("PrivateAssets", out var assets) || assets.GetString() is not ("compile" or "all"))
            .Select(package => package.GetProperty("Identity").GetString()!);

        Assert.AreSequenceEqual(
            PublicPackages.GetValueOrDefault(module, []).Order(),
            exposed.Order(),
            $"{module} must set PrivateAssets on every package but its public ones");
    }

    // Godot writes a missing one into each copy of the add-on, which is then no longer as it was handed out.
    [TestMethod]
    public void EveryScriptOfTheAddonHasTheIdThatGodotKeeps()
    {
        string addon = Path.Combine(SourceDirectory, "Ore.Godot", "addons", "ore");

        var missing = Directory.EnumerateFiles(addon, "*.cs", SearchOption.AllDirectories)
            .Where(static script => !File.Exists(script + ".uid"))
            .Select(script => Path.GetRelativePath(addon, script));

        Assert.IsEmpty(missing, $"Run godot --headless --import --path tests/Ore.Godot.Tests and commit the .uid files of: {string.Join(", ", missing)}");
    }

    [GeneratedRegex(@"^[A-Za-z0-9._-]+$")]
    private static partial Regex PlainName();

    [TestMethod]
    public void EveryFileHasAPlainName()
    {
        string root = Path.GetDirectoryName(SourceDirectory)!;
        HashSet<string> ignored = [.. File.ReadLines(Path.Combine(root, ".gitignore")).Where(static line => line.EndsWith('/')).Select(static line => line.TrimEnd('/'))];
        string[][] files = [.. CodeFolders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*", SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar))
            .Where(parts => !parts.Any(ignored.Contains))];

        Assert.IsGreaterThan(500, files.Length, "The scan finds the files.");
        string[] others = [.. files.Where(static parts => !parts.All(PlainName().IsMatch)).Select(static parts => string.Join('/', parts))];
        Assert.IsEmpty(others, $"Only letters, digits, '.', '-' and '_' may be in a name: {string.Join(", ", others)}");
    }

    [TestMethod]
    public void RulesKnowNoFurtherMechanisms()
    {
        var simulation = Path.Combine(SourceDirectory, "Ore.Simulation");
        var known = Directory.EnumerateFiles(simulation, "*.cs").Concat(Directory.EnumerateFiles(Path.Combine(simulation, "Rules"), "*.cs"))
            .SelectMany(File.ReadLines)
            .Where(line => line.StartsWith("using Ore.Simulation.", StringComparison.Ordinal))
            .Select(line => line["using Ore.Simulation.".Length..].TrimEnd(';'))
            .Distinct();

        var further = known.Except(KernelFolders.Names);

        Assert.IsEmpty(further, $"These should use the public points of the simulation, as Ore.Narrative does: {string.Join(", ", further)}");
    }

    [TestMethod]
    [TestCategory("Slow")]
    public async Task ModulesAreOptimizedInAnExportedGame()
    {
        using var evaluation = await EvaluateAsync("Ore.Simulation", "-p:Configuration=ExportRelease");

        Assert.AreEqual(
            "true", evaluation.RootElement.GetProperty("Properties").GetProperty("Optimize").GetString());
    }

    private static string[] ReferencedModules(JsonDocument evaluation) =>
        [.. Items(evaluation, "ProjectReference").Select(reference => Path.GetFileNameWithoutExtension(reference))];

    private static string[] Items(JsonDocument evaluation, string type) =>
        [.. evaluation.RootElement.GetProperty("Items").GetProperty(type).EnumerateArray()
            .Select(item => item.GetProperty("Identity").GetString()!)];

    // MSBuild evaluates the project so that references added by an SDK or a shared props file are seen too. One evaluation serves every test.
    private async Task<JsonDocument> EvaluateAsync(string module, params string[] options)
    {
        var output = await Evaluations.GetOrAdd(
            (module, string.Join(' ', options)),
            key => new Lazy<Task<string>>(() => RunMsbuildAsync(module, options, TestContext.CancellationToken))).Value;
        return JsonDocument.Parse(output);
    }

    private static async Task<string> RunMsbuildAsync(string module, string[] options, CancellationToken cancellation)
    {
        var project = Path.Combine(SourceDirectory, module, $"{module}.csproj");
        var startInfo = new ProcessStartInfo("dotnet")
        {
            ArgumentList =
            {
                "msbuild",
                project,
                "-getItem:ProjectReference,PackageReference,Reference",
                "-getProperty:DisableTransitiveProjectReferences,Optimize",
            },
            RedirectStandardOutput = true,
        };
        foreach (var option in options)
        {
            startInfo.ArgumentList.Add(option);
        }

        using var process = Process.Start(startInfo)!;
        var output = await process.StandardOutput.ReadToEndAsync(cancellation);
        await process.WaitForExitAsync(cancellation);

        Assert.AreEqual(0, process.ExitCode, output);
        return output;
    }

    private static string FindSourceDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Ore.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("Ore.slnx was not found above the tests.");
        }

        return Path.Combine(directory.FullName, "src");
    }
}
