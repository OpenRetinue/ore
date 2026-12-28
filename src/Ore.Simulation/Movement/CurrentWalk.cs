// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>A walk that somebody is on, also while something holds them up.</summary>
/// <param name="Walk">The use of the rule <see cref="Movement.Walk"/>. <see cref="WorldView.IsAwake"/> tells whether it goes on
/// now, and <see cref="WorldView.GetPathAhead"/> which way.</param>
/// <param name="Goal">The goal that it goes to, or null while it has yet to choose one of several.</param>
/// <param name="Speed">In metres per second where they are now, with what rules contribute and the terrain. While they are held up it is the
/// speed that they will have, and <see cref="WorldView.GetVelocity"/> is zero.</param>
public readonly record struct CurrentWalk(EntityId Walk, NavigationPlace? Goal, float Speed)
{
    /// <summary>What it waits for now, such as the end of a ride.</summary>
    public WalkWait WaitsFor { get; init; }
}
