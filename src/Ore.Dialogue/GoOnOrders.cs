// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue;

internal sealed class GoOnOrders(Conversations conversations) : OrderKind<GoOn>(new("dialogue:go-on"))
{
    protected override bool IgnoresCheckAny => true;

    protected override Refusal? Check(WorldView world, EntityId who, in GoOn order) => world.Check(conversations.GoOn, order);

    protected override Refusal? Give(World world, EntityId who, in GoOn order, out EntityId started)
    {
        started = default;
        world.TryRequest(conversations.GoOn, order, out _, out Refusal? refusal);
        return refusal;
    }

    protected override OrderNote Describe(WorldView world, in GoOn order) =>
        new(order.Speaker, What: DefinitionId.TryCreate(Conversations.FindNode(world, order.Talk), out DefinitionId node) ? node : default, Number: order.Answer);
}
