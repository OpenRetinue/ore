// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Formations;

/// <summary>An order to go to the own place in the <see cref="Formation"/> of the group. It follows the place when that is laid anew, and ends
/// as finished there, so it is given again when the leader has moved on. It also ends when a platform parts them from their leader, and when one leaves with them, unless they are walking to a place on its deck. It ends as failed without a place, if no way leads there, and if
/// another walk or <see cref="Movement.Steer"/> takes the body. Content calls it <c>ore:keep-place</c>.</summary>
/// <param name="Speed">As for <see cref="Movement.Walk"/>, before <see cref="FormationOptions.SpeedFactor"/>.</param>
public sealed record KeepPlace(float Speed) : RuleParameters
{
    /// <summary>As for <see cref="Movement.Walk.Precedence"/>. Followers make way for a leader whose walk has a higher one, also those who
    /// stand, if it is above 0.</summary>
    public int Precedence { get; init; }
}
