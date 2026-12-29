// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>The orders to use abilities: which one waits for which, which one ends another, and until when one repeats.</summary>
internal sealed class UseOrders(Abilities abilities)
{
    private readonly Abilities _abilities = abilities;
    private FlagKind _isLastUse = null!;
    private FlagKind _isLetGo = null!;
    private StopRepeatingOperation _stopRepeating = null!;

    public void AddTo(RuleSchemaBuilder rules)
    {
        _isLastUse = rules.States.AddFlag("abilities:is-last-use");
        _isLetGo = rules.States.AddFlag("abilities:is-let-go");
        _stopRepeating = new(_isLastUse, _isLetGo);
        rules.AddOperation("abilities:stop-repeating", _stopRepeating);
    }

    /// <inheritdoc cref="Abilities.Use(World, EntityId, AbilityDefinition, AbilityTarget, bool, int?)"/>
    public Refusal? Use(World world, EntityId user, AbilityDefinition ability, AbilityTarget target, bool isOnce, int? set)
    {
        UseAbility order = Abilities.MakeOrder(ability, target, isOnce, set: set);
        if (UnlessItWaits(world.View, user, order, _abilities.Check(world.View, user, ability, target, set: set)) is { } refusal)
        {
            return refusal;
        }
        world.Attach(Place(world.View, user, order));
        return null;
    }

    /// <inheritdoc cref="Abilities.UseItem"/>
    public Refusal? UseItem(World world, EntityId user, EntityId item, AbilityTarget target, bool isOnce)
    {
        Refusal? why = _abilities.CheckItem(world.View, user, item, target);
        if (why is not null && why.Kind != AbilityReasons.CoolingDown)
        {
            return why;
        }
        UseAbility order = Abilities.MakeOrder(_abilities.FindUse(world.View, item)!.Ability.Definition, target, isOnce, item);
        if (UnlessItWaits(world.View, user, order, why) is { } refusal)
        {
            return refusal;
        }
        world.Attach(Place(world.View, user, order));
        return null;
    }

    // Whatever somebody does now goes on only if it is an ability at work. Its recovery would not be skipped by a new order either, but that
    // order would then walk at once.
    public Attach Place(WorldView world, EntityId user, UseAbility order)
    {
        if (order.Ability.Definition.IsImmediate)
        {
            return new Attach(user, order);
        }
        if (FindUnderWay(world, user) is { } present && EndsAtOnce(world, user, present, order))
        {
            return new Attach(user, order) { Placing = Placing.Replace };
        }
        using RentedList<EntityId> line = new();
        world.FindStack(user, _abilities.Options.Orders.Line, line.List);
        bool isAtWork = line.List.Count > 0
            && world.GetParameters(line.List[0]) is not UseAbility { IsAutocast: true }
            && (IsRunningIn(world, line.List[0]) || (world.TryGetState(line.List[0], out AbilityOrderState state) && world.TryResolve(state.Action, out _)));
        // A use in between ends, and the new order waits for the recovery as it would without that.
        bool waitsInFront = !isAtWork && line.List.Count > 0 && world.GetParameters(line.List[0]) is UseAbility { IsAutocast: true } or UseAbility { IsNext: true }
            && Abilities.TryGetProgress(world, user, out AbilityProgress progress) && progress.Stage == AbilityStage.Recovery;
        return new Attach(user, order with { IsNext = isAtWork || waitsInFront }) { Placing = isAtWork ? Placing.AtEndOrReplace : Placing.Replace };
    }

    /// <summary>The order in the line of somebody that asks for the same, or the default.</summary>
    public EntityId FindOrder(WorldView world, EntityId user, UseAbility wanted)
    {
        using RentedList<EntityId> orders = new();
        world.FindStack(user, _abilities.Options.Orders.Line, orders.List);
        return orders.List.Find(order => world.GetParameters(order) is UseAbility use && use.Ability.Id == wanted.Ability.Id && use.Target == wanted.Target && use.Item == wanted.Item && use.InPlace == wanted.InPlace);
    }

    /// <summary>Leaves out that an ability cools down, or costs too much for an order that waits for that, if it repeats and the order only turns it to another target. It waits then as the order before did.</summary>
    public Refusal? UnlessItWaits(WorldView world, EntityId user, UseAbility order, Refusal? why)
    {
        if (why is null || !(why.Kind == AbilityReasons.CoolingDown || (order.WaitsForPrice && IsShort(why))) || !order.Ability.Definition.Repeats || order.IsOnce)
        {
            return why;
        }
        using RentedList<EntityId> line = new();
        world.FindStack(user, _abilities.Options.Orders.Line, line.List);
        return line.List.Count > 0 && world.GetParameters(line.List[0]) is UseAbility present && Repeats(world, line.List[0], present)
            && present.Ability.Id == order.Ability.Id && present.Item == order.Item && present.Target != order.Target ? null : why;
    }

    /// <summary>Whether somebody was refused since they have too little of an amount.</summary>
    public static bool IsShort(Refusal why) => why.Kind == AbilityReasons.TooExpensive || why.Kind == AbilityReasons.NotFull;

    /// <inheritdoc cref="Abilities.HasWaitingUse"/>
    [NoAllocation]
    public bool HasWaitingUse(WorldView world, EntityId user)
    {
        using RentedList<EntityId> line = new();
        world.FindStack(user, _abilities.Options.Orders.Line, line.List);
        foreach (EntityId order in line.List)
        {
            if (world.GetParameters(order) is UseAbility { IsNext: true } && FindUnderWay(world, user) is not null
                && !(world.TryGetState(order, out AbilityOrderState state) && world.TryResolve(state.Action, out _)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>What somebody runs in with, winds up for, goes on with or recovers from, or null.</summary>
    public static AbilityDefinition? FindUnderWay(WorldView world, EntityId user)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(user, rules.List);
        foreach (EntityId rule in rules.List)
        {
            RuleParameters parameters = world.GetParameters(rule);
            if (parameters is AbilityAction action)
            {
                return action.Ability.Definition;
            }
            if (parameters is UseAbility order && IsRunningIn(world, rule))
            {
                return order.Ability.Definition;
            }
        }
        return null;
    }

    /// <summary>Whether the user of an order runs in with it now.</summary>
    public static bool IsRunningIn(WorldView world, EntityId order) =>
        world.GetParameters(order) is UseAbility && world.IsAwake(order)
            && world.TryGetState(order, out AbilityOrderState state) && state.Step == AbilityOrderStep.Runs;

    /// <summary>Whether an order ends the ability that is under way, as <see cref="AbilityDefinition.EndedBy"/> says. One that would be refused does not, so that nobody loses a blow for it.</summary>
    public bool EndsAtOnce(WorldView world, EntityId user, AbilityDefinition present, UseAbility order) =>
        order.Ability.Id != present.Id && order.Ability.Definition.HasAnyMark(present.EndedBy)
            && (order.Set is { } set && Abilities.HasToChangeSet(world, user, set)
                ? Abilities.CheckSet(world, user, set) ?? CheckOrderWithSet(world, user, order, set)
                : CheckOrder(world, user, order)) is null;

    // Whoever may take steps goes to a target that is out of reach.
    private Refusal? CheckOrder(WorldView world, EntityId user, UseAbility order) =>
        _abilities.CheckWith(world, user, order.Ability.Definition, order.Item, order.Target, by: default)
            ?? (order.InPlace ? _abilities.CheckReachInPlace(world, user, order.Ability.Definition, order.Target, item: order.Item) : null);

    // Only for another set than the one in hand.
    [IgnoreAllocation]
    private Refusal? CheckOrderWithSet(WorldView world, EntityId user, UseAbility order, int set) =>
        world.AsIf(new AsIf { Sets = [new(user, set)] }, view => CheckOrder(view, user, order));

    /// <summary>Whether an order goes on after the present use.</summary>
    public bool Repeats(WorldView world, EntityId order, UseAbility use) =>
        use.Ability.Definition.Repeats && !use.IsOnce && !world.Has(order, _isLastUse);

    /// <inheritdoc cref="Abilities.StopRepeating(World, EntityId)"/>
    public void StopRepeating(World world, EntityId user)
    {
        world.Land();
        using RentedList<EntityId> orders = new();
        FindRepeating(world.View, user, orders.List);
        foreach (EntityId order in orders.List)
        {
            world.Request(_stopRepeating, new StopRepeating(user, order));
        }
        world.Land();
    }

    /// <inheritdoc cref="Abilities.StopRepeating(RuleContext, EntityId)"/>
    public void StopRepeating(RuleContext rule, EntityId user)
    {
        using RentedList<EntityId> orders = new();
        FindRepeating(rule.World, user, orders.List);
        foreach (EntityId order in orders.List)
        {
            rule.Request(_stopRepeating, new StopRepeating(user, order)).MayBeRefused();
        }
    }

    /// <inheritdoc cref="Abilities.LetGo"/>
    public bool LetGo(RuleContext rule, EntityId order)
    {
        WorldView world = rule.World;
        if (!world.Exists(order) || !world.TryGetState(order, out AbilityOrderState state) || !world.TryResolve(state.Action, out _))
        {
            return false;
        }
        rule.LetGo(order);
        if (!IsLetGo(world, order))
        {
            rule.Request(_stopRepeating, new StopRepeating(world.GetOwner(order), order, IsLetGo: true)).MayBeRefused();
        }
        return true;
    }

    /// <inheritdoc cref="Abilities.IsLetGo"/>
    [NoAllocation]
    public bool IsLetGo(WorldView world, EntityId order) => world.Has(order, _isLetGo);

    private void FindRepeating(WorldView world, EntityId user, List<EntityId> orders)
    {
        if (!world.Exists(user))
        {
            return;
        }
        world.FindStack(user, _abilities.Options.Orders.Line, orders);
        orders.RemoveAll(order => !(world.GetParameters(order) is UseAbility use && Repeats(world, order, use)));
    }

    /// <inheritdoc cref="Abilities.ReplaceNextUse"/>
    public Refusal? ReplaceNextUse(World world, EntityId user, AbilityDefinition ability, IReadOnlyList<DefinitionId>? of, bool onlyOrdered)
    {
        world.TryAttach(new Attach(user, new ReplacesNextUse(_abilities.ReferenceOf(ability)) { Of = of ?? [], OnlyOrdered = onlyOrdered }), out _, out Refusal? refusal);
        return refusal;
    }

    /// <inheritdoc cref="Abilities.FindNextUse"/>
    public static ReplacesNextUse? FindNextUse(WorldView world, EntityId user, out EntityId rule)
    {
        rule = default;
        if (!world.Exists(user))
        {
            return null;
        }
        using RentedList<EntityId> waiting = new();
        world.FindStack(user, ReplacesNextUseRule.Waiting, waiting.List);
        if (waiting.List.Count == 0)
        {
            return null;
        }
        rule = waiting.List[0];
        return (ReplacesNextUse)world.GetParameters(rule);
    }

    /// <inheritdoc cref="Abilities.TakeBackNextUse(World, EntityId)"/>
    public static void TakeBackNextUse(World world, EntityId user)
    {
        world.Land();
        if (FindNextUse(world.View, user, out EntityId waiting) is not null)
        {
            world.End(waiting);
            world.Land();
        }
    }

    /// <inheritdoc cref="Abilities.TakeBackNextUse(RuleContext, EntityId)"/>
    public static void TakeBackNextUse(RuleContext rule, EntityId user)
    {
        if (FindNextUse(rule.World, user, out EntityId waiting) is not null)
        {
            rule.End(waiting);
        }
    }
}
