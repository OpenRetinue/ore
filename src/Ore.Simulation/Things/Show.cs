// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>Ends every <see cref="Hidden"/> of its owner. Content calls it <c>things:show</c>.</summary>
public sealed record Show : RuleParameters;

internal sealed class ShowRule : Rule<Show>, IReactTo<Attached>
{
    protected internal override SleepReasons GetStaysAwakeWhile(Show parameters) => SleepReasons.OwnerDead | SleepReasons.OwnerAway;

    public void React(RuleContext rule, in Attached happened)
    {
        List<EntityId> rules = [];
        rule.World.FindRules(rule.Owner, rules);
        foreach (EntityId one in rules)
        {
            if (rule.World.GetParameters(one) is Hidden)
            {
                rule.End(one);
            }
        }
        rule.End();
    }
}
