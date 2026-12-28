// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Definitions;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Items that something uses up each time, such as an arrow for a shot, as content writes it in <c>takes</c>.</summary>
public sealed record ItemCost
{
    /// <summary>The id of an item, or a mark for any item that has it.</summary>
    public required DefinitionReference<ItemName> What { get; init; }

    /// <summary>How many, rounded to a whole number. It reads the user. With 0 or less it takes none.</summary>
    public Formula Count { get; init; } = Formula.FromNumber(1);

    /// <summary>Whose items they are. Whoever is in no group has none of a group.</summary>
    public ItemPayer Of { get; init; }

    /// <summary>Whether what is worn counts too, such as arrows in a quiver.</summary>
    public bool Worn { get; init; }

    /// <summary>What it asks for, for <see cref="WorldView.PlanTake"/>.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who pays, or whose group does.</param>
    /// <param name="count">What <see cref="Count"/> gives.</param>
    public ItemTake For(WorldView world, EntityId user, float count)
    {
        ArgumentNullException.ThrowIfNull(world);
        EntityId from = Of == ItemPayer.User ? user : world.TryGetGroup(user, out EntityId group) ? group : default;
        return new(What.Id, (int)MathF.Round(count), from) { TakesWorn = Worn };
    }
}

/// <summary>Who gives the items of an <see cref="ItemCost"/>.</summary>
public enum ItemPayer
{
    /// <summary>Whoever uses the ability, from what they carry themselves.</summary>
    User,

    /// <summary>All in the group of the user, the user before the others.</summary>
    Group,
}
