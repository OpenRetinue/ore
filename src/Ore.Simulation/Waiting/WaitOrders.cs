// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.Simulation.Waiting;

/// <summary>The setup call for orders that wait.</summary>
public static class WaitRules
{
    /// <summary>Adds the order <c>ore:wait</c>, with which somebody waits in their line for a step of somebody else, a state or a time.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="orders">Its orders.</param>
    /// <param name="abilities">Its abilities.</param>
    /// <param name="statuses">Its statuses.</param>
    /// <param name="options">How it lets somebody wait, or null for the defaults.</param>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="WaitOptions.MostSeconds"/> is not above 0 and finite.</exception>
    public static WaitOrders AddWaitOrders(this GameSetup setup, ActorOrders orders, Abilities.Abilities abilities, GameStatuses statuses, WaitOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(abilities);
        ArgumentNullException.ThrowIfNull(statuses);
        options ??= new();
        WaitOrderKind.ThrowIfNoTime(options.MostSeconds, nameof(options));
        TellOperation<WaitPlaced> placed = new(static told => told.World);
        setup.Rules.AddOperation("waiting:placed", placed);
        setup.Rules.AddEngineRule(WaitRule.Name, 1, new WaitRule(orders.Line, [.. options.Conditions]));
        setup.Rules.AddEngineRule(AwaitsRule.Name, 1, new AwaitsRule(), WaitForms.Default.AwaitsState);
        return new WaitOrders(new WaitOrderKind(orders, abilities, statuses, options, placed));
    }
}

/// <summary>The orders to wait, from <see cref="WaitRules.AddWaitOrders"/>.</summary>
public sealed class WaitOrders
{
    internal WaitOrders(OrderKind<WaitOrder> wait) => Wait = wait;

    /// <summary>To wait where they stand. They keep their reactions meanwhile. If the wait fails, the steps after it end as after any step that has failed.</summary>
    public OrderKind<WaitOrder> Wait { get; }

    /// <summary>What a wait is about and how long it has lasted.</summary>
    /// <param name="world">The world.</param>
    /// <param name="step">An order.</param>
    /// <param name="wait">The wait.</param>
    /// <returns>Whether the order exists and is a wait.</returns>
    public static bool TryGet(WorldView world, EntityId step, out PresentWait wait)
    {
        ArgumentNullException.ThrowIfNull(world);
        wait = default;
        if (!world.IsRule(step) || !world.Exists(step) || world.GetParameters(step) is not WaitStep present)
        {
            return false;
        }
        Awaits? awaits = world.Exists(present.Memory) ? world.GetParameters(present.Memory) as Awaits : null;
        wait = new(awaits?.Order ?? default, awaits?.Owner ?? default, present.Target, present.TargetHas, present.Seconds)
        {
            SecondsSoFar = world.GetSecondsOfTimer(step, WaitTimer.Over),
            IsDone = awaits is not null && world.TryGetState(present.Memory, out AwaitsState state) && state.Outcome == AwaitedOutcome.Done,
        };
        return true;
    }
}

internal sealed class WaitOrderKind(ActorOrders orders, Abilities.Abilities abilities, GameStatuses statuses, WaitOptions options, TellOperation<WaitPlaced> placed)
    : OrderKind<WaitOrder>(new(WaitRule.Name))
{
    private readonly ActorOrders _orders = orders;
    private readonly Abilities.Abilities _abilities = abilities;
    private readonly GameStatuses _statuses = statuses;
    private readonly WaitOptions _options = options;
    private readonly TellOperation<WaitPlaced> _placed = placed;

    internal static void ThrowIfNoTime(float seconds, string name)
    {
        if (!(seconds > 0 && float.IsFinite(seconds)))
        {
            throw new ArgumentOutOfRangeException(name, seconds, "A wait lasts more than 0 seconds and has an end.");
        }
    }

    protected internal override Refusal? Check(WorldView world, EntityId who, in WaitOrder order) =>
        TryMake(world, who, order, out WaitStep step, out Awaits? awaits) is { } refusal ? refusal
            // Without its memory a wait for a step looks like one for a state of the target, who can be dead or have the state already.
            : world.Check(Place(who, awaits is null ? step : step with { Target = default }, order));

    protected internal override Refusal? Give(World world, EntityId who, in WaitOrder order, out EntityId started)
    {
        started = default;
        if (TryMake(world.View, who, order, out WaitStep step, out Awaits? awaits) is { } wrong)
        {
            return wrong;
        }
        Refusal? refusal;
        if (awaits is null)
        {
            _ = world.TryAttach(Place(who, step, order), out started, out refusal);
            return refusal;
        }
        // The one that remembers comes first, so that a wait whose turn is now finds it. It learns afterwards with which step it ends.
        if (!world.TryAttach(new Attach(world.Entity, awaits), out EntityId memory, out refusal))
        {
            return refusal;
        }
        if (world.TryAttach(Place(who, step with { Memory = memory }, order), out started, out refusal))
        {
            world.Request(_placed, new WaitPlaced(world.Entity, memory, started));
        }
        else
        {
            world.End(memory);
        }
        world.Land();
        return refusal;
    }

    protected internal override OrderNote Describe(WorldView world, in WaitOrder order) => new(
        order.For.Order == default ? order.For.Target : world.IsRule(order.For.Order) ? world.GetOwner(order.For.Order) : default,
        What: order.For.TargetHas?.Name ?? default,
        Number: order.For.Time);

    private static Attach Place(EntityId who, WaitStep step, in WaitOrder order) => new(who, step) { Placing = order.IsAdded ? Placing.AsStep : Placing.Replace };

    private Refusal? TryMake(WorldView world, EntityId who, in WaitOrder order, out WaitStep step, out Awaits? awaits)
    {
        WaitFor what = order.For;
        float seconds = what.Time ?? order.MostSeconds ?? _options.MostSeconds;
        ThrowIfNoTime(seconds, nameof(order));
        if (what.TargetHas is { } state)
        {
            ThrowIfUnknown(state);
        }
        step = new(default, what.Target, seconds) { TargetHas = what.TargetHas };
        awaits = null;
        if (!world.Exists(who))
        {
            return Refusal.Gone;
        }
        if (what.Order == default)
        {
            return what.Time is null && what.Target == default ? throw new ArgumentException("The order does not say what to wait for.", nameof(order)) : null;
        }
        if (!IsStepOfAnother(world, who, what.Order))
        {
            return WaitRefusals.Nothing;
        }
        if (!order.IsAdded && LeadsTo(world, what.Order, who, []))
        {
            return WaitRefusals.Circle;
        }
        UseAbility? use = world.GetParameters(what.Order) as UseAbility;
        EntityId target = use?.Target.Who ?? default;
        if (what.TargetHas is not null && target == default)
        {
            return WaitRefusals.Nothing;
        }
        step = step with { Target = target };
        awaits = new Awaits(what.Order, world.GetOwner(what.Order), target, use?.Ability.Id, use is not null && _abilities.PlanOf(use.Ability.Definition).Do.Any(static effect => effect.Effect.Shoot is not null));
        return null;
    }

    private void ThrowIfUnknown(NamedState state)
    {
        if (state.IsCondition ? !_options.Conditions.Any(condition => condition.Name == state.Name.Value) : !_statuses.All.Any(status => status.Id == state.Name || status.Kind == state.Name))
        {
            throw new ArgumentException(state.IsCondition ? $"The game lets nobody wait for the condition '{state.Name}'." : $"There is no status and no kind of them '{state.Name}'.", nameof(state));
        }
    }

    private bool IsStepOfAnother(WorldView world, EntityId who, EntityId order)
    {
        if (!world.IsRule(order) || !world.Exists(order) || world.GetOwner(order) == who)
        {
            return false;
        }
        using RentedList<EntityId> line = new();
        world.FindStack(world.GetOwner(order), _orders.Line, line.List);
        return line.List.Contains(order);
    }

    // Whether an order, one before it in its line or one that these wait for is an order of somebody. One that is added at the end can close no circle.
    private bool LeadsTo(WorldView world, EntityId order, EntityId who, HashSet<EntityId> seen)
    {
        EntityId owner = world.GetOwner(order);
        if (owner == who)
        {
            return true;
        }
        List<EntityId> line = [];
        world.FindStack(owner, _orders.Line, line);
        foreach (EntityId step in line)
        {
            if (WaitOrders.TryGet(world, step, out PresentWait wait) && world.Exists(wait.Order) && seen.Add(wait.Order) && LeadsTo(world, wait.Order, who, seen))
            {
                return true;
            }
            if (step == order)
            {
                break;
            }
        }
        return false;
    }
}
