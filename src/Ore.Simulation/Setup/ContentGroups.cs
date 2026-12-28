// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Setup;

internal static class ContentGroups
{
    // The group of an entry, such as a level or a region: the name of its file without .json, or of its folder, below the folder of its kind.
    // That of a mod begins with its name, such as my_mod:cave.
    public static string Of(string path, string folder)
    {
        string source = ContentSources.SourceOf(path, folder) is { } mod ? mod + ":" : "";
        string inside = path[(source.Length + folder.Length + 1)..];
        int end = inside.IndexOf('/', StringComparison.Ordinal);
        return source + (end < 0 ? Path.GetFileNameWithoutExtension(inside) : inside[..end]);
    }
}
