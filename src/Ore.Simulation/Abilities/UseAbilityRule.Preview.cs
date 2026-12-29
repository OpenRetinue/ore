// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Abilities;

/// <content>Says what a use would do, for a preview. Only a screen asks.</content>
internal sealed partial class UseAbilityRule : IPreviewStep<UseAbility>
{
    [IgnoreAllocation]
    public StepOutline Preview(EntityId order, UseAbility parameters, EntityId owner, WorldView world)
    {
        if (parameters.Set is not { } set || !Abilities.HasToChangeSet(world, owner, set) || Abilities.CheckSet(world, owner, set) is not null)
        {
            return PreviewWithSet(order, parameters, owner, world);
        }
        StepOutline outline = world.AsIf(new AsIf { Sets = [new(owner, set)] }, view => PreviewWithSet(order, parameters, owner, view));
        float switches = world.GetSwitchSeconds(owner);
        return outline with { Seconds = outline.Seconds + switches, EffectAfter = outline.EffectAfter + switches };
    }

    [IgnoreAllocation]
    private StepOutline PreviewWithSet(EntityId step, UseAbility parameters, EntityId owner, WorldView world)
    {
        AbilityDefinition ability = parameters.Ability.Definition;
        bool repeats = _abilities.Orders.Repeats(world, step, parameters) && !HasNext(world, step, owner, parameters, onlyAfterIt: true);
        AbilityOrderState state = world.TryGetState(step, out AbilityOrderState present) ? present : default;
        bool isAtWork = world.TryResolve(state.Action, out _);
        (double effectAfter, double seconds) = isAtWork ? FindSecondsLeft(world, owner) : FindSeconds(world, owner, parameters);
        return new()
        {
            What = ability.Id,
            Target = parameters.Target.Who,
            Walk = isAtWork ? null : FindWalk(world, owner, parameters),
            Seconds = seconds,
            EffectAfter = state.Uses > 0 ? 0 : effectAfter,
            Costs = state.HasPaid ? [] : FindCosts(world, owner, ability),
            ReadyIn = Abilities.TryGetCooldown(world, owner, ability, out CooldownLeft left) ? left.Seconds : 0,
            RefusedUntilReady = AbilityReasons.CoolingDown,
            Cooldown = state.HasPaid ? 0 : _abilities.GetCooldown(world, owner, ability) ?? 0,
            Unforeseen = (repeats ? Unforeseen.Repeats : Unforeseen.None) | (MovesUser(ability) ? Unforeseen.NotSaid : Unforeseen.None),
        };
    }

    // Such as a leap, whose end is known only when it begins.
    private static bool MovesUser(AbilityDefinition ability) =>
        ability.Do.Any(static effect => effect.To == AbilityPlan.User && effect.Attach is Jump or JumpTo or Fling);

    [IgnoreAllocation]
    private Walk? FindWalk(WorldView world, EntityId owner, UseAbility order)
    {
        AbilityDefinition ability = order.Ability.Definition;
        if (ability.IsImmediate || order.InPlace || _abilities.IsInDirection(ability, order.Target) || Abilities.IsForOneself(owner, order.Target)
            || _abilities.GetRange(world, owner, ability) is not { } most || _abilities.CheckReach(world, owner, ability, order.Target, isAtEffect: false, order.Item) is null
            || AbilityReach.PlaceOf(world, order.Target) is not { } place)
        {
            return null;
        }
        // The run ends nearer than the walk before it.
        (float distance, _) = ability.RunsIn is { } run ? FindDistance(world, owner, ability, order.Target, run.To, least: null)
            : FindDistance(world, owner, ability, order.Target, most, _abilities.GetLeastRange(world, owner, ability));
        float speed = _abilities.GetSpeed(world, owner);
        Approach approach = order.Target.Point is null && world.TryGetPlace(order.Target.Who, out _) ? new(order.Target.Who, distance, speed) : new(place, distance, speed);
        return approach.FindWalk(world);
    }

    private (double Effect, double All) FindSeconds(WorldView world, EntityId owner, UseAbility order)
    {
        if (order.Ability.Definition.IsImmediate)
        {
            return (0, 0);
        }
        AbilityTimes times = _abilities.GetTimes(world, owner, order.Ability.Definition, order.Target.Who);
        return (times.WindUp, times.WindUp + times.Lasts + times.Recovery);
    }

    /// <summary>What is left of the ability that somebody is at, until its effect and until its end.</summary>
    internal static (double Effect, double All) FindSecondsLeft(WorldView world, EntityId owner)
    {
        if (!Abilities.TryGetProgress(world, owner, out AbilityProgress progress) || !world.TryFindRule(owner, out _, out AbilityAction? action))
        {
            return (0, 0);
        }
        double left = Math.Max(0, progress.StageSeconds - progress.Seconds);
        return progress.Stage switch
        {
            AbilityStage.WindUp => (left, left + progress.Lasts + action.Recovery),
            AbilityStage.Lasts => (0, left + action.Recovery),
            _ => (0, left),
        };
    }

    [IgnoreAllocation]
    private StepCost[] FindCosts(WorldView world, EntityId owner, AbilityDefinition ability) =>
        [.. _abilities.GetCosts(world, owner, ability).Select(cost =>
        {
            Amount amount = _abilities.Amounts[cost.Name];
            EntityId payer = cost.Of == AbilityHolder.Group ? Abilities.GroupOf(world, owner) : owner;
            return new StepCost(amount, payer != default && world.Has(payer, amount) ? payer : default, cost.Cost);
        })];
}
