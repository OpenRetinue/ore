// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ore.Architecture.Tests;

[TestClass]
[TestCategory("Slow")]
public sealed class AddonBuildTests
{
    private const string BannedApiAnalyzers = "Microsoft.CodeAnalysis.BannedApiAnalyzers";
    private const string Import = """<Import Project="addons/ore/Ore.Godot.targets" />""";

    private static readonly string Root = FindRoot();
    private static readonly string AddonDirectory = Path.Combine(Root, "src", "Ore.Godot", "addons", "ore");
    private static readonly string GlobalJson = Path.Combine(Root, "global.json");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ProjectWithoutTheImportFailsToBuild()
    {
        var output = await BuildFailingProjectAsync("");

        Assert.Contains("CS1029: #error: 'Import addons/ore/Ore.Godot.targets in the project file.'", output);
    }

    [TestMethod]
    public async Task ProjectThatExcludesTheAddonFromCompilationFailsToBuild()
    {
        var output = await BuildFailingProjectAsync(
            $"""<ItemGroup><Compile Remove="addons/**" /></ItemGroup>{Import}""");

        Assert.Contains("ORE0001: The project does not compile the C# files in addons/ore.", output);
    }

    [TestMethod]
    public async Task ProjectWithoutTheModuleReferencesFailsToBuild()
    {
        var output = await BuildFailingProjectAsync(Import);

        Assert.Contains("ORE0002: The add-on in addons/ore needs more ORE modules. Reference Ore.AI, ", output);
    }

    [TestMethod]
    public async Task ABannedSymbolOfTheGameIsReportedInItsOwnCodeAndNotInTheAddon()
    {
        XDocument packages = XDocument.Load(Path.Combine(Root, "Directory.Packages.props"));
        string version = packages.Descendants("PackageVersion").Single(static package => package.Attribute("Include")!.Value == BannedApiAnalyzers).Attribute("Version")!.Value;
        string output = await BuildFailingProjectAsync(
            $"""
            <PropertyGroup><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup>
            <ItemGroup>
              {Modules()}
              <PackageReference Include="{BannedApiAnalyzers}" Version="{version}" PrivateAssets="all" />
              <AdditionalFiles Include="BannedSymbols.txt" />
            </ItemGroup>
            {Import}
            """,
            ("BannedSymbols.txt", "P:Godot.SceneTree.Paused"),
            ("Pause.cs", "static class Pause { public static bool IsOn(Godot.SceneTree tree) => tree.Paused; }"));

        string[] errors = [.. output.Split('\n').Where(static line => line.Contains(": error ", StringComparison.Ordinal))];
        Assert.IsNotEmpty(errors);
        foreach (string error in errors)
        {
            Assert.Contains("Pause.cs(1,", error);
            Assert.Contains("error RS0030", error);
        }
    }

    [TestMethod]
    public async Task APublishedGameHasTheLicencesOfOreBesideIt()
    {
        (int exitCode, string output, string[] files) = await RunInProjectAsync(["publish", "-c", "Debug", "-o", "published"], ProjectWith($"<ItemGroup>{Modules()}</ItemGroup>{Import}"));

        Assert.AreEqual(0, exitCode, output);
        Assert.Contains(Path.Combine("published", "ORE-LICENSE.txt"), files);
        Assert.Contains(Path.Combine("published", "ORE-THIRD-PARTY-NOTICES.txt"), files);
    }

    [TestMethod]
    [DataRow("getting-started.md")]
    [DataRow("godot.md")]
    public async Task TheProjectAndTheCodeOfAPageBuildWithThePackagesBesideThem(string name)
    {
        string page = await File.ReadAllTextAsync(Path.Combine(Root, "docs", "programming", name), TestContext.CancellationToken);
        string project = BlocksOf(page, "xml").Single().Replace("../ore/", $"{Root}/", StringComparison.Ordinal);

        (int exitCode, string output, string[] files) = await RunInProjectAsync(["build"], project, ("Game.cs", string.Join('\n', BlocksOf(page, "csharp"))));

        Assert.AreEqual(0, exitCode, output);
        Assert.Contains("Microsoft.Extensions.Logging.Abstractions.dll", files.Select(static file => Path.GetFileName(file)));
    }

    private static IEnumerable<string> BlocksOf(string page, string language) =>
        page.Split($"```{language}\n").Skip(1).Select(static rest => rest.Split("```")[0]);

    private static string Modules() =>
        string.Concat(XDocument.Load(Path.Combine(Root, "src", "Ore.Godot", "Ore.Godot.csproj")).Descendants("ProjectReference")
            .Select(static module => $"""<ProjectReference Include="{Path.Combine(Root, "src", "Ore.Godot", module.Attribute("Include")!.Value)}" />"""));

    private async Task<string> BuildFailingProjectAsync(string projectContent, params (string Name, string Text)[] files)
    {
        (int exitCode, string output, _) = await RunInProjectAsync(["build"], ProjectWith(projectContent), files);

        Assert.AreNotEqual(0, exitCode, output);
        return output;
    }

    private static string ProjectWith(string content) =>
        $"""
        <Project Sdk="Godot.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
          </PropertyGroup>
          {content}
        </Project>
        """;

    private async Task<(int ExitCode, string Output, string[] Files)> RunInProjectAsync(string[] command, string project, params (string Name, string Text)[] files)
    {
        var directory = Directory.CreateTempSubdirectory("ore-addon-tests-");
        try
        {
            var addon = directory.CreateSubdirectory("addons/ore");
            foreach (var file in project.Contains("Godot.NET.Sdk", StringComparison.Ordinal) ? Directory.EnumerateFiles(AddonDirectory, "*", SearchOption.AllDirectories) : [])
            {
                string copy = Path.Combine(addon.FullName, Path.GetRelativePath(AddonDirectory, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
            foreach ((string name, string text) in files)
            {
                await File.WriteAllTextAsync(Path.Combine(directory.FullName, name), text, TestContext.CancellationToken);
            }

            File.Copy(GlobalJson, Path.Combine(directory.FullName, "global.json"));
            await File.WriteAllTextAsync(Path.Combine(directory.FullName, "Game.csproj"), project, TestContext.CancellationToken);

            // A build server that outlives the build would keep the output stream open. The modules are built with this project, since builds side by side
            // would write the same files of them.
            var startInfo = new ProcessStartInfo("dotnet", [.. command, "-nodeReuse:false", "-p:UseSharedCompilation=false", "-p:BuildProjectReferences=false"])
            {
                WorkingDirectory = directory.FullName,
                RedirectStandardOutput = true,
            };
            using var process = Process.Start(startInfo)!;
            var output = await process.StandardOutput.ReadToEndAsync(TestContext.CancellationToken);
            await process.WaitForExitAsync(TestContext.CancellationToken);

            return (process.ExitCode, output, [.. Directory.EnumerateFiles(directory.FullName, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(directory.FullName, file))]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Ore.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("Ore.slnx was not found above the tests.");
        }

        return directory.FullName;
    }
}
