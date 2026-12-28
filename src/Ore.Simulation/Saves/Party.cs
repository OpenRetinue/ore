// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Definitions;
using Ore.Simulation.State;

namespace Ore.Simulation.Saves;

/// <summary>Those who go from world to world together, by their entities in one world.</summary>
/// <param name="Group">Their group, or the default if they have none.</param>
/// <param name="Members">Who belongs to it, in their order.</param>
public sealed record Party(EntityId Group, IReadOnlyList<EntityId> Members)
{
    /// <summary>What goes along and stands nowhere, such as a shared chest.</summary>
    public IReadOnlyList<EntityId> Things { get; init; } = [];

    /// <summary>All but the group.</summary>
    internal IReadOnlyList<EntityId> Everybody => [.. Members, .. Things];

    /// <summary>The group of somebody with all its members, or they alone. Whom an ability has made, such as a wolf that was called, is left out, since the end of
    /// their time does not last, and so is whoever is <see cref="Transient"/>.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="who">One of them, such as the character of the player.</param>
    public static Party Of(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.TryGetGroup(who, out EntityId group))
        {
            return new(default, [who]);
        }
        List<EntityId> members = [];
        world.FindMembers(group, members);
        members.RemoveAll(member => member != who && (Abilities.AbilityOrigins.IsMade(world, member) || world.IsTransient(member)));
        return new(group, members);
    }
}
