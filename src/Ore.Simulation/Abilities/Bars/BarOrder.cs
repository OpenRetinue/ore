// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities.Bars;

/// <summary>Lets somebody use what is on a place of their bar, as <see cref="ActionBars.Use"/> does, see <see cref="ActionBars.UseOrder"/>.</summary>
/// <param name="Action">What is on the place.</param>
/// <param name="Target">What it is aimed at.</param>
public readonly record struct BarOrder(BarAction Action, AbilityTarget Target)
{
    /// <inheritdoc cref="AbilityOrder.IsOnce"/>
    public bool IsOnce { get; init; }

    /// <inheritdoc cref="UseAbility.InPlace"/>
    public bool InPlace { get; init; }

    /// <inheritdoc cref="UseAbility.WaitsForPrice"/>
    public bool WaitsForPrice { get; init; }

    /// <inheritdoc cref="AbilityOrder.IsAdded"/>
    public bool IsAdded { get; init; }
}

internal sealed class BarOrders(ActionBars bars, Abilities abilities) : OrderKind<BarOrder>(new("abilities:use-bar"))
{
    protected internal override bool RepeatsWhileHeld => true;

    protected internal override double? GetSecondsToWait(Refusal refusal) => Abilities.GetSecondsToWait(refusal);

    protected internal override Refusal? Check(WorldView world, EntityId who, in BarOrder order) =>
        !world.Exists(who) ? Refusal.Gone
            : order.IsAdded ? bars.CheckThatItIsThere(world, who, order.Action) ?? abilities.UseOrder.Check(world, who, MakeOrder(world, who, order))
            : bars.Check(world, who, order.Action, order.Target) ?? CheckReach(world, who, order);

    private Refusal? CheckReach(WorldView world, EntityId who, in BarOrder order) =>
        order.InPlace && bars.FindUse(world, who, order.Action) is { Ability: { } ability } use ? abilities.CheckReachInPlace(world, who, ability, order.Target, use.Set, use.Item) : null;

    protected internal override Refusal? Give(World world, EntityId who, in BarOrder order, out EntityId started)
    {
        started = default;
        if (Check(world.View, who, order) is { } refusal)
        {
            return refusal;
        }
        return abilities.UseOrder.Give(world, who, MakeOrder(world.View, who, order), out started);
    }

    private AbilityOrder MakeOrder(WorldView world, EntityId who, in BarOrder order)
    {
        BarUse use = bars.FindUse(world, who, order.Action);
        return new(use.Item == default ? use.Ability : null, order.Target) { Item = use.Item, IsOnce = order.IsOnce, Set = use.Set, InPlace = order.InPlace, WaitsForPrice = order.WaitsForPrice, IsAdded = order.IsAdded };
    }

    // Not what it stands for now, since that is asked anew each time.
    protected internal override OrderNote Describe(WorldView world, in BarOrder order) =>
        new(order.Target.Who, order.Target.Point?.Position, order.Action.Id ?? (order.Action.Kind == BarActionKind.Attack ? bars.Attack : default));
}
