// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;

namespace Ore.AI;

/// <summary>Its owner knows whoever started the <see cref="Spawner"/> that created them, as if a friend had told them. Content calls it
/// <c>ai:knows-starter</c>, such as in <c>gives</c>.</summary>
public sealed record KnowsStarter : RuleParameters;

internal sealed class KnowsStarterRule(Spawners spawners, Awareness awareness) : Rule<KnowsStarter>, IReactTo<Attached>
{
    private readonly Spawners _spawners = spawners;
    private readonly Awareness _awareness = awareness;

    public void React(RuleContext rule, in Attached happened)
    {
        if (_spawners.TryGetMaker(rule.World, rule.Owner, out SpawnMaker maker) && rule.World.TryResolve(maker.StartedBy, out EntityId starter))
        {
            _awareness.Notice(rule, rule.Owner, starter, NoticedBy.Friend);
        }
    }
}
