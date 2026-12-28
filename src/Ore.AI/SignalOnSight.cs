// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Rules;
using Ore.Simulation.Triggers;

namespace Ore.AI;

/// <summary>Its owner, such as a camera with <see cref="Sight"/>, gives a <see cref="Signal"/> whenever it catches sight of somebody. So a
/// trigger in content can wait for it.</summary>
public sealed record SignalOnSight : RuleParameters;

internal sealed class SignalOnSightRule(TellOperation<Signal> signals) : Rule<SignalOnSight>, IReactTo<Noticed>
{
    private readonly TellOperation<Signal> _signals = signals;

    public void React(RuleContext rule, in Noticed happened)
    {
        if (happened.IsSeen)
        {
            rule.Request(_signals, new Signal(rule.Owner, happened.Other));
        }
    }
}
