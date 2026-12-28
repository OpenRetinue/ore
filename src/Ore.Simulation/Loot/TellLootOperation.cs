// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Loot;

// It is asked for right after the items, so that it lands when all of them do or do not lie there.
internal sealed class TellLootOperation : Operation<LootDropped, LootDropped>
{
    protected internal override void Describe(in LootDropped request, OperationScope scope)
    {
        scope.AddTarget(request.From);
        scope.SetSource(request.For);
    }

    // Once for each death or chest.
    [IgnoreAllocation]
    protected internal override LootDropped Resolve(in LootDropped request, OperationRolls rolls)
    {
        WorldView world = rolls.World;
        return request with { Items = [.. request.Items.Where(item => world.Exists(item) && world.TryGetGround(item, out _))] };
    }

    protected internal override bool CanBeReplaced(in LootDropped outcome) => false;

    protected internal override void Apply(in LootDropped request, in LootDropped outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in LootDropped request, in LootDropped outcome, OperationEvents events)
    {
        if (outcome.Items.Count > 0)
        {
            events.Tell(outcome);
            events.TellGroupOf(outcome.For, outcome);
        }
    }
}
