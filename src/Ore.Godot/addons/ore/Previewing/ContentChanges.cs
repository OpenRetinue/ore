// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System.Collections.Generic;

namespace Ore.Godot;

/// <summary>The files of the content, and the scripts, scenes and shaders of Godot, that differ from those that the game has taken last, by their whole paths, for <see cref="ScenePreviewOptions.Restart"/>.</summary>
/// <param name="Changed">Those that were written again.</param>
/// <param name="Added">Those that are new.</param>
/// <param name="Removed">Those that are gone.</param>
public sealed record ContentChanges(IReadOnlyList<string> Changed, IReadOnlyList<string> Added, IReadOnlyList<string> Removed)
{
    /// <summary>Whether no file differs, so that only a fresh world is needed.</summary>
    public bool IsEmpty => Changed.Count + Added.Count + Removed.Count == 0;
}
