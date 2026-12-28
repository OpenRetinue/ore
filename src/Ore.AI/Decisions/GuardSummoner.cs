// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Lets a creature <see cref="Guard"/> whoever has summoned it with an ability, whenever that one can act. Content calls it
/// <c>ai:guard-summoner</c>.</summary>
/// <param name="Share">As in <see cref="Guard"/>.</param>
public sealed record GuardSummoner(double Share = 1) : RuleParameters;

internal sealed class GuardSummonerRule() : WardRule<GuardSummoner>(new("ai:guard-summoner"))
{
    protected override double ShareOf(GuardSummoner parameters) => parameters.Share;

    protected override bool TryFindWard(WorldView world, EntityId owner, GuardSummoner parameters, out EntityId who)
    {
        who = Abilities.TryGetOrigin(world, owner, out AbilityOrigin origin) ? origin.User : default;
        return who != default;
    }
}
