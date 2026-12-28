// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Orders;

/// <summary>An order to walk somewhere. It ends as finished on arrival, and as failed if no way leads there, if the walker comes no
/// further, or if another walk or <see cref="Steer"/> takes the body. Content calls it <c>ore:move-to</c>.</summary>
/// <remarks>
/// While something else holds the body, such as a throw or a blow that has to finish, it waits. Put aside by another order, it walks on
/// afterwards. The same order once more, from whoever gave the first one, is refused and changes nothing. One with other places goes on
/// without a break, so it can be given many times a second.
/// </remarks>
/// <param name="Walk">Where to and how. Of several places the one with the shortest way counts.</param>
public sealed record MoveTo(Walk Walk) : RuleParameters
{
    /// <summary>How far from a goal, in metres along the ground, a walk that comes no further has arrived all the same, such as where others stand in the way. 0 for
    /// none. A walk that can still go on does. If no way leads to a goal, such as below a closed door, it goes to a place within this distance that can be reached.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is negative or not finite.</exception>
    public float NearEnough
    {
        get;
        init => field = value >= 0 && float.IsFinite(value) ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "How near is enough is 0 metres or more.");
    }
}
