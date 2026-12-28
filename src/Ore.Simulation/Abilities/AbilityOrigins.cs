// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.Simulation.Abilities;

/// <summary>Finds which use of an ability something in the world comes from, and who made it.</summary>
internal static class AbilityOrigins
{
    /// <summary>The state of what an ability has created, see <see cref="Abilities.MadeBy"/>.</summary>
    public const string Name = "abilities:made-by";

    /// <inheritdoc cref="Abilities.TryGetOrigin"/>
    [NoAllocation]
    public static bool TryGetOrigin(WorldView world, EntityId entity, out AbilityOrigin origin)
    {
        if (world.TryGetKind(Name, out StateKind? kind) && kind is StateKind<MadeByAbility> madeBy && world.TryGet(entity, madeBy, out MadeByAbility by))
        {
            origin = new(by.Ability, world.TryResolve(by.User, out EntityId user) ? user : default, by.IsReaction);
            return true;
        }
        using RentedList<EntityId> rules = new();
        world.FindRules(entity, rules.List);
        foreach (EntityId rule in rules.List)
        {
            switch (world.GetParameters(rule))
            {
                case AbilityShot shot:
                    EntityId shooter = world.TryGetProjectile(entity, out Projectile flying) ? flying.Shooter : shot.User;
                    bool isOfUser = shooter == shot.User;
                    origin = new(shot.Ability.Id, shooter, shot.IsReaction) { Source = isOfUser ? shot.MadeBy ?? shooter : shooter, Weapon = isOfUser ? shot.Weapon : default };
                    return true;
                case IContinuesUse { Kept: var kept }:
                    origin = new(kept.Ability.Id, kept.User, kept.IsReaction) { Source = kept.MadeBy ?? kept.User, Weapon = kept.Weapon };
                    return true;
                case AbilityMade made:
                    origin = new(made.Ability, made.User, made.IsReaction);
                    return true;
            }
        }
        origin = default;
        return false;
    }

    /// <summary>Whether an ability has created somebody, also after their death.</summary>
    public static bool IsMade(WorldView world, EntityId who) =>
        world.TryGetKind(Name, out StateKind? kind) && kind is StateKind<MadeByAbility> madeBy && world.TryGet(who, madeBy, out _);

    /// <summary>Finds all that abilities have created, the one that was created first before the others.</summary>
    public static void FindMade(WorldView world, List<EntityId> found)
    {
        found.Clear();
        if (world.TryGetKind(Name, out StateKind? kind))
        {
            world.FindWith(kind, found);
        }
    }

    /// <inheritdoc cref="Abilities.FindUnderWay"/>
    public static void FindUnderWay(WorldView world, List<(EntityId What, Vector3 At)> found)
    {
        found.Clear();
        using RentedList<EntityId> all = new();
        FindMade(world, all.List);
        foreach (EntityId made in all.List)
        {
            if (world.IsVolume(made))
            {
                Add(made, null);
            }
        }
        world.FindRules<RuleParameters>(all.List);
        foreach (EntityId rule in all.List)
        {
            RuleParameters parameters = world.GetParameters(rule);
            if (parameters is AbilityShot or IContinuesUse)
            {
                Add(world.GetOwner(rule), parameters is DelayedEffects delayed ? delayed.At : (parameters as IContinuesUse)?.Origin);
            }
        }

        void Add(EntityId what, Vector3? origin)
        {
            if (world.Exists(what) && !world.IsAway(what) && !world.IsRule(what) && (world.IsVolume(what) || world.TryGetProjectile(what, out _) || !world.TryGetPlace(what, out _)) && !found.Exists(one => one.What == what))
            {
                found.Add((what, world.TryGetProjectile(what, out Projectile flying) ? flying.Position
                    : world.TryGetPosition(what, out Vector3 position) ? position
                    : origin ?? (TryGetOrigin(world, what, out AbilityOrigin by) && world.TryGetPosition(by.User, out Vector3 user) ? user : default)));
            }
        }
    }

    /// <summary>Finds who created something with an ability, or the default.</summary>
    public static EntityId FindMaker(WorldView world, EntityId made) => TryGetOrigin(world, made, out AbilityOrigin origin) ? origin.User : default;

    /// <summary>Whose deed it is with <see cref="AbilitySource.Maker"/> what somebody does with an ability, or the default for one who created them and is gone.</summary>
    public static EntityId FindMaker(WorldView world, EntityId user, AbilityDefinition ability)
    {
        EntityId maker = world.Exists(user) ? FindWhoGave(world, user, ability) : user;
        while (TryGetOrigin(world, maker, out AbilityOrigin origin))
        {
            maker = origin.User;
        }
        return maker;
    }

    /// <summary>The maker for an ability with <see cref="AbilitySource.Maker"/>, and otherwise null.</summary>
    public static EntityId? SeenBy(WorldView world, EntityId user, AbilityDefinition ability) =>
        ability.Source == AbilitySource.Maker ? FindMaker(world, user, ability) : null;

    private static EntityId FindWhoGave(WorldView world, EntityId user, AbilityDefinition ability)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(user, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is KnownAbilities known && known.Find(ability.Id) is not null)
            {
                EntityId source = world.GetSource(rule);
                return source != default && IsGiven(world, rules.List, rule, source) ? source : user;
            }
        }
        return user;
    }

    // What a spawner or a level creates has the spawner or the thing as the source of its own rules, which gave it nothing.
    private static bool IsGiven(WorldView world, List<EntityId> rules, EntityId rule, EntityId source)
    {
        if (world.GetAbility(rule) != default)
        {
            return true;
        }
        foreach (EntityId other in rules)
        {
            if (world.GetParameters(other) is ActiveStatus && world.GetSource(other) == source)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Finds who in a group has created something, also through others who were created, or the default.</summary>
    public static EntityId FindMakerInGroup(WorldView world, EntityId made, out EntityId group)
    {
        group = default;
        EntityId by = FindMaker(world, made);
        while (by != default && !world.TryGetGroup(by, out group))
        {
            by = FindMaker(world, by);
        }
        return by;
    }
}
