// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>Takes one order out of the line of somebody before it has begun, see <see cref="ActorOrders.TakeOut"/>. Those before and after it stay. A wait can have begun, and the step after it
/// begins then.</summary>
/// <param name="Step">The step.</param>
public readonly record struct TakeOutOrder(EntityId Step);

/// <summary>On the <see cref="RuleParameters"/> of an order that can also be taken out once it has begun, such as a wait. It then ends as finished, and the next one begins.</summary>
public interface ITakenOutAnyTime;

internal sealed class TakeOutOrders() : OrderKind<TakeOutOrder>(new("ore:take-out"))
{
    private static readonly Refusal NoWaitingStep = new("this order does not wait") { Kind = new("ore:no-waiting-step") };

    protected internal override Refusal? Check(WorldView world, EntityId who, in TakeOutOrder order) =>
        !world.Exists(who) ? Refusal.Gone
            : (world.IsWaitingStep(order.Step) || HasBegunAndCanGo(world, order.Step)) && world.GetOwner(order.Step) == who ? null : NoWaitingStep;

    protected internal override Refusal? Give(World world, EntityId who, in TakeOutOrder order, out EntityId started)
    {
        started = default;
        // It may have been asked for just before.
        world.Land();
        if (Check(world.View, who, order) is { } refusal)
        {
            return refusal;
        }
        // Whatever else has begun was refused. Only an order that is finished lets the next one begin.
        world.End(order.Step, world.View.IsWaitingStep(order.Step) ? EndReason.Cancelled : EndReason.Finished);
        world.Land();
        return null;
    }

    private static bool HasBegunAndCanGo(WorldView world, EntityId step) => world.IsRule(step) && world.Exists(step) && world.GetParameters(step) is ITakenOutAnyTime;

    protected internal override OrderNote Describe(WorldView world, in TakeOutOrder order) => default;
}
