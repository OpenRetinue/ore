// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Content.Inheritance;

internal enum DeclarationState
{
    Waiting,
    Walking,
    Read,

    /// <summary>The entry is wrong, or a parent is unknown or in a cycle, so there is nothing to read.</summary>
    Broken,
}

/// <summary>An entry of a folder, or a layer over one, on its way to a definition.</summary>
internal sealed class Declaration(DefinitionSource source, JsonElement body, IReadOnlyList<DefinitionId> parentIds)
{
    public DefinitionSource Source { get; } = source;

    public JsonElement Body { get; } = body;

    /// <summary>The entry as the record is read from it, without what no record has.</summary>
    public ContentEntry Written { get; init; } = source.Entry;

    public IReadOnlyList<DefinitionId> ParentIds { get; } = parentIds;

    public List<Declaration> Parents { get; } = [];

    /// <summary>All above it in the order in which they are laid, so each comes after its own parents.</summary>
    public List<Declaration> Above { get; set; } = [];

    public DeclarationState State { get; set; }

    /// <summary>How many definitions are above it on the longest way.</summary>
    public int Depth { get; set; }

    public bool IsParent { get; set; }

    /// <summary>Whether its entry is of another folder, so that only the body is its own.</summary>
    public bool IsLayer { get; init; }

    /// <summary>Whether it is read from its entry as it stands there.</summary>
    public bool IsWholeEntry => Parents.Count == 0 && !IsLayer;

    /// <summary>The declaration's values over its parents', once it was read. Kept only for a parent.</summary>
    public JsonElement Values { get; set; } = body;

    /// <summary>Whether a parent of it is unknown or leads back to it.</summary>
    public bool IsLost { get; set; }

    /// <summary>The path of what is wrong with the values, reported here or at a parent.</summary>
    public string? Fault { get; set; }

    /// <summary>Whether the values, or those of a parent, could not be read.</summary>
    public bool Failed { get; set; }
}
