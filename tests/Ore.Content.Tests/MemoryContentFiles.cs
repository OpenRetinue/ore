// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Tests;

internal sealed class MemoryContentFiles : IContentFiles
{
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);

    public HashSet<string> Locked { get; } = [];

    public string this[string path]
    {
        set => _files[path] = value;
    }

    public bool Exists(string path) => _files.ContainsKey(path);

    public string ReadText(string path) =>
        Locked.Contains(path) ? throw new IOException("The file is locked.") : _files[path];

    public IEnumerable<string> List(string folder) => Locked.Contains(folder)
        ? throw new IOException("The folder is locked.")
        : _files.Keys.Where(path => path.StartsWith(folder + "/", StringComparison.Ordinal)).Reverse();
}
