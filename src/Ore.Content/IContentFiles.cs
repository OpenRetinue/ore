// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content;

/// <summary>Where content is read from. The host implements it over its own file access. A load asks it on several threads at once.</summary>
public interface IContentFiles
{
    /// <exception cref="IOException">It cannot be told.</exception>
    bool Exists(string path);

    /// <summary>The text of a file, without a byte order mark.</summary>
    /// <exception cref="IOException">The file cannot be read.</exception>
    string ReadText(string path);

    /// <summary>The paths of the files in <paramref name="folder"/>, at any depth and in any order; none when there is
    /// no such folder.</summary>
    /// <exception cref="IOException">The folder cannot be listed.</exception>
    IEnumerable<string> List(string folder);
}
