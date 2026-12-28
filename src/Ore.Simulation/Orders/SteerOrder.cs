// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>Lets somebody go in a direction by a <see cref="Movement.Steer"/> as long as a stick or a key is held, see <see cref="ActorOrders.Steer"/>.</summary>
/// <param name="Direction">Where to, as an angle like in <see cref="Turning"/>.</param>
/// <param name="Speed">In metres per second, more than 0.</param>
public readonly record struct SteerOrder(float Direction, float Speed)
{
    /// <inheritdoc cref="Movement.Walk.Precedence"/>
    public int Precedence { get; init; }
}

internal sealed class SteerOrders(StackId line) : OrderKind<SteerOrder>(new("ore:steer"))
{
    // In radians, about 2 degrees. A stick is never quite still.
    private const float LeastTurn = 0.035f;
    private const float LeastShareOfSpeed = 0.05f;

    protected internal override bool LastsWhileHeld => true;

    protected internal override Refusal? Check(WorldView world, EntityId who, in SteerOrder order) => world.Exists(who) ? world.Check(Make(who, order)) : Refusal.Gone;

    protected internal override Refusal? Give(World world, EntityId who, in SteerOrder order, out EntityId started)
    {
        started = default;
        world.Land();
        if (!world.Exists(who))
        {
            return Refusal.Gone;
        }
        if (FindLike(world.View, who, order) is var present && present != default)
        {
            EndOrders(world, who);
            started = present;
            return null;
        }
        Attach steer = Make(who, order);
        if (world.Check(steer) is { } refusal)
        {
            return refusal;
        }
        EndOrders(world, who);
        world.TryAttach(steer, out started, out Refusal? why);
        return why;
    }

    protected internal override OrderNote Describe(WorldView world, in SteerOrder order) => default;

    private static Attach Make(EntityId who, in SteerOrder order) => new(who, new Steer(order.Direction, order.Speed) { Precedence = order.Precedence });

    private static EntityId FindLike(WorldView world, EntityId who, in SteerOrder order)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(who, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is Steer steer && steer.Precedence == order.Precedence && world.GetAttachedBy(rule) == default)
            {
                (float direction, float speed) = world.TryGetState(rule, out SteerState state) && state.IsRenewed ? (state.Direction, state.Speed) : (steer.Direction, steer.Speed);
                if (MathF.Abs(MathF.IEEERemainder(order.Direction - direction, MathF.Tau)) < LeastTurn && MathF.Abs(order.Speed - speed) < LeastShareOfSpeed * order.Speed)
                {
                    return rule;
                }
            }
        }
        return default;
    }

    // Also those of a rule, which would walk against the stick.
    private void EndOrders(World world, EntityId who)
    {
        using RentedList<EntityId> orders = new();
        world.View.FindStack(who, line, orders.List);
        if (orders.List.Count == 0)
        {
            return;
        }
        foreach (EntityId order in orders.List)
        {
            world.End(order);
        }
        world.Land();
    }
}
