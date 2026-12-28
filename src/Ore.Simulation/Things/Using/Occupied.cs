// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.Things.Moving;

namespace Ore.Simulation.Things.Using;

// On a thing for as long as somebody stays at it.
internal sealed record Occupied : RuleParameters;

internal sealed class OccupiedRule(Mechanisms mechanisms) : Rule<Occupied>, IReactTo<Ended>
{
    private readonly Mechanisms _mechanisms = mechanisms;

    protected internal override StackId? GetStack(Occupied parameters) => new("things:occupied");

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Occupied> arriving) => StackAnswer.KeepPresent(Usables.InUse);

    public void React(RuleContext rule, in Ended happened)
    {
        if (_mechanisms.TryGet(rule.World, rule.Owner, out Mechanism? mechanism, out MechanismState state) && state.Wanted != mechanism.Start)
        {
            rule.Request(_mechanisms.Move, new(rule.Owner, mechanism.Positions[mechanism.Start]));
        }
    }
}
