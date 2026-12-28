// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>Sends somebody to a thing to use it by a <see cref="Use"/>, see <see cref="Usables.UseOrder"/>.</summary>
/// <param name="Thing">What to use.</param>
/// <param name="Speed">How fast to walk there, in metres per second.</param>
public readonly record struct UseThingOrder(EntityId Thing, float Speed)
{
    /// <summary>Where its <see cref="Mechanism"/> is to go, or null for what a click wants, as <see cref="Usables.GetNextPosition"/> says.</summary>
    public string? Position { get; init; }

    /// <inheritdoc cref="WalkOrder.IsAdded"/>
    public bool IsAdded { get; init; }
}

internal sealed class UseThingOrders(Usables usables) : RuleOrderKind<UseThingOrder>(new("things:use"))
{
    protected override Refusal? TryMake(WorldView world, EntityId who, in UseThingOrder order, out Attach attach)
    {
        attach = new Attach(who, new Use(order.Thing, PositionOf(world, order), order.Speed)) { Placing = order.IsAdded ? Placing.AsStep : Placing.Replace };
        return null;
    }

    protected internal override OrderNote Describe(WorldView world, in UseThingOrder order) =>
        new(order.Thing, What: DefinitionId.TryCreate(PositionOf(world, order), out DefinitionId position) ? position : default);

    private string? PositionOf(WorldView world, in UseThingOrder order) => order.Position ?? usables.GetNextPosition(world, order.Thing);
}
