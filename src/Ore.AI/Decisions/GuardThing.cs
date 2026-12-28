// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.AI.Decisions;

/// <summary>Lets an actor <see cref="Guard"/> what a level places, such as a merchant. Until that is there and can act, they guard nobody, and they guard it again when
/// it comes back. Content calls it <c>ai:guard-thing</c>.</summary>
/// <param name="Thing">Whom they guard.</param>
/// <param name="Share">As in <see cref="Guard"/>.</param>
public sealed record GuardThing(DefinitionReference<PlacedThing> Thing, double Share = 1) : RuleParameters;

internal sealed class GuardThingRule() : WardRule<GuardThing>(new("ai:guard-thing"))
{
    protected override double ShareOf(GuardThing parameters) => parameters.Share;

    protected override bool TryFindWard(WorldView world, EntityId owner, GuardThing parameters, out EntityId who) => world.TryFind(parameters.Thing.Id, out who);
}
