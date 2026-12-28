// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;

namespace Ore.Content.Catalogs;

/// <summary>The definitions of one kind, as references find them.</summary>
internal interface IDefinitionSet
{
    /// <summary>The type of the definitions.</summary>
    Type Kind { get; }

    string Folder { get; }

    /// <summary>What to say of an id that has no definition.</summary>
    string Deny(DefinitionId id) => $"The folder '{Folder}' has no definition with the id '{id}'.";

    bool TryGet(DefinitionId id, [NotNullWhen(true)] out IDefinition? definition);

    /// <summary>Finds a definition by an id from a save, which may be a former one.</summary>
    bool TryGetSaved(DefinitionId id, [NotNullWhen(true)] out IDefinition? definition) => TryGet(id, out definition);

    /// <summary>Whether a problem already reported may be why an id has no definition: its definition failed, or a file
    /// of the folder could not be read.</summary>
    bool IsExplained(DefinitionId id);
}
