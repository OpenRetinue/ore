// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Parties;

/// <summary>What a game decides about its rosters, for <see cref="RosterRules.AddRoster"/>.</summary>
public sealed record RosterOptions
{
    /// <summary>Why somebody cannot join or leave now, such as since enemies are near or they are dead, or null if they can. It is asked again when somebody leaves who had to
    /// wait.</summary>
    public Func<WorldView, RosterMove, Refusal?> Needs { get; init; } = static (_, _) => null;

    /// <summary>How far from whoever is named somebody may appear who comes out of the reserve, in metres.</summary>
    public float RejoinWithin { get; init; } = 5;
}

/// <summary>Somebody who is to join a group or its reserve, or to leave the group.</summary>
/// <param name="Group">The group.</param>
/// <param name="Who">Who joins or leaves, or the default for somebody who comes out of the reserve, who has only a <see cref="Name"/>.</param>
/// <param name="Joins">Whether they join, also if it is only the reserve.</param>
public readonly record struct RosterMove(EntityId Group, EntityId Who, bool Joins)
{
    /// <summary>The name of whoever comes out of the reserve, and otherwise the default.</summary>
    public DefinitionId Name { get; init; }

    /// <summary>Whether they go into the reserve.</summary>
    public bool ToReserve { get; init; }
}
