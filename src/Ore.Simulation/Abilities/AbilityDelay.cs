// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What happens some time after the effect, once or several times, whatever the user does meanwhile. Its numbers are those of the user when it began, or when the
/// shot left that ended there.</summary>
public sealed record AbilityDelay
{
    /// <summary>The most times that there can be, whatever the formula says.</summary>
    public const int MostTimes = 1000;

    /// <summary>The most times where something in <see cref="Do"/> reads <c>turn</c>, since its numbers are then kept for each.</summary>
    public const int MostTimesByTurn = AbilityChain.MostTurns;

    /// <summary>Seconds until the first time, or null for as long as <see cref="Every"/>, or without that as the sign stands.</summary>
    public Formula? After { get; init; }

    /// <summary>Seconds between two times. It goes with <see cref="Times"/>.</summary>
    public Formula? Every { get; init; }

    /// <summary>How many times in all, or null for one.</summary>
    public Formula? Times { get; init; }

    /// <summary>What ends those that have not come yet: <c>user</c> or <c>target</c> when they die or leave the world, the user also when they are away, or <c>action</c>
    /// with <see cref="AbilityDefinition.Lasts"/>. Null lets them all come.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public IReadOnlyList<string>? Until { get; init; }

    /// <summary>How far from the target or the point it happens each time, in metres: at a place drawn at random, evenly over the circle, and behind no wall. Null for just there.</summary>
    public Formula? Scatter { get; init; }

    /// <summary>The sign that stands before each time where it is going to happen, or null.</summary>
    public AbilityTelegraph? Telegraph { get; init; }

    /// <summary>Whether it happens at places, which nobody is the target of.</summary>
    internal bool IsAtPlaces => Scatter is not null || Telegraph is not null;

    /// <summary>What happens each time. Formulas in it can read <c>turn</c>, which is 1 for the first.</summary>
    public required IReadOnlyList<AbilityEffect> Do { get; init; }
}

/// <summary>A sign that tells where something is going to happen, so that whoever sees it can go away.</summary>
public sealed record AbilityTelegraph
{
    /// <summary>The entity that is the sign, which has a volume. If it is removed early, nothing happens there.</summary>
    public required DefinitionReference<EntityDefinition> Create { get; init; }

    /// <summary>How many seconds before it happens the sign appears. From then on the place is settled.</summary>
    public required float Seconds { get; init; }
}

/// <param name="After">Seconds until the first time.</param>
/// <param name="Every">Seconds between two times, or 0 for one that comes once.</param>
/// <param name="Count">How many times there are.</param>
/// <param name="Scatter">How far from the target or the point the places are, in metres.</param>
[method: JsonConstructor]
internal readonly record struct DelayTimes(float After, float Every, int Count, float Scatter)
{
    /// <summary>Those that come within some seconds, or at their end.</summary>
    public DelayTimes Within(float seconds, int ticksPerSecond)
    {
        double left = seconds + (0.5 / ticksPerSecond) - After;
        return left < 0 ? this with { Count = 0 } : Every > 0 ? this with { Count = (int)Math.Min(Count, 1 + Math.Floor(left / Every)) } : this;
    }
}

/// <summary>The numbers of shots that leave their user later than they were made.</summary>
/// <param name="Count">How many there are.</param>
/// <param name="Within">How far they look for somebody, or 0.</param>
/// <param name="Most">How many share them.</param>
/// <param name="Straying">How they stray.</param>
/// <param name="Hit">What each takes along.</param>
internal sealed record KeptShots(int Count, float Within, int Most, ProjectileStraying Straying, AbilityShot Hit);

/// <summary>The numbers of a delay from when it began.</summary>
/// <param name="Times">When it happens, or null if that reads the target and so is worked out where it begins.</param>
/// <param name="Turns">The numbers of its effects each time, or once if they are the same each time.</param>
internal sealed record KeptDelay(DelayTimes? Times, IReadOnlyList<AbilityShot> Turns)
{
    public AbilityShot this[int turn] => Turns[Math.Min(turn, Turns.Count) - 1];
}

/// <summary>On an entity that is there while effects are still to come, and is the means of their blows.</summary>
/// <param name="Kept">The ability with its numbers.</param>
/// <param name="Effect">Which of the kept effects it is.</param>
/// <param name="IsOfHit">Whether it is among those of <see cref="AbilityDefinition.OnHit"/>.</param>
/// <param name="Times">When it happens.</param>
/// <param name="Target">To whom, who may be gone later, or the default for a point.</param>
/// <param name="At">The point, or the middle of the target as it began.</param>
/// <param name="Aimed">The same on the ground.</param>
/// <param name="From">From where its blows push.</param>
/// <param name="Source">Who strikes, if it is not the user.</param>
/// <param name="ShootsWith">As in <see cref="EffectAim.ShootsWith"/>.</param>
/// <param name="IsOfDeath">As in <see cref="EffectAim.IsOfDeath"/>.</param>
/// <param name="IsOnGround">As in <see cref="EffectAim.IsOnGround"/>.</param>
/// <param name="IsForTheDead">Whether the target is a dead one, who is none any more once they live.</param>
/// <param name="Share">As in <see cref="EffectAim.Share"/>.</param>
internal sealed record DelayedEffects(
    AbilityShot Kept, int Effect, bool IsOfHit, DelayTimes Times, EntityId Target, Vector3 At, Vector3 Aimed, Vector3 From, EntityId? Source, EntityId ShootsWith, bool IsOfDeath, bool IsOnGround, bool IsForTheDead,
    float Share) : RuleParameters, IContinuesUse;

/// <param name="Done">How many times it has happened.</param>
/// <param name="At">Where the middle of the target was the last time.</param>
/// <param name="Aimed">The same on the ground.</param>
/// <param name="SignsUntil">The tick in which the last of its signs ends.</param>
internal readonly record struct DelayState(int Done, Vector3 At, Vector3 Aimed, long SignsUntil);

internal enum DelayTimer
{
    First,
    Again,
    Over,
}

internal sealed class DelayedRule(Abilities abilities)
    : Rule<DelayedEffects, DelayState>, IReactTo<Attached>, IReactTo<Ended>, IReactToTimer<DelayTimer>, IReactToWatched<Died>, IReactToWatched<Left>, IReactToWatched<Removed>
{
    private readonly Abilities _abilities = abilities;

    protected internal override bool EndsWhenItThrows => true;

    public void React(RuleContext rule, in Ended happened) => OwnEntity.EndWith(rule, happened);

    public void React(RuleContext rule, in Attached happened)
    {
        DelayedEffects delayed = Parameters(rule);
        SetState(rule, new(0, delayed.At, delayed.Aimed, 0));
        AbilityDelay delay = EffectOf(delayed).Effect.Delayed!;
        IReadOnlyList<string> until = delay.Until ?? [];
        if ((until.Contains(AbilityPlan.User) && !BeginsWith(rule, delayed.Kept.User, isForTheDead: false))
            || (until.Contains(AbilityPlan.Target) && delayed.Target != default && !BeginsWith(rule, delayed.Target, delayed.IsForTheDead)))
        {
            rule.Remove(rule.Owner);
            return;
        }
        float first = delayed.Times.After - (delay.Telegraph?.Seconds ?? 0);
        if (delay.Telegraph is not null && first * rule.World.TicksPerSecond < 0.5f)
        {
            ReactToTimer(rule, DelayTimer.First, 1);
            return;
        }
        rule.StartTimer(DelayTimer.First, first);
    }

    public void ReactToTimer(RuleContext rule, DelayTimer timer, int times)
    {
        if (timer == DelayTimer.Over)
        {
            rule.Remove(rule.Owner);
            return;
        }
        DelayedEffects delayed = Parameters(rule);
        DelayState state = FindTarget(rule.World, delayed, State(rule), out EntityId target);
        state = state with { Done = state.Done + 1 };
        SetState(rule, state);
        PlannedEffect effect = EffectOf(delayed);
        if (effect.Effect.Delayed!.IsAtPlaces && (!effect.NeedsShooter || _abilities.CanShoot(rule.World, delayed.Kept.User)))
        {
            Vector3 place = FindPlace(rule, state.Aimed, delayed.Times.Scatter);
            if (effect.Effect.Delayed.Telegraph is not null)
            {
                state = state with { SignsUntil = Math.Max(state.SignsUntil, rule.World.Tick + effect.Announce(rule, delayed, state.Done, place)) };
                SetState(rule, state);
            }
            else
            {
                effect.TakeDelayed(rule, delayed, state with { At = place, Aimed = place }, default);
            }
        }
        else if (!effect.Effect.Delayed.IsAtPlaces)
        {
            effect.TakeDelayed(rule, delayed, state, target);
        }
        if (state.Done >= delayed.Times.Count || (target == default && delayed.Target != default && effect.Inner.All(static one => one.NeedsTarget && one.Shooting is null)))
        {
            if (state.SignsUntil <= rule.World.Tick)
            {
                rule.Remove(rule.Owner);
                return;
            }
            // Its signs end with it, so it stays until the last has had its effect.
            rule.StopTimer(DelayTimer.Again);
            rule.StartTimer(DelayTimer.Over, (float)(state.SignsUntil + 1 - rule.World.Tick) / rule.World.TicksPerSecond);
        }
        else if (timer == DelayTimer.First)
        {
            rule.StartTimer(DelayTimer.Again, delayed.Times.Every, repeat: true);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Died happened) => rule.Remove(rule.Owner);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened) => rule.Remove(rule.Owner);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Left happened)
    {
        DelayedEffects delayed = Parameters(rule);
        if (!happened.KeepsBonds && watched == delayed.Kept.User && EffectOf(delayed).Effect.Delayed!.Until!.Contains(AbilityPlan.User))
        {
            rule.Remove(rule.Owner);
        }
    }

    /// <summary>Ends those of an action that goes on only with its recovery.</summary>
    public static void EndWithAction(RuleContext action, Abilities abilities)
    {
        using RentedList<EntityId> begun = new();
        action.World.FindRulesAttachedBy(action.Id, begun.List);
        foreach (EntityId one in begun.List)
        {
            if (action.World.GetParameters(one) is DelayedEffects delayed && abilities.PlanOf(delayed.Kept.Ability.Definition).All[delayed.Effect].Effect.Delayed?.Until?.Contains(AbilityPlan.Action) == true)
            {
                action.Remove(action.World.GetOwner(one));
            }
        }
    }

    private bool BeginsWith(RuleContext rule, EntityId who, bool isForTheDead) =>
        rule.World.Exists(who) && _abilities.IsDead(rule.World, who) == isForTheDead && rule.Watch(who);

    // Whoever has died is no target any more, but it happens where they lie. Whoever is away or gone was last where they were the time before.
    private DelayState FindTarget(WorldView world, DelayedEffects delayed, in DelayState state, out EntityId target)
    {
        target = default;
        EntityId who = delayed.Target;
        if (who == default || !world.Exists(who) || world.IsAway(who) || !PlannedEffect.TryGetAim(world, delayed.Kept.User, who, out TargetShape shape))
        {
            return state;
        }
        target = _abilities.IsDead(world, who) == delayed.IsForTheDead ? who : default;
        // A sign is on the ground, where somebody on a jump comes down.
        Vector3 bottom = EffectOf(delayed).Effect.Delayed!.IsAtPlaces && world.TryGetJump(who, out CurrentJump jump) ? jump.Landing.Position : shape.OnGround;
        return state with { At = shape.Middle, Aimed = bottom };
    }

    // Behind no wall, as what falls out of something there.
    private static Vector3 FindPlace(RuleContext rule, Vector3 middle, float scatter)
    {
        if (scatter == 0)
        {
            return middle;
        }
        (float sin, float cos) = MathF.SinCos((float)rule.Random.NextDouble() * MathF.Tau);
        float distance = scatter * MathF.Sqrt((float)rule.Random.NextDouble());
        return rule.World.TryMoveAlong(default, new(middle), middle + (new Vector3(sin, 0, cos) * distance), out NavigationPlace place) ? place.Position : middle;
    }

    private PlannedEffect EffectOf(DelayedEffects delayed) => EffectOf(_abilities, delayed);

    internal static PlannedEffect EffectOf(Abilities abilities, DelayedEffects delayed) =>
        abilities.PlanOf(delayed.Kept.Ability.Definition).GetEffect(delayed.Effect, delayed.IsOfHit);
}
