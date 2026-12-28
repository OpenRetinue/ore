// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;

namespace Ore.Content;

/// <summary>The files of a game together with those of its mods. The path of a file of a mod begins with the name of the mod, such as
/// <c>my_mod:levels/cave.json</c>, so a problem in it names the mod. What it defines has ids that begin so too, such as <c>my_mod:sword</c>.</summary>
/// <param name="game">The files of the game itself, whose paths and ids have no source.</param>
/// <param name="version">The version of the game, for saves.</param>
public sealed class ContentSources(IContentFiles game, string? version = null) : IContentFiles
{
    private readonly IContentFiles _game = game ?? throw new ArgumentNullException(nameof(game));
    private readonly List<(string Name, IContentFiles Files, string? Version)> _mods = [];

    /// <summary>The names of the mods, in the order in which they were added.</summary>
    public IEnumerable<string> Names => _mods.Select(static mod => mod.Name);

    /// <summary>The game itself and then its mods, in the order in which they were added.</summary>
    public IReadOnlyList<ContentSource> All => [new(null, version), .. _mods.Select(static mod => new ContentSource(mod.Name, mod.Version))];

    /// <summary>Adds the files of a mod.</summary>
    /// <param name="name">The name of the mod: a letter, and then letters, digits and underscores. It is compared without regard to case.</param>
    /// <param name="files">Its files, with paths as the game has them, such as <c>levels/cave.json</c>.</param>
    /// <param name="version">Its version, for saves.</param>
    /// <returns>The same sources.</returns>
    /// <exception cref="ArgumentException">The name cannot be that of a source, or another mod has it.</exception>
    public ContentSources Add(string name, IContentFiles files, string? version = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(files);
        if (!FormulaVariables.IsName(name) || name[0] == '_' || IsEngine(name))
        {
            throw new ArgumentException($"'{name}' cannot be the name of a mod. It needs a letter, and then letters, digits and underscores, and is not 'ore'.", nameof(name));
        }
        if (Find(name) is not null)
        {
            throw new ArgumentException($"There are two mods with the name '{name}'.", nameof(name));
        }
        _mods.Add((name, files, version));
        return this;
    }

    /// <inheritdoc />
    public bool Exists(string path)
    {
        (IContentFiles files, string inside) = Locate(path);
        return files.Exists(inside);
    }

    /// <inheritdoc />
    public string ReadText(string path)
    {
        (IContentFiles files, string inside) = Locate(path);
        return files.ReadText(inside);
    }

    /// <inheritdoc />
    public IEnumerable<string> List(string folder) =>
        _game.List(folder).Concat(_mods.SelectMany(mod => mod.Files.List(folder).Select(path => $"{mod.Name}:{path}")));

    /// <summary>The mod that a file below a folder belongs to, or null for a file of the game.</summary>
    /// <param name="path">The path, as <see cref="List"/> gives it.</param>
    /// <param name="folder">The folder that was listed.</param>
    public static string? SourceOf(string path, string folder)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(folder);
        string start = folder.TrimEnd('/') + "/";
        return !path.StartsWith(start, StringComparison.Ordinal) && path.IndexOf(':', StringComparison.Ordinal) is > 0 and int colon
            && path.AsSpan(colon + 1).StartsWith(start, StringComparison.Ordinal) ? path[..colon] : null;
    }

    private (IContentFiles Files, string Path) Locate(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.IndexOf(':', StringComparison.Ordinal) is > 0 and int colon && Find(path[..colon]) is { } files ? (files, path[(colon + 1)..]) : (_game, path);
    }

    private IContentFiles? Find(string name) => _mods.Find(mod => string.Equals(mod.Name, name, StringComparison.OrdinalIgnoreCase)).Files;

    private static bool IsEngine(string name) => string.Equals(name, "ore", StringComparison.OrdinalIgnoreCase);
}
