// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.AI;

/// <summary>A rule on a group whose members tell each other whom they notice and who strikes at them or harms them. The group remembers whom its members notice. Whoever is new to it
/// is told at once to the nearest members, and the others learn of them when they look themselves. A group has one, and another one takes its place. Content calls it
/// <c>ai:shared-awareness</c>.</summary>
/// <param name="Share">The share of the harm to one that counts for each of the others, such as 0.5.</param>
public sealed record SharedAwareness(double Share) : RuleParameters
{
    /// <summary>How near the others have to be to hear of it, in metres.</summary>
    public float Range { get; init; } = float.PositiveInfinity;

    /// <summary>How many of the others are told at once of somebody new, the nearest first. Those who do not look at least every half second are told at once too.</summary>
    public int AtOnce { get; init; } = 16;
}
