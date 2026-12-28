// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>A jump that somebody is on, until they land.</summary>
/// <param name="Jump">The use of the rule <see cref="Movement.Jump"/>.</param>
/// <param name="Landing">Where it comes down. This is another place than it was given if that was closed meanwhile.</param>
/// <param name="Share">The share of its time that has passed, from 0 to 1.</param>
/// <param name="Seconds">The seconds of the whole flight, so the time that has passed is <c>Share * Seconds</c>.</param>
public readonly record struct CurrentJump(EntityId Jump, NavigationPlace Landing, float Share, float Seconds)
{
    /// <inheritdoc cref="Landed.IsFall"/>
    public bool IsFall { get; init; }
}
