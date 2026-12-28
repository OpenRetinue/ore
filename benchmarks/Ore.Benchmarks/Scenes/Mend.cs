// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;

namespace Ore.Benchmarks.Scenes;

[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "A rule of a definition makes its parameters from JSON.")]
internal sealed record Mend : RuleParameters;

internal sealed class MendRule(Life life) : Rule<Mend>, IReactTo<Attached>
{
    private readonly Life _life = life;

    public void React(RuleContext rule, in Attached happened)
    {
        rule.Request(_life.Heal, new Heal(rule.Owner, 15));
        rule.End();
    }
}
