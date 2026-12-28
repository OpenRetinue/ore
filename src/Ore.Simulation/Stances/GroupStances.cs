// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Stances;

/// <summary>The stances of groups: what they are, and how to change them.</summary>
public sealed class GroupStances
{
    private readonly StateKind<DefinitionId> _own;

    internal GroupStances(StateKind<DefinitionId> own)
    {
        _own = own;
        Set = new SetStanceOperation(this, own);
    }

    /// <summary>Changes the stance of a group, or of one member alone. The rules of the one before end, and those of the new one begin, in the same step.</summary>
    public Operation<SetStance, StanceChanged> Set { get; }

    /// <summary>The stance of a group, or that of a member, which is that of their group unless they have one alone. Null if the group offers none.</summary>
    public StanceDefinition? Find(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        return FindOffered(world, who) is not { } offered ? null
            : (FindOwn(world, who, offered) ?? (world.TryGetGroup(who, out EntityId group) ? FindOwn(world, group, offered) : null) ?? offered.Of[0]).Definition;
    }

    /// <summary>Whether a member has a stance alone, whatever that of their group is.</summary>
    public bool HasOwn(WorldView world, EntityId member)
    {
        ArgumentNullException.ThrowIfNull(world);
        return !world.IsGroup(member) && FindOffered(world, member) is { } offered && FindOwn(world, member, offered) is not null;
    }

    /// <summary>What a group offers, or the group of a member, such as for buttons, or null.</summary>
    public static OffersStances? FindOffered(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Exists(who) || (!world.IsGroup(who) && !world.TryGetGroup(who, out who)))
        {
            return null;
        }
        using RentedList<EntityId> uses = new();
        world.FindStack(who, OffersStancesRule.Stack, uses.List);
        return uses.List.Count > 0 ? (OffersStances)world.GetParameters(uses.List[0]) : null;
    }

    // A member keeps theirs in a group that does not offer it, where it does not count.
    internal DefinitionReference<StanceDefinition>? FindOwn(WorldView world, EntityId who, OffersStances offered) =>
        world.TryGet(who, _own, out DefinitionId id) ? FindIn(offered, id) : null;

    internal static DefinitionReference<StanceDefinition>? FindIn(OffersStances offered, DefinitionId id)
    {
        for (int index = 0; index < offered.Of.Count; index++)
        {
            if (offered.Of[index].Id == id)
            {
                return offered.Of[index];
            }
        }
        return null;
    }
}
