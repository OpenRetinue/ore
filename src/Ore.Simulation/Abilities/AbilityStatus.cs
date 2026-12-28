// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Abilities;

/// <summary>How an ability is for somebody now, for a button, from <see cref="Abilities.GetStatus(WorldView, EntityId, AbilityDefinition, AbilityTarget?)"/>.</summary>
/// <param name="Why">Why they cannot use it, with one of <see cref="AbilityReasons"/>, or null if they can.</param>
/// <param name="Cooldown">How long they have to wait and how long that lasts as a whole, or null if they need not. It is there also if something
/// else is <paramref name="Why"/>.</param>
/// <param name="Costs">What it costs, by the names of the amounts, and who pays. Turning a toggle off costs nothing.</param>
/// <param name="IsOn">Whether it is a toggle that is on, so that using it turns it off.</param>
public readonly record struct AbilityStatus(
    Refusal? Why, CooldownLeft? Cooldown, IReadOnlyList<(string Name, double Cost, AbilityHolder Of)> Costs, bool IsOn)
{
    /// <summary>Whether they can use it. If no target was asked about, the target can still speak against it.</summary>
    public bool CanBeUsed => Why is null;
}
