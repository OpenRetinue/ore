// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Abilities;

/// <summary>On the user for as long as something is there that their ability has left behind.</summary>
internal sealed record LeftBehind(DefinitionReference<AbilityDefinition> Ability, AbilityTarget Target, bool IsReaction) : RuleParameters;

/// <param name="Thing">The entity or the rule that is there.</param>
/// <param name="Rule">The rule whose end tells that it is gone: <see cref="AbilityMade"/> on an entity, or the rule itself.</param>
internal readonly record struct LeftBehindState(WeakId Thing, WeakId Rule);

/// <summary>On an entity that an ability has created.</summary>
internal sealed record AbilityMade(DefinitionId Ability, EntityId User, bool IsReaction, float? Seconds) : RuleParameters;

/// <summary>Who made the entity with which ability. It stays after a death, so that a creature that comes back still counts for whoever made it.
/// </summary>
internal readonly record struct MadeByAbility(DefinitionId Ability, WeakId User, bool IsReaction);

/// <summary>Ends another rule of the same owner after a time, also if the user of the ability is dead or gone.</summary>
internal sealed record AbilityLasts(EntityId Left, float Seconds) : RuleParameters;

internal enum LeftTimer
{
    Over,
}

[JsonSerializable(typeof(LeftBehindState))]
internal sealed partial class LeftForms : JsonSerializerContext;

// The time is counted on the entity, and it is bound to a target that ends it, so that it also ends if the user is dead or gone.
internal sealed class AbilityMadeRule : Rule<AbilityMade>, IReactTo<Attached>, IReactTo<Ended>, IReactToTimer<LeftTimer>
{
    protected internal override Lifetime? GetLifetime(AbilityMade parameters) => Lifetime.UntilDeath;

    public void React(RuleContext rule, in Attached happened)
    {
        if (Parameters(rule).Seconds is { } seconds)
        {
            rule.StartTimer(LeftTimer.Over, seconds, countsWhileAsleep: true);
        }
    }

    public void React(RuleContext rule, in Ended happened)
    {
        if (happened.Reason == EndReason.BondEnded)
        {
            rule.Remove(rule.Owner);
        }
    }

    public void ReactToTimer(RuleContext rule, LeftTimer timer, int times) => rule.Remove(rule.Owner);
}

internal sealed class AbilityLastsRule : Rule<AbilityLasts>, IReactTo<Attached>, IReactToTimer<LeftTimer>
{
    protected internal override Lifetime? GetLifetime(AbilityLasts parameters) => Lifetime.UntilRemoved;

    public void React(RuleContext rule, in Attached happened) =>
        rule.StartTimer(LeftTimer.Over, Parameters(rule).Seconds, countsWhileAsleep: true);

    public void ReactToTimer(RuleContext rule, LeftTimer timer, int times) => rule.End(Parameters(rule).Left);
}

internal sealed class LeftBehindRule(Abilities abilities)
    : Rule<LeftBehind, LeftBehindState>, IReactTo<Attached>, IReactTo<StartedRuleEnded>, IReactTo<Left>, IReactTo<Ended>
{
    private readonly Abilities _abilities = abilities;

    protected internal override Lifetime? GetLifetime(LeftBehind parameters) =>
        EndsWithUser(parameters) ? Lifetime.UntilDeath : Lifetime.UntilRemoved;

    // Once, when an ability leaves something behind.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        LeftBehind left = Parameters(rule);
        AbilityDefinition ability = left.Ability.Definition;
        AbilityLeaves leaves = ability.Leaves!;
        EntityId user = rule.Owner;
        float? seconds = null;
        float after = 0;
        FactScope scope = _abilities.RentScopeOf(rule.World, user, left.Target.Who, ability);
        try
        {
            seconds = leaves.Seconds is { } stays ? Math.Max(0, stays.Evaluate(scope)) : null;
            after = leaves.After is { } delay && delay.Evaluate(scope) is > 0 and < float.PositiveInfinity and var time ? time : 0;
        }
        finally
        {
            scope.Return();
        }
        (NavigationPlace Place, float Facing)? at = leaves.Placement is null ? PlaceFor(rule.World, user, left.Target)
            : _abilities.TryFindPlacement(rule.World, user, ability, left.Target, rule.Random, out (NavigationPlace, float) drawn) ? drawn
            : null;
        if (after == 0)
        {
            Arrive(rule, _abilities, left, user, seconds, at, static (rule, left, user) => Stays(left, isUserRemoved: !rule.World.Exists(user)), static (rule, state) => SetState(rule, state));
            return;
        }
        if (at is not { } there)
        {
            rule.End();
            return;
        }
        // On something of its own, since this rule sleeps while the user is dead.
        EntityId waiting = rule.Create(Transience.Pass(rule.World, user, new NewEntity()), Lasts.ByItself);
        rule.Attach(new Attach(waiting, new ComesLater(left, user, after, seconds, there.Place, there.Facing)) { BoundTo = EndsWith(left) }, out EntityId comes);
        SetState(rule, new(new WeakId(waiting), new WeakId(comes)));
    }

    private static IReadOnlyList<EntityId>? EndsWith(LeftBehind left) =>
        left.Ability.Definition.Leaves!.Until?.Contains(AbilityPlan.Target) == true && left.Target.Who != default ? [left.Target.Who] : null;

    /// <summary>Has it come, for a rule that ends it.</summary>
    /// <param name="rule">That rule, which ends if nothing comes.</param>
    /// <param name="abilities">The abilities.</param>
    /// <param name="left">What it is.</param>
    /// <param name="user">Whose it is, who may be gone.</param>
    /// <param name="seconds">How long it stays, or null.</param>
    /// <param name="place">Where it comes, or null for nowhere.</param>
    /// <param name="staysAlone">Whether it stays although that rule has ended while it came.</param>
    /// <param name="keep">Notes what has come.</param>
    [IgnoreAllocation]
    internal static void Arrive(
        RuleContext rule, Abilities abilities, LeftBehind left, EntityId user, float? seconds, (NavigationPlace Place, float Facing)? place,
        Func<RuleContext, LeftBehind, EntityId, bool> staysAlone, Action<RuleContext, LeftBehindState> keep)
    {
        AbilityDefinition ability = left.Ability.Definition;
        AbilityLeaves leaves = ability.Leaves!;
        EntityId target = left.Target.Who;
        IReadOnlyList<EntityId>? endsWith = EndsWith(left);
        if (leaves.Attach is { } parameters)
        {
            EntityId to = leaves.To == AbilityPlan.Target ? target : user;
            rule.Attach(new Attach(to, parameters) { BoundTo = endsWith, Source = AbilityOrigins.SeenBy(rule.World, user, ability) ?? (to == user ? user : null), Ability = ability.Id }, out EntityId use).IfRefused(static (rule, why) => rule.Fail(why));
            if (seconds is { } time)
            {
                rule.Attach(new Attach(to, new AbilityLasts(use, time)) { BoundTo = [use] }, out _).MayBeRefused();
            }
            keep(rule, new(new WeakId(use), new WeakId(use)));
            return;
        }
        if (place is not { } at)
        {
            rule.End();
            return;
        }
        WorldView world = rule.World;
        EntityMaker.Make(
            rule,
            abilities.Options.Entities,
            leaves.Create!.Definition,
            1,
            at,
            leaves.Within ?? abilities.Options.Entities.SpawnWithin,
            made =>
            {
                NewEntity known = made with
                {
                    Volume = leaves.CarriedBy is { } carrier && made.Volume is { } volume
                        ? new Volume(volume.Shape, carrier == AbilityPlan.Target ? target : user) { IsOnGround = volume.IsOnGround, IsByBody = volume.IsByBody }
                        : made.Volume,
                    States = [.. made.States, abilities.MadeBy.WithValue(new(ability.Id, new WeakId(user), left.IsReaction))],
                };
                return world.Exists(user) ? abilities.Change(world, user, known) : known;
            },
            (rule, made) =>
            {
                // What it did as it arrived can have ended this rule, which then no longer takes it away.
                bool isThere = rule.Exists(rule.Id);
                bool isTargetGone = endsWith is not null && (!rule.World.Exists(target) || abilities.Options.Life.IsDead(rule.World, target));
                if (isTargetGone || (!isThere && !staysAlone(rule, left, user)))
                {
                    rule.Remove(made);
                    return;
                }
                rule.Attach(new Attach(made, new AbilityMade(ability.Id, user, left.IsReaction, seconds)) { BoundTo = endsWith }, out EntityId origin);
                if (isThere)
                {
                    keep(rule, new(new WeakId(made), new WeakId(origin)));
                }
                AbilityOrigins.FindMakerInGroup(rule.World, made, out EntityId group);
                rule.Request(abilities.TellCreated, new AbilityCreated(made, user, ability.Id, group)).MayBeRefused();
            },
            static (rule, why) => rule.Fail(why));
    }

    // It is gone by itself, such as a creature that has died.
    public void React(RuleContext rule, in StartedRuleEnded happened)
    {
        if (new WeakId(happened.Rule) == State(rule).Rule)
        {
            SetState(rule, default);
            rule.End();
        }
    }

    public void React(RuleContext rule, in Left happened)
    {
        if (!happened.KeepsBonds && EndsWithUser(Parameters(rule)))
        {
            rule.End();
        }
    }

    public void React(RuleContext rule, in Ended happened)
    {
        if (!rule.World.TryResolve(State(rule).Thing, out EntityId thing)
            || Stays(Parameters(rule), happened.Reason == EndReason.OwnerRemoved))
        {
            return;
        }
        if (Parameters(rule).Ability.Definition.Leaves!.Attach is null || State(rule).Thing != State(rule).Rule)
        {
            rule.Remove(thing);
        }
        else
        {
            rule.End(thing);
        }
    }

    private static bool Stays(LeftBehind left, bool isUserRemoved) => isUserRemoved && !EndsWithUser(left) && !EndsWithAction(left);

    // The action of a user who is removed ends with them.
    private static bool EndsWithAction(LeftBehind left) => left.Ability.Definition.Leaves?.Until?.Contains(AbilityPlan.Action) == true;

    private static bool EndsWithUser(LeftBehind left) => left.Ability.Definition.Leaves?.Until?.Contains(AbilityPlan.User) == true;

    internal static (NavigationPlace Place, float Facing)? PlaceFor(WorldView world, EntityId user, AbilityTarget target) =>
        GroundOf(world, target) is { } place ? (place, world.TryGetPlace(user, out _) ? world.GetFacing(user) : 0)
            : world.TryGetPlaceOnGround(user, out NavigationPlace own) ? (own, world.GetFacing(user))
            : null;

    internal static NavigationPlace? GroundOf(WorldView world, AbilityTarget target) =>
        target.Point is null && world.Exists(target.Who) && world.TryGetPlaceOnGround(target.Who, out NavigationPlace ground) ? ground : AbilityReach.PlaceOf(world, target);
}
