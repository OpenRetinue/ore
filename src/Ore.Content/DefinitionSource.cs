// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Inheritance;

namespace Ore.Content;

/// <summary>
/// Where a definition was written, and what it inherits from. Nothing is kept for each value: an inherited value keeps
/// its path, so the entry that wrote it is found from the path when there is something to report.
/// </summary>
internal sealed class DefinitionSource(ContentEntry entry, DefinitionId? id)
{
    public ContentEntry Entry { get; } = entry;

    public DefinitionId? Id { get; } = id;

    /// <summary>The ids that it had before, by which a save may know it.</summary>
    public IReadOnlyList<DefinitionId> FormerIds { get; init; } = [];

    public IReadOnlyList<DefinitionSource> Parents { get; set; } = [];

    /// <summary>All that it inherits from, the nearest last.</summary>
    public IReadOnlyList<DefinitionSource> Above { get; set; } = [];

    /// <summary>How its members merge.</summary>
    public MergeMarks? Marks { get; init; }

    /// <summary>The source that wrote a value of the resolved definition: the nearest one that has its path, or that wrote something whole on the way
    /// to it. Null when none has it.</summary>
    public DefinitionSource? WriterOf(string path) =>
        Above.Append(this).LastOrDefault(source => source.Entry.Nearest(path, source.Marks) is var nearest && (nearest.Path == path || nearest.IsWhole));
}
