// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Rules;

namespace Ore.Simulation.Things.Timing;

internal sealed class EndCooldownsRule : Rule<EndCooldowns>, IReactTo<Attached>
{
    protected internal override SleepReasons GetStaysAwakeWhile(EndCooldowns parameters) => SleepReasons.OwnerDead | SleepReasons.OwnerAway;

    public void React(RuleContext rule, in Attached happened)
    {
        Cooldowns.End(rule, rule.Owner, Parameters(rule).What);
        rule.End();
    }
}
