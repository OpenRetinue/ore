// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Benchmarks.Scenes;

[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "A rule of a definition makes its parameters from JSON.")]
internal sealed record Stun(float Seconds) : RuleParameters;

internal sealed class StunRule(ConditionKind stunned) : Rule<Stun>, IReactTo<Attached>, IReactToTimer<StunRule.Over>
{
    private readonly ConditionKind _stunned = stunned;

    internal enum Over
    {
        Now,
    }

    protected override IEnumerable<Claim> GetClaims(Stun parameters, EntityId owner) => [_stunned.On(owner)];

    public void React(RuleContext rule, in Attached happened) => rule.StartTimer(Over.Now, Parameters(rule).Seconds);

    public void ReactToTimer(RuleContext rule, Over timer, int times) => rule.End();
}
