// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>How far an <see cref="Approach"/> has come.</summary>
/// <param name="Rule">The use of the rule. <see cref="WorldView.IsAwake"/> tells whether it goes on now.</param>
/// <param name="Wanted">What it was asked for.</param>
/// <param name="Step">What it does now.</param>
/// <param name="Place">The place around the target that they have, or null without one.</param>
/// <param name="IsInReach">Whether they are in reach, as <see cref="ReachChanged"/> told last.</param>
public readonly record struct CurrentApproach(EntityId Rule, Approach Wanted, ApproachStep Step, PlaceAround? Place, bool IsInReach);

/// <summary>What an approach does.</summary>
public enum ApproachStep
{
    /// <summary>It has no place, or too many attack.</summary>
    Waits,

    /// <summary>Its walk chooses from the free places.</summary>
    Chooses,

    /// <summary>It goes to its place or into range, and stays there.</summary>
    Follows,
}
