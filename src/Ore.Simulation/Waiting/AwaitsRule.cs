// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Waiting;

/// <summary>Remembers for a <see cref="WaitStep"/> what becomes of a step of somebody else. The world has it, since a step that has not had its turn hears nothing, and the one that it
/// waits for may be done and gone by then.</summary>
/// <param name="Order">The step.</param>
/// <param name="Owner">Whose step it is.</param>
/// <param name="Target">Whom it is aimed at, or the default.</param>
/// <param name="Ability">The ability that it uses, or null if it is no such step.</param>
/// <param name="Shoots">Whether that shoots at its effect.</param>
internal sealed record Awaits(EntityId Order, EntityId Owner, EntityId Target, DefinitionId? Ability, bool Shoots) : RuleParameters, IOnlyInPlay;

/// <param name="Outcome">What became of it.</param>
/// <param name="Step">The wait, once it is in its line.</param>
/// <param name="HadEffect">Whether the ability has come to its effect.</param>
/// <param name="Action">The action that had it, or the step itself for an immediate ability. Its shots come from that.</param>
/// <param name="HasStruck">Whether a shot has struck the target since the last look.</param>
/// <param name="HasHit">Whether a blow has hit the target.</param>
/// <param name="HasMissed">Whether a blow has missed the target since the last look.</param>
internal readonly record struct AwaitsState(AwaitedOutcome Outcome, WeakId Step, bool HadEffect, WeakId Action, bool HasStruck, bool HasHit, bool HasMissed);

internal enum AwaitedOutcome
{
    Open,
    Done,
    Failed,
    Missed,
    OwnerGone,
    TargetGone,
}

internal enum AwaitsTimer
{
    /// <summary>What the effect or a shot has caused has landed by then.</summary>
    Look,
}

/// <summary>A wait is in its line.</summary>
/// <param name="World">The entity of the world.</param>
/// <param name="Memory">The <see cref="Awaits"/> that remembers for it.</param>
/// <param name="Step">The wait.</param>
internal readonly record struct WaitPlaced(EntityId World, EntityId Memory, EntityId Step);

[JsonSerializable(typeof(AwaitsState))]
internal sealed partial class WaitForms : JsonSerializerContext;

internal sealed class AwaitsRule : Rule<Awaits, AwaitsState>, IReactTo<Attached>, IReactTo<WaitPlaced>, IReactToTimer<AwaitsTimer>, IReactToWatched<Ended>, IReactToWatched<Left>, IReactToWatched<Removed>,
    IReactToWatched<AbilityUsed, AsSource>, IReactToWatched<Attacked, AsSource>, IReactToWatched<ProjectileHit, AsSource>
{
    public const string Name = "ore:awaits";

    public static Refusal? RefusalOf(AwaitedOutcome outcome) => outcome switch
    {
        AwaitedOutcome.Failed => WaitRefusals.Failed,
        AwaitedOutcome.Missed => WaitRefusals.Missed,
        AwaitedOutcome.OwnerGone => WaitRefusals.OwnerGone,
        AwaitedOutcome.TargetGone => Refusal.Gone,
        _ => null,
    };

    public static bool IsLost(WorldView world, EntityId target) => target != default && (!world.Exists(target) || world.IsDead(target));

    public void React(RuleContext rule, in Attached happened)
    {
        Awaits awaits = Parameters(rule);
        if (!rule.Watch(awaits.Order) || !rule.Watch(awaits.Owner))
        {
            Conclude(rule, AwaitedOutcome.Failed);
        }
        else if (TryGetUse(rule, out AbilityOrderState use))
        {
            // Whether a blow of before has hit is not known any more.
            NoteEffect(rule, use);
            if (!awaits.Shoots || !MayStillHit(rule))
            {
                Conclude(rule, AwaitedOutcome.Done);
            }
        }
    }

    public void React(RuleContext rule, in WaitPlaced happened)
    {
        if (happened.Memory != rule.Id)
        {
            return;
        }
        if (rule.Watch(happened.Step))
        {
            SetState(rule, State(rule) with { Step = new(happened.Step) });
        }
        else
        {
            rule.End();
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Ended happened)
    {
        if (new WeakId(watched) == State(rule).Step)
        {
            rule.End();
        }
        else if (watched == Parameters(rule).Order && !State(rule).HadEffect)
        {
            Conclude(rule, OutcomeOf(rule, happened));
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Left happened)
    {
        if (watched == Parameters(rule).Owner && !State(rule).HadEffect)
        {
            Conclude(rule, AwaitedOutcome.OwnerGone);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened)
    {
        if (watched == Parameters(rule).Owner)
        {
            Conclude(rule, AwaitedOutcome.OwnerGone);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in AbilityUsed happened, AsSource role)
    {
        if (!State(rule).HadEffect && !happened.IsReaction && happened.Ability == Parameters(rule).Ability && TryGetUse(rule, out AbilityOrderState use))
        {
            NoteEffect(rule, use);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Attacked happened, AsSource role)
    {
        Awaits awaits = Parameters(rule);
        if (State(rule).HadEffect && awaits.Target != default && happened.Outcome.Context.Target == awaits.Target
            && happened.Outcome.Context.Ability == awaits.Ability && !happened.Outcome.Context.IsReaction)
        {
            SetState(rule, happened.Outcome.Hits ? State(rule) with { HasHit = true } : State(rule) with { HasMissed = true });
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in ProjectileHit happened, AsSource role)
    {
        if (State(rule).HadEffect && Parameters(rule).Target != default && happened.Body == Parameters(rule).Target && IsOfAction(rule, happened.Projectile))
        {
            SetState(rule, State(rule) with { HasStruck = true });
        }
    }

    public void ReactToTimer(RuleContext rule, AwaitsTimer timer, int times)
    {
        Awaits awaits = Parameters(rule);
        AwaitsState state = State(rule);
        bool mayStillHit = awaits.Shoots && MayStillHit(rule);
        bool isWell = state.HasHit || !state.HasMissed;
        bool isDone = !awaits.Shoots ? isWell : awaits.Target == default ? !mayStillHit : state.HasStruck && isWell;
        if (isDone)
        {
            Conclude(rule, AwaitedOutcome.Done);
        }
        else if (mayStillHit)
        {
            SetState(rule, state with { HasStruck = false, HasMissed = false });
            rule.StartTimer(AwaitsTimer.Look, 0);
        }
        else
        {
            Conclude(rule, IsLost(rule.World, awaits.Target) ? AwaitedOutcome.TargetGone : AwaitedOutcome.Missed);
        }
    }

    private static AwaitedOutcome OutcomeOf(RuleContext rule, in Ended happened) => happened.Reason switch
    {
        EndReason.Finished when Parameters(rule).Ability is null => AwaitedOutcome.Done,
        EndReason.OwnerDied or EndReason.OwnerWentDown or EndReason.OwnerLeft or EndReason.OwnerRemoved => AwaitedOutcome.OwnerGone,
        _ => happened.Why?.Kind == Refusal.Gone.Kind || IsLost(rule.World, Parameters(rule).Target) ? AwaitedOutcome.TargetGone : AwaitedOutcome.Failed,
    };

    private static void NoteEffect(RuleContext rule, in AbilityOrderState use)
    {
        SetState(rule, State(rule) with { HadEffect = true, Action = use.Action != default ? use.Action : new WeakId(Parameters(rule).Order) });
        rule.StartTimer(AwaitsTimer.Look, 0);
    }

    // One that waits still or sleeps finds the outcome here later.
    private static void Conclude(RuleContext rule, AwaitedOutcome outcome)
    {
        if (State(rule).Outcome != AwaitedOutcome.Open)
        {
            return;
        }
        SetState(rule, State(rule) with { Outcome = outcome });
        rule.StopTimer(AwaitsTimer.Look);
        if (!rule.World.TryResolve(State(rule).Step, out EntityId step) || !rule.World.IsAwake(step))
        {
            return;
        }
        if (RefusalOf(outcome) is { } why)
        {
            rule.Fail(why);
        }
        else
        {
            rule.End();
        }
    }

    // Whether the order has had an effect.
    private static bool TryGetUse(RuleContext rule, out AbilityOrderState use)
    {
        use = default;
        Awaits awaits = Parameters(rule);
        return awaits.Ability is not null && rule.Exists(awaits.Order) && rule.World.TryGetState(awaits.Order, out use) && use.Uses > 0;
    }

    private static bool MayStillHit(RuleContext rule)
    {
        EntityId action = State(rule).Action.Target;
        if (rule.Exists(action) && rule.World.TryGetState(action, out AbilityActionState state) && state.Stage != AbilityStage.Recovery)
        {
            return true;
        }
        using RentedList<EntityId> made = new();
        rule.World.FindRulesAttachedBy(action, made.List);
        foreach (EntityId one in made.List)
        {
            if (rule.World.GetParameters(one) is AbilityShot)
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsOfAction(RuleContext rule, EntityId projectile)
    {
        using RentedList<EntityId> rules = new();
        rule.World.FindRules(projectile, rules.List);
        foreach (EntityId one in rules.List)
        {
            if (rule.World.GetParameters(one) is AbilityShot && rule.World.GetAttachedBy(one) == State(rule).Action.Target)
            {
                return true;
            }
        }
        return false;
    }
}
