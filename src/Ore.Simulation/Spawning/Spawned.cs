// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Spawning;

/// <summary>Makes its owner count as one of the <see cref="Spawner"/> that created it. The game can end it, such as for somebody who changes
/// sides. <see cref="Spawners.TryGetMaker"/> knows the spawner all the same.</summary>
public sealed record Spawned : RuleParameters;

internal sealed class SpawnedRule : Rule<Spawned>
{
    protected internal override Lifetime? GetLifetime(Spawned parameters) => Lifetime.UntilDeath;
}

/// <summary>Holds the place of somebody who was lost until the next one may come.</summary>
internal sealed record SpawnLoss(float Seconds) : RuleParameters;

internal sealed class SpawnLossRule : Rule<SpawnLoss>
{
    protected internal override float GetDuration(SpawnLoss parameters) => parameters.Seconds;

    protected internal override bool DurationCountsWhileAsleep(SpawnLoss parameters) => true;
}
