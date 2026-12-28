// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Setup;

namespace Ore.Dialogue.YarnSpinner.Compiler;

/// <summary>Compiles talks that are written in Yarn and checks them against the game.</summary>
public static class YarnCompiler
{
    /// <summary>Adds the talks under a folder to a game. They are compiled and checked when it is built, once nothing is wrong with the rest
    /// of its content.</summary>
    /// <returns>The script for <see cref="ConversationOptions.Script"/>.</returns>
    public static YarnScript AddYarnTalks(this GameSetup setup, string folder = "talks")
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(folder);
        YarnScript script = new(setup.Facts);
        setup.AddLastStep(() =>
        {
            List<ContentProblem> problems = [];
            YarnCompilerOptions options = new() { Names = setup.Facts, Commands = setup.Commands, FindDefinition = setup.Content.Find, DenyDefinition = setup.Content.Deny };
            if (Compile(setup.Files, folder, options, problems) is { } talks)
            {
                script.Load(talks);
            }
            return problems;
        });
        return script;
    }

    /// <summary>Compiles all <c>.yarn</c> files under a folder. They can jump to each other's nodes.</summary>
    /// <param name="files">Where the files are.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="options">What the game has.</param>
    /// <param name="problems">Gets every problem, with its file and line.</param>
    /// <returns>The talks, or null if there is a problem.</returns>
    public static YarnTalks? Compile(IContentFiles files, string folder, YarnCompilerOptions options, ICollection<ContentProblem> problems)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(problems);
        List<ContentProblem> found = [];
        Dictionary<string, string> texts = new(StringComparer.Ordinal);
        string path = folder;
        try
        {
            foreach (string file in files.List(folder).Where(file => file.EndsWith(".yarn", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
            {
                path = file;
                texts.Add(file, files.ReadText(file));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            problems.Add(new ContentProblem { Path = path, Code = ContentErrors.Unreadable, Message = error.Message });
            return null;
        }
        if (texts.Count == 0)
        {
            problems.Add(new ContentProblem { Path = folder, Code = ContentErrors.Missing, Message = "The folder has no talk file." });
            return null;
        }
        YarnTalks? talks = new YarnCompilation(folder, texts, options, found).Run();
        foreach (ContentProblem problem in found.OrderBy(problem => problem.Path, StringComparer.Ordinal).ThenBy(problem => problem.Line))
        {
            problems.Add(problem);
        }
        return found.Count == 0 ? talks : null;
    }
}
