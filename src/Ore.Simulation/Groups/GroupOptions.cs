// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Groups;

/// <summary>What the groups of a game do.</summary>
public sealed record GroupOptions
{
    /// <summary>Who leads a group in place of the one that <see cref="SetLeader"/> has named, or if it has named nobody: a member, or the
    /// default for nobody. Without this it is the one of those who are up and not away that has been a member for the longest
    /// time. It is asked when somebody joins, leaves, goes down, dies or comes back, and not when anything else changes.</summary>
    public Func<WorldView, EntityId, EntityId>? FindStandIn { get; init; }

    /// <summary>Whether a member, the second, can lead a group, the first, besides being up and not away, or null for always. It is for a pack whose leader is held by a scene, so that
    /// somebody else stands in until the scene is over. It is asked when <see cref="FindStandIn"/> is, and when a hold on a member begins or ends, such as a stun.</summary>
    public Func<WorldView, EntityId, EntityId, bool>? CanLead { get; init; }
}
