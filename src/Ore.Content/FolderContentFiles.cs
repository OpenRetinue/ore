// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;

namespace Ore.Content;

/// <summary>The files of a folder on disk as content files, for a game whose content is in no archive and no pack of an engine. A path is relative to that folder, such as
/// <c>talks/smith.yarn</c>, and written with slashes. Their text is UTF-8.</summary>
/// <remarks>Hidden files and folders are not listed. A path that leads out of the folder finds nothing, but a link inside it is followed.</remarks>
/// <param name="root">The folder. If it is relative, it starts at the working directory of the moment.</param>
public sealed class FolderContentFiles(string root) : IContentFiles
{
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly EnumerationOptions AtAnyDepth = new() { RecurseSubdirectories = true, IgnoreInaccessible = false };

    // It ends with a separator, so that a folder beside it whose name begins with the same letters is outside.
    private readonly string _root = Path.GetFullPath(Path.GetFullPath(root) + Path.DirectorySeparatorChar);

    /// <inheritdoc />
    public bool Exists(string path) => File.Exists(FindInside(path));

    /// <inheritdoc />
    public string ReadText(string path)
    {
        string full = FindInside(path) ?? throw new FileNotFoundException($"'{path}' leads out of the folder of the content.", path);
        try
        {
            return File.ReadAllText(full, Strict);
        }
        catch (DecoderFallbackException error)
        {
            throw new IOException($"{path} is not UTF-8.", error);
        }
    }

    /// <inheritdoc />
    public IEnumerable<string> List(string folder) =>
        FindInside(folder) is { } full && Directory.Exists(full)
            ? [.. Directory.EnumerateFiles(full, "*", AtAnyDepth).Select(file => Path.GetRelativePath(_root, file).Replace(Path.DirectorySeparatorChar, '/')).Order(StringComparer.Ordinal)]
            : [];

    private string? FindInside(string path)
    {
        string full = Path.GetFullPath(Path.Combine(_root, path));
        return (full + Path.DirectorySeparatorChar).StartsWith(_root, StringComparison.Ordinal) ? full : null;
    }
}
