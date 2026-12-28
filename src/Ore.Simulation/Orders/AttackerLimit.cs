// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

internal sealed class AttackerLimit(Func<WorldView, EntityId, double>? limit) : ClaimFit<double>
{
    private static readonly Refusal TooManyAttack = new("too many attack already") { Kind = new("ore:too-many-attackers") };

    // For weights such as a third.
    private const double Tolerance = 1e-9;

    private readonly Func<WorldView, EntityId, double>? _limit = limit;

    protected internal override Refusal? Check(EntityId target, ReadOnlySpan<double> present, in double wanted, WorldView world)
    {
        // Also where the others are above the limit, such as after it has fallen.
        if (wanted == 0)
        {
            return null;
        }
        double sum = wanted;
        foreach (double other in present)
        {
            sum += other;
        }
        return _limit is not null && sum > _limit(world, target) + Tolerance ? TooManyAttack : null;
    }
}
