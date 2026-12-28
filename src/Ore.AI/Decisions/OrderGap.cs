// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Says whether an order lets an ability that takes time come before it now.</summary>
internal static class OrderGap
{
    /// <summary>Whether whatever the actor does by order of somebody else, or by a stick, waits for an ability that takes time.</summary>
    public static bool IsOpen(in DecisionContext context, BetweenOrders between)
    {
        (WorldView world, EntityId actor) = (context.World, context.Actor);
        bool isUsing = Abilities.TryGetProgress(world, actor, out AbilityProgress progress);
        if (context.IsSteered)
        {
            return false;
        }
        if (context.Below == default)
        {
            return true;
        }
        bool isBrokenOff = between.Attack == AttackGap.AtOnce && world.GetParameters(context.Below) is UseAbility { IsOnce: false, IsAutocast: false, Ability.Definition.Repeats: true };
        if (isUsing && ((progress.Stage != AbilityStage.Recovery && !isBrokenOff) || context.Options.Abilities!.HasWaitingUse(world, actor)))
        {
            return false;
        }
        switch (world.GetParameters(context.Below))
        {
            case UseAbility { IsAutocast: true }:
                return false;
            case UseAbility use:
                bool repeats = use.Ability.Definition.Repeats && !use.IsOnce;
                return isUsing ? between.Attack is not null || !repeats
                    : repeats && between.Attack is not null && !Abilities.IsUnderWay(world, actor) && !world.TryGetWalk(actor, out _);
            case MoveTo:
                return between.Walk;
            default:
                return context.Options.MayWait?.Invoke(world, context.Below) == true;
        }
    }
}
