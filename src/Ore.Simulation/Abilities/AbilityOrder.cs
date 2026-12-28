// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Lets somebody use an ability or an item, as <see cref="Abilities.Use(World, EntityId, AbilityDefinition, AbilityTarget, bool, int?)"/> and
/// <see cref="Abilities.UseItem"/> do, see <see cref="Abilities.UseOrder"/>.</summary>
/// <param name="Ability">The ability, or null for that of the <see cref="Item"/>.</param>
/// <param name="Target">What it is aimed at.</param>
public readonly record struct AbilityOrder(AbilityDefinition? Ability, AbilityTarget Target)
{
    /// <summary>The item that is used, or the default.</summary>
    public EntityId Item { get; init; }

    /// <summary>Whether it is used once, although it repeats, such as for a click.</summary>
    public bool IsOnce { get; init; }

    /// <summary>The set of weapons to change to first, or null for the one in hand.</summary>
    public int? Set { get; init; }

    /// <inheritdoc cref="UseAbility.InPlace"/>
    public bool InPlace { get; init; }

    /// <inheritdoc cref="UseAbility.WaitsForPrice"/>
    public bool WaitsForPrice { get; init; }

    /// <summary>Whether it is a step after the orders that they have from a player or the game, and not in place of them, see <see cref="Placing.AsStep"/>. Range, sight, costs, cooldown and
    /// what state the target is in are asked when its turn comes.</summary>
    public bool IsAdded { get; init; }
}

/// <summary>Lets somebody use no ability again and again any more, as <see cref="Abilities.StopRepeating(World, EntityId)"/> does, such as when a button is let go, see
/// <see cref="Abilities.StopRepeatingOrder"/>.</summary>
public readonly record struct StopAbilityOrder;

internal sealed class AbilityOrders(Abilities abilities) : OrderKind<AbilityOrder>(new("abilities:use"))
{
    private static readonly Refusal Same = new("they do that already") { Kind = new("ore:same-as-present") };

    protected internal override bool RepeatsWhileHeld => true;

    protected internal override double? GetSecondsToWait(Refusal refusal) => Abilities.GetSecondsToWait(refusal);

    protected internal override Refusal? Check(WorldView world, EntityId who, in AbilityOrder order) =>
        order.IsAdded ? CheckStep(world, who, order) : CheckAtOnce(world, who, order);

    private Refusal? CheckStep(WorldView world, EntityId who, in AbilityOrder order) =>
        !world.Exists(who) ? Refusal.Gone
            : order.Item != default && abilities.CheckThatItHasAUse(world, order.Item) is { } useless ? useless
            : world.Check(MakeStep(world, who, order));

    private Attach MakeStep(WorldView world, EntityId who, in AbilityOrder order) => new(who, MakeOrder(world, order) with { IsStep = true }) { Placing = Placing.AsStep };

    private Refusal? CheckAtOnce(WorldView world, EntityId who, in AbilityOrder order) =>
        (CheckNow(world, who, order) is { } why ? why.Kind == AbilityReasons.CoolingDown || (order.WaitsForPrice && UseOrders.IsShort(why)) ? abilities.Orders.UnlessItWaits(world, who, MakeOrder(world, order), why) : why : null)
        ?? (order.InPlace ? abilities.CheckReachInPlace(world, who, Find(world, order)!, order.Target, order.Set, order.Item) : null);

    private Refusal? CheckNow(WorldView world, EntityId who, in AbilityOrder order) =>
        order.Item != default ? abilities.CheckItem(world, who, order.Item, order.Target)
            : abilities.Check(world, who, order.Ability ?? throw new ArgumentException("It names neither an ability nor an item.", nameof(order)), order.Target, set: order.Set);

    private UseAbility MakeOrder(WorldView world, in AbilityOrder order) =>
        Abilities.MakeOrder(Find(world, order)!, order.Target, order.IsOnce, order.Item, order.Set) with { InPlace = order.InPlace, WaitsForPrice = order.WaitsForPrice };

    protected internal override Refusal? Give(World world, EntityId who, in AbilityOrder order, out EntityId started)
    {
        started = default;
        if (Check(world.View, who, order) is { } refusal)
        {
            return refusal;
        }
        if (order.IsAdded)
        {
            return world.TryAttach(MakeStep(world.View, who, order), out started, out Refusal? refused) ? null : refused;
        }
        UseAbility wanted = MakeOrder(world.View, order);
        if (world.TryAttach(abilities.Orders.Place(world.View, who, wanted), out started, out Refusal? why))
        {
            return null;
        }
        if (why.Kind != Same.Kind)
        {
            return why;
        }
        started = abilities.Orders.FindOrder(world.View, who, wanted);
        return null;
    }

    protected internal override OrderNote Describe(WorldView world, in AbilityOrder order) =>
        new(order.Target.Who, order.Target.Point?.Position, Find(world, order)?.Id ?? default);

    private AbilityDefinition? Find(WorldView world, in AbilityOrder order) =>
        order.Item == default ? order.Ability : world.Exists(order.Item) ? abilities.FindUse(world, order.Item)?.Ability.Definition : null;
}

internal sealed class StopAbilityOrders(Abilities abilities) : OrderKind<StopAbilityOrder>(new("abilities:stop-repeating"))
{
    protected internal override bool IgnoresCheckAny => true;

    protected internal override Refusal? Check(WorldView world, EntityId who, in StopAbilityOrder order) => world.Exists(who) ? null : Refusal.Gone;

    protected internal override Refusal? Give(World world, EntityId who, in StopAbilityOrder order, out EntityId started)
    {
        started = default;
        if (Check(world.View, who, order) is { } refusal)
        {
            return refusal;
        }
        abilities.StopRepeating(world, who);
        return null;
    }

    protected internal override OrderNote Describe(WorldView world, in StopAbilityOrder order) => default;
}
