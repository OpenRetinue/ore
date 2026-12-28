// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Orders;

/// <summary>Takes its owner, a person or a thing, out of the world at once. Nobody has killed them, so nothing drops and nobody gains by it. Content calls it <c>ore:remove</c>.</summary>
public sealed record Remove : RuleParameters;

internal sealed class RemoveRule : Rule<Remove>, IReactTo<Attached>
{
    protected internal override SleepReasons GetStaysAwakeWhile(Remove parameters) =>
        SleepReasons.OwnerDead | SleepReasons.OwnerAway | SleepReasons.NotInUse | SleepReasons.NeedFails;

    public void React(RuleContext rule, in Attached happened) => rule.Remove(rule.Owner);
}
