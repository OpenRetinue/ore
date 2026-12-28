// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>Asks through <see cref="ItemModifiers.Change"/> for an item that exists to have another rarity and other modifiers. It stays the same item in the same place, and keeps all else.
/// A rule of the item, of whoever holds it or of the world can refuse it.</summary>
/// <param name="Item">The item, held, worn or on the ground.</param>
/// <param name="Made">What it is made with from then on. A modifier that it has already with the same numbers goes on as it is.</param>
public readonly record struct ChangeMadeItem(EntityId Item, MadeItem Made)
{
    /// <summary>Who does it, or the default for nobody.</summary>
    public EntityId By { get; init; }

    /// <summary>A name of the game for why, or the default.</summary>
    public DefinitionId Cause { get; init; }

    /// <summary>Why it cannot be, found out while the change was worked out.</summary>
    internal Refusal? Why { get; init; }

    /// <summary>Whether it was worked out from <see cref="Before"/>, so that it does not hold for an item that has changed meanwhile.</summary>
    internal bool FollowsBefore { get; init; }

    internal MadeItem? Before { get; init; }
}

/// <summary>Told to an item and to whoever holds it when it was made anew.</summary>
/// <param name="Item">The item.</param>
/// <param name="Holder">Who holds it, or the default for one on the ground.</param>
/// <param name="Before">What it was made with before, or null for nothing.</param>
/// <param name="After">What it is made with now.</param>
/// <param name="By">Who did it, or the default for nobody.</param>
/// <param name="Cause">As <see cref="ChangeMadeItem.Cause"/>.</param>
public readonly record struct MadeItemChanged(EntityId Item, EntityId Holder, MadeItem? Before, MadeItem After, EntityId By, DefinitionId Cause)
{
    internal IReadOnlyList<(EntityId Item, EntityId Holder, GridCell? Cell)> Cells { get; init; } = [];

    // Filled when it is applied, and told then.
    internal List<EntityId> NewRules { get; init; } = [];
}
