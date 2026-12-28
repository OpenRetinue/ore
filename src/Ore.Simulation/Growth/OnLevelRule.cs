// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Rules;

namespace Ore.Simulation.Growth;

internal sealed class OnLevelRule : Rule<OnLevel>, IReactTo<LevelReached>
{
    public void React(RuleContext rule, in LevelReached happened)
    {
        OnLevel parameters = Parameters(rule);
        if (happened.Who == rule.Owner && (parameters.Of is null || parameters.Of.Id == happened.Attribute))
        {
            for (int index = 0; index < parameters.Attach.Count; index++)
            {
                RuleParameters attached = parameters.Attach[index];
                rule.Attach(rule.Owner, attached, Lasts.ByItself);
            }
        }
    }
}
