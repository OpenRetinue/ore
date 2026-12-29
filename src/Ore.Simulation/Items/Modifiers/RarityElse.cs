// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>What an item gets in place of a rarity that it cannot have. Content writes the id of a rarity alone, or an object.</summary>
[ShortForm("rarity")]
public sealed record RarityElse
{
    /// <summary>The one rarity that takes its place, or null if it is <see cref="Drawn"/>.</summary>
    public DefinitionId? Rarity { get; init; }

    /// <summary>Whether it is drawn as where a loot entry lists no rarities, without those that have given way already.</summary>
    public bool Drawn { get; init; }
}
