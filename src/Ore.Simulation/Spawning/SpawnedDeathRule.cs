// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Spawning;

/// <summary>Given at each death to somebody whom a spawner has created.</summary>
internal sealed record SpawnedDeath(WeakId Spawner, WeakId Source) : RuleParameters;

/// <summary>Tells the spawner, and ends.</summary>
internal sealed class SpawnedDeathRule(TellOperation<SpawnedDied> died) : Rule<SpawnedDeath>, IReactTo<Attached>
{
    internal const string Name = "ore:spawned-death";

    private readonly TellOperation<SpawnedDied> _died = died;

    protected internal override Lifetime? GetLifetime(SpawnedDeath parameters) => Lifetime.UntilRemoved;

    protected internal override SleepReasons GetStaysAwakeWhile(SpawnedDeath parameters) => SleepReasons.OwnerDead | SleepReasons.OwnerAway;

    public void React(RuleContext rule, in Attached happened)
    {
        rule.Request(_died, new SpawnedDied(Parameters(rule).Spawner.Target, rule.Owner, Parameters(rule).Source.Target));
        rule.End();
    }
}
