// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>The abilities that an event starts: whether somebody uses one, what one does where its user has died, and those that a shot carries.</summary>
internal sealed class AbilityReactions(Abilities abilities)
{
    // An event starts it, FindAim has asked for the target, no item is used, and nobody goes to the target for it. Holds count for the action that it begins.
    private const AbilityChecks LeftOutForAReaction =
        AbilityChecks.Ordered | AbilityChecks.Target | AbilityChecks.Item | AbilityChecks.Missing | AbilityChecks.Weight | AbilityChecks.Holds;

    private readonly Abilities _abilities = abilities;

    /// <summary>Lets somebody use an ability since something has happened, if they can.</summary>
    /// <param name="rule">The rule that lets them.</param>
    /// <param name="user">Who it is.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="other">Whom the event names beside them.</param>
    /// <param name="harm">The harm that it answers, if it reads it.</param>
    /// <param name="struck">Where the other was then, from <see cref="FindWhereStruck"/>.</param>
    public void React(RuleContext rule, EntityId user, AbilityDefinition ability, EntityId other, AnsweredHarm? harm, WhereStruck? struck)
    {
        WorldView world = rule.World;
        struck = AbilityPlan.TakesNoTime(ability) && _abilities.CheckTarget(world, user, ability, new AbilityTarget(other)) is not null ? struck : null;
        if ((struck is { } place ? new AbilityTarget(new NavigationPlace(place.Bottom)) : FindAim(world, user, ability, other)) is not { } target
            || _abilities.CheckInOrder(new(world, user, ability, target) { Harm = harm }, LeftOutForAReaction) is not null
            || (ability.Chance is not null && !rule.Random.Chance(_abilities.GetChance(world, user, ability, harm))))
        {
            return;
        }
        if (AbilityPlan.TakesNoTime(ability))
        {
            rule.Request(_abilities.TakeEffect, new TakeEffect(user, ability, target, Pays: true, HasEffect: true, IsReaction: true) { Group = Abilities.GroupOf(world, user), Harm = harm, Struck = struck })
                .Then((Abilities: _abilities, User: user, Ability: ability, Harm: harm), static (rule, taken, use) => use.Abilities.CarryOut(rule, use.User, use.Ability, taken, isReaction: true, use.Harm))
                .MayBeRefused();
            return;
        }
        if (Abilities.IsUnderWay(world, user))
        {
            return;
        }
        WeaponSwing? swing = _abilities.DrawSwing(world, rule.Random, user, ability);
        AbilityTimes times = _abilities.GetTimes(world, user, ability, target.Who, swing);
        AbilityAction action = new(_abilities.ReferenceOf(ability), target, times.WindUp, times.Lasts, times.Recovery, HasPaid: false) { IsReaction = true, Swing = swing?.Id, Blows = [.. _abilities.WorkOutBlows(world, user, ability, swing).AsSpan()], SwungWith = _abilities.FindSwungWith(world, user, ability, swing), Harm = harm };
        // It neither ends nor waits for what they do already.
        if (world.CheckHolds(new Attach(user, action), rule.Id) is null)
        {
            rule.Attach(new Attach(user, action) { Placing = Placing.AtEnd }, out _).MayBeRefused();
        }
    }

    private AbilityTarget? FindAim(WorldView world, EntityId user, AbilityDefinition ability, EntityId other)
    {
        AbilityTarget aim = new(other);
        if (_abilities.CheckTarget(world, user, ability, aim) is null)
        {
            return aim;
        }
        if (_abilities.PlanOf(ability).IsForPoint && world.TryGetPlace(other, out _))
        {
            aim = new(world.GetPlaceOnGround(other));
            if (_abilities.CheckTarget(world, user, ability, aim) is null)
            {
                return aim;
            }
        }
        aim = new(user);
        return _abilities.CheckTarget(world, user, ability, aim) is null ? aim : null;
    }

    /// <summary>Where somebody is whom a reaction answers, for one whose shots begin there also if they die of it. Null if it is for others, or needs no such place.</summary>
    public WhereStruck? FindWhereStruck(WorldView world, EntityId user, AbilityDefinition ability, EntityId who)
    {
        if (!_abilities.PlanOf(ability).BeginsAtTarget || !world.TryGetAim(who, out TargetShape shape) || !world.CanTarget(user, who))
        {
            return null;
        }
        EntityId? seenBy = AbilityOrigins.SeenBy(world, user, ability);
        return _abilities.IsAnyOf(world, user, who, ability.Targets, seenBy) && !_abilities.IsAnyOf(world, user, who, ability.Refuses, seenBy) ? new(who, shape.Middle, shape.OnGround) : null;
    }

    /// <summary>Leaves behind, where somebody has just died, what an ability of theirs does there in the next step.</summary>
    // Once for each death.
    [IgnoreAllocation]
    public void ReactToDeath(RuleContext rule, EntityId user, AbilityDefinition ability, EntityId killer)
    {
        WorldView world = rule.World;
        bool isAtKiller = killer != default && _abilities.CheckTarget(world, user, ability, new(killer)) is null
            && _abilities.CheckReach(world, user, ability, new(killer), isAtEffect: false) is null;
        if (!world.TryGetTarget(user, out TargetShape shape) || !(isAtKiller || ability.Targets.Contains(AbilityPlan.Self))
            || (ability.Chance is { } chance && !rule.Random.Chance(_abilities.Evaluate(chance, world, user, ability))))
        {
            return;
        }
        Vector3 point = shape.Middle;
        BlowStart from = new(point, shape.Bottom.Y);
        AbilityPlan plan = _abilities.PlanOf(ability);
        FactScope scope = _abilities.RentScopeOf(world, user, default, ability);
        try
        {
            AbilityShot kept = PlannedEffect.Keep(plan, plan.All, scope, user, isReaction: true, from);
            DeathEffect effect = new(kept, killer, isAtKiller ? killer : default, shape.IsVolume ? new(shape.Bottom) : world.GetPlaceOnGround(user), point);
            rule.Create(new NewEntity { Rules = [effect, .. CombatRules.CarryBonuses(world, kept.MadeBy ?? user, from)] }, Lasts.ByItself);
        }
        finally
        {
            scope.Return();
        }
    }

    /// <summary>Adds the reactions to a hit that a shot of the user with an ability carries, with their numbers now.</summary>
    public void CarryReactions(WorldView world, EntityId user, DefinitionId shooting, BlowStart from, List<RuleParameters> carried)
    {
        if (!world.Exists(user))
        {
            return;
        }
        using RentedList<(EntityId Rule, EntityId Owner, KnownAbilities Known)> rules = new();
        world.FindActing(user, rules.List);
        foreach ((_, _, KnownAbilities known) in rules.List)
        {
            for (int index = 0; index < known.Abilities.Count; index++)
            {
                AbilityDefinition ability = known.Abilities[index].Definition;
                if (_abilities.PlanOf(ability).IsCarriedByShots && ability.Hits?.CountsFor(shooting, world) != false && !Carries(carried, ability.Id) && _abilities.CheckUser(world, user, ability) is null)
                {
                    carried.Add(Carry(world, user, ability, from));
                }
            }
        }
    }

    private static bool Carries(List<RuleParameters> carried, DefinitionId ability)
    {
        for (int index = 0; index < carried.Count; index++)
        {
            if (carried[index] is ShotReaction one && one.Kept.Ability.Id == ability)
            {
                return true;
            }
        }
        return false;
    }

    private ShotReaction Carry(WorldView world, EntityId user, AbilityDefinition ability, BlowStart from)
    {
        AbilityPlan plan = _abilities.PlanOf(ability);
        FactScope scope = _abilities.RentScopeOf(world, user, target: null, ability);
        try
        {
            AbilityShot kept = PlannedEffect.Keep(plan, plan.All, scope, user, isReaction: true, from);
            return new(kept, plan.HasChanceOfHarm ? null : _abilities.GetChance(world, user, ability, harm: null));
        }
        finally
        {
            scope.Return();
        }
    }

    /// <summary>Whether what struck carries a reaction of somebody, who then does not react with it themselves.</summary>
    public static bool IsCarriedBy(WorldView world, EntityId means, EntityId user, AbilityDefinition ability)
    {
        if (!world.Exists(means))
        {
            return false;
        }
        using RentedList<EntityId> rules = new();
        world.FindRules(means, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is ShotReaction { Kept: var kept } && kept.User == user && kept.Ability.Id == ability.Id)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Why a reaction that a shot carries does nothing to whom it hit, or null. Whether they are of a kind that it is for cannot be asked
    /// once the user is gone, so it then takes whoever was hit, as the shot does.</summary>
    public Refusal? CheckCarried(WorldView world, EntityId user, AbilityDefinition ability, EntityId target) =>
        world.Exists(user) ? _abilities.CheckTarget(world, user, ability, new AbilityTarget(target))
            : !world.Exists(target) || world.IsAway(target) ? Refusal.Gone
            : !world.CanTarget(user, target) ? Refusal.NotTargetable
            : _abilities.Options.Life.IsDead(world, target) ? Abilities.TargetIsDead
            : null;

    /// <summary>Does what a reaction that a shot carries, or the area or the chain that the shot has left, does to whom it hit.</summary>
    public void HaveCarriedEffect(RuleContext rule, AbilityShot kept, EntityId target, AnsweredHarm? harm, WhereStruck? struck)
    {
        WorldView world = rule.World;
        (Vector3 at, Vector3? cameFrom) = FindOrigin(world, rule.Owner, kept);
        bool isThere = world.TryGetAim(target, out TargetShape shape);
        Vector3 point = isThere ? shape.Middle : at;
        EffectAim aim = EffectAim.Of(kept, target, point) with
        {
            From = cameFrom ?? point - world.GetProjectile(rule.Owner).Velocity,
            Aimed = isThere ? shape.OnGround : at,
            Harm = harm,
            Struck = struck,
        };
        IReadOnlyList<PlannedEffect> effects = _abilities.PlanOf(kept.Ability.Definition).Do;
        for (int index = 0; index < effects.Count; index++)
        {
            effects[index].DoInTurn(rule, aim);
        }
    }

    // Where what struck is, and where its blow came from, or null for a projectile, whose flight says it.
    private static (Vector3 At, Vector3? CameFrom) FindOrigin(WorldView world, EntityId means, AbilityShot kept)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(means, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is IContinuesUse going)
            {
                Vector3 from = going.Origin ?? kept.From?.Point ?? default;
                return (from, from);
            }
        }
        return (world.GetProjectile(means).Position, null);
    }
}
