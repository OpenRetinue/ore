// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Godot.Tests;

internal sealed class MemoryContentFiles : Dictionary<string, string>, IContentFiles
{
    public bool Exists(string path) => ContainsKey(path);

    public string ReadText(string path) => this[path];

    public IEnumerable<string> List(string folder) => Keys.Where(path => path.StartsWith(folder.TrimEnd('/') + "/", StringComparison.Ordinal));
}
