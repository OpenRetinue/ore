// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue;

internal sealed class TakesPartRule(ConditionKind talks, ConditionKind listens) : Rule<TakesPart>, IReactTo<ClaimLost>
{
    private static readonly Refusal NeededElsewhere = new("something else needs them") { Kind = new("ore:claim-lost") };

    private readonly ConditionKind _talks = talks;
    private readonly ConditionKind _listens = listens;

    protected override Lifetime? GetLifetime(TakesPart parameters) => Lifetime.UntilDown;

    protected override IEnumerable<Claim> GetClaims(TakesPart parameters, EntityId owner) =>
        parameters.IsHeld ? [_talks.On(owner), _listens.On(owner)] : [_talks.On(owner)];

    public void React(RuleContext rule, in ClaimLost happened) => rule.Fail(NeededElsewhere);
}
