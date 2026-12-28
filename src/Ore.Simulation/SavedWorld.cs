// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Ragdolls;
using Ore.Physics.Shapes;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation;

/// <summary>Checks what a save says about the rules, beyond what the storage can know.</summary>
internal static class SavedWorld
{
    /// <summary>Checks the rules and gives their parameters the definitions they refer to. Returns the entity that stands
    /// for the world.</summary>
    /// <exception cref="InvalidDataException">The save contradicts itself.</exception>
    public static EntityId Check(RuleSchema schema, EntityStore store, ContentCatalog? content)
    {
        EntityId world = FindWorld(schema, store);
        List<ContentProblem> problems = [];
        foreach (EntityId use in store.With(schema.Rule))
        {
            CheckRule(schema, store, use);
            AttachedRule attached = store.Get(use, schema.Rule);
            if (content is not null)
            {
                attached.Declaration.Resolve(content, attached.Parameters, problems);
            }
            else if (attached.Declaration.HasReference(attached.Parameters))
            {
                throw new InvalidDataException(
                    $"The rule '{attached.Declaration.Name}' refers to a definition, so the save cannot be loaded without the content.");
            }
        }
        if (problems.Count > 0)
        {
            throw new InvalidDataException(string.Join(Environment.NewLine, problems));
        }
        foreach (StateKind kind in new StateKind[]
            { schema.Timers, schema.Duration, schema.Source, schema.Lifetime, schema.Asleep, schema.NeverAwake, schema.Strength })
        {
            foreach (EntityId entity in store.With(kind))
            {
                if (!store.Has(entity, schema.Rule))
                {
                    throw new InvalidDataException($"The entity {entity} has '{kind}' and is not a rule.");
                }
            }
        }
        foreach (EntityId bond in store.With(schema.BoundTo))
        {
            if (!store.TryGetTarget(bond, schema.BondOf, out EntityId use) || !store.Has(use, schema.Rule))
            {
                throw new InvalidDataException($"The bond {bond} binds no rule.");
            }
        }
        CheckOrdered(schema, store, schema.WatchOf, [schema.Watched], store.Get(world, schema.World).NextOrder);
        CheckOrdered(
            schema,
            store,
            schema.ClaimOf,
            [.. schema.Claims.Select(kind => kind.Target)],
            store.Get(world, schema.World).NextOrder);
        foreach (EntityId claim in store.With(schema.ClaimOf))
        {
            if (store.TryGet(claim, schema.LostClaim, out LostClaim lost))
            {
                if (!Array.Exists(schema.Claims, kind => kind.Name == lost.Kind))
                {
                    throw new InvalidDataException($"The claim {claim} is of the kind '{lost.Kind}', which there is not.");
                }
                continue;
            }
            if (!store.Has(claim, schema.Priority)
                || !Array.Find(schema.Claims, kind => store.Has(claim, kind.Target))!.HasValue(store, claim))
            {
                throw new InvalidDataException($"The claim {claim} has no priority or no value.");
            }
        }
        CheckBodies(schema, store);
        CheckFalls(schema, store);
        CheckVolumes(schema, store);
        CheckProjectiles(schema, store);
        CheckGroups(schema, store);
        CheckItems(schema, store);
        return world;
    }

    /// <summary>Takes away the facts that the content no longer has in that form, and lists them.</summary>
    public static IReadOnlyList<ContentProblem> TakeLostFacts(RuleSchema schema, EntityStore store)
    {
        List<ContentProblem> problems = [];
        List<(EntityId Of, ulong Key)> lost = [];
        foreach (EntityId of in store.With(schema.Facts))
        {
            FactOwner owner = store.Has(of, schema.World) ? FactOwner.World : FactOwner.Actor;
            foreach (ListEntry<FactEntry> entry in store.Entries(of, schema.Facts))
            {
                FactDefinition? fact = schema.FactNames?.FactOf(entry.Value.Name);
                if (fact is not null && fact.Of == owner && entry.Value.TryGetValue(fact, out _))
                {
                    continue;
                }
                lost.Add((of, entry.Key));
                problems.Add(new ContentProblem
                {
                    Path = "save",
                    Code = fact is null ? ContentErrors.UnknownDefinition : ContentErrors.Invalid,
                    Message = $"The fact '{entry.Value.Name}' of {(owner == FactOwner.World ? "the world" : of)} was {entry.Value}, "
                        + (fact is null ? "and is gone." : "which it can no longer be."),
                });
            }
        }
        foreach ((EntityId of, ulong key) in lost)
        {
            store.Remove(of, schema.Facts, key);
        }
        return problems;
    }

    private static void CheckItems(RuleSchema schema, EntityStore store)
    {
        Dictionary<EntityId, ulong> worn = [];
        foreach (EntityId item in store.With(schema.Slots))
        {
            bool isHeld = store.TryGetTarget(item, schema.Holder, out EntityId holder);
            bool isOnGround = store.TryGet(item, schema.Ground, out NavigationPlace place);
            ulong slots = store.Get(item, schema.Slots);
            if (schema.ItemOptions is null || isHeld == isOnGround || (isOnGround && (slots != 0 || !BodyBounds.IsFinite(place.Position)))
                || (store.TryGet(item, schema.Facing, out float facing) && (!isOnGround || !float.IsFinite(facing)))
                || store.Has(item, schema.Rule) || store.Has(item, schema.World) || store.Has(item, schema.Body)
                || store.Has(item, schema.Volume) || store.Has(item, schema.Projectile) || store.Has(item, schema.Group)
                || (isHeld && (store.Has(holder, schema.Rule) || store.Has(holder, schema.World) || store.Has(holder, schema.Group))))
            {
                throw new InvalidDataException($"{item} cannot be an item, or is in two places or none.");
            }
            ulong taken = worn.GetValueOrDefault(holder);
            if ((taken & slots) != 0)
            {
                throw new InvalidDataException($"{item} is worn in a slot that is taken.");
            }
            worn[holder] = taken | slots;
        }
        foreach (StateKind kind in new StateKind[] { schema.Holder, schema.Ground, schema.Cell })
        {
            foreach (EntityId entity in store.With(kind))
            {
                if (!store.Has(entity, schema.Slots))
                {
                    throw new InvalidDataException($"{entity} has '{kind}' and is not an item.");
                }
            }
        }
    }

    private static void CheckGroups(RuleSchema schema, EntityStore store)
    {
        foreach (EntityId entity in store.With(schema.Group))
        {
            if (schema.GroupOptions is null || store.Has(entity, schema.Rule) || store.Has(entity, schema.World)
                || store.Has(entity, schema.Body) || store.Has(entity, schema.Volume))
            {
                throw new InvalidDataException($"{entity} cannot be a group.");
            }
        }
        Dictionary<EntityId, EntityId> groupOf = [];
        foreach (EntityId use in store.With(schema.Rule))
        {
            if (store.Get(use, schema.Rule).Parameters is not Member { Group: var group })
            {
                continue;
            }
            store.TryGetTarget(use, schema.Owner, out EntityId who);
            if (!store.Exists(group) || !store.Has(group, schema.Group) || store.Has(who, schema.Group) || store.Has(who, schema.World)
                || !groupOf.TryAdd(who, group))
            {
                throw new InvalidDataException($"{who} cannot be a member of {group}, or is in two groups.");
            }
        }
        foreach (LinkKind kind in new[] { schema.SetLeaderLink, schema.Leader })
        {
            foreach (EntityId group in store.With(kind))
            {
                store.TryGetTarget(group, kind, out EntityId leader);
                if (groupOf.GetValueOrDefault(leader) != group)
                {
                    throw new InvalidDataException($"{group} has '{kind}' to {leader}, who is not a member.");
                }
            }
        }
    }

    private static void CheckBodies(RuleSchema schema, EntityStore store)
    {
        foreach (EntityId entity in store.With(schema.Body))
        {
            if (store.Has(entity, schema.Rule) || store.Has(entity, schema.World))
            {
                throw new InvalidDataException($"{entity} has a body, and is a rule or the world.");
            }
        }
        foreach (EntityId entity in store.With(schema.Hitbox))
        {
            if (!store.TryGet(entity, schema.Body, out CylinderShape within) || !store.Get(entity, schema.Hitbox).Fits(within))
            {
                throw new InvalidDataException($"The hitbox of {entity} is too small, or it has no body.");
            }
        }
        foreach (EntityId entity in store.With(schema.BoundingRadius))
        {
            if (!store.Has(entity, schema.Body) || !(store.Get(entity, schema.BoundingRadius) is > 0 and < float.PositiveInfinity))
            {
                throw new InvalidDataException($"The bounding radius of {entity} is not above 0, or it has no body.");
            }
        }
        foreach (EntityId entity in store.With(schema.Place))
        {
            if (!store.TryGet(entity, schema.Body, out var body) || !BodyBounds.TryGet(body, store.Get(entity, schema.Place), out _)
                || !store.TryGet(entity, schema.Facing, out float facing) || !float.IsFinite(facing))
            {
                throw new InvalidDataException($"The place or the facing of {entity} is missing or not finite, or it has no body.");
            }
        }
    }

    private static void CheckFalls(RuleSchema schema, EntityStore store)
    {
        if (schema.Falls is not { } falls)
        {
            return;
        }
        foreach (EntityId entity in store.With(falls.Falling))
        {
            Falling falling = store.Get(entity, falls.Falling);
            bool isValid = store.Has(entity, schema.Place) && !store.Has(entity, falls.Fallen);
            foreach (BoneMotion bone in falling.Motion.AsSpan())
            {
                isValid &= IsFinite(bone.Position) && IsTurn(bone.Orientation) && IsFinite(bone.Velocity) && IsFinite(bone.AngularVelocity);
            }
            if (!isValid)
            {
                throw new InvalidDataException($"{entity} falls without a place, also lies fallen, or falls with a motion that is not valid.");
            }
        }
        foreach (EntityId entity in store.With(falls.Fallen))
        {
            foreach (BonePose bone in store.Get(entity, falls.Fallen).AsSpan())
            {
                if (!IsFinite(bone.Position) || !IsTurn(bone.Orientation))
                {
                    throw new InvalidDataException($"{entity} lies fallen in a pose that is not valid.");
                }
            }
        }
    }

    private static bool IsFinite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static bool IsTurn(Quaternion value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W)
        && value.LengthSquared() is >= 0.5f and <= 2;

    private static void CheckProjectiles(RuleSchema schema, EntityStore store)
    {
        foreach (EntityId entity in store.With(schema.Projectile))
        {
            ProjectileState state = store.Get(entity, schema.Projectile);
            if (schema.ProjectileOptions is null || store.Has(entity, schema.Rule) || store.Has(entity, schema.World)
                || store.Has(entity, schema.Body) || store.Has(entity, schema.Volume) || store.Has(entity, schema.Group)
                || !BodyBounds.IsFinite(state.Position) || !Projectile.CanFlyWith(state.Velocity) || state.TicksLeft <= 0
                || !IsLength(state.Radius) || !IsLength(state.Gravity) || !IsLength(state.Mass) || !IsLength(state.TurnRate ?? 0) || state.PassesThrough < 0
                || state.HitsAgainAfter is not (null or (> 0 and < float.PositiveInfinity))
                || state.Circle?.ToCircle() is { IsPossible: false })
            {
                throw new InvalidDataException($"{entity} cannot be a projectile, or it has a number that makes no sense.");
            }
        }
        foreach (EntityId entity in store.With(schema.Struck))
        {
            if (!store.Has(entity, schema.Projectile))
            {
                throw new InvalidDataException($"{entity} has struck somebody and is not a projectile.");
            }
        }

        static bool IsLength(float value) => value >= 0 && float.IsFinite(value);
    }

    private static void CheckVolumes(RuleSchema schema, EntityStore store)
    {
        foreach (EntityId entity in store.With(schema.Volume))
        {
            if (schema.VolumeOptions is null || store.Has(entity, schema.Rule) || store.Has(entity, schema.World) || store.Has(entity, schema.Body)
                || !BodyBounds.IsFinite(store.Get(entity, schema.Volume).Position))
            {
                throw new InvalidDataException($"{entity} cannot be a volume, or its position is not finite.");
            }
        }
        foreach (EntityId volume in store.With(schema.CarriedBy))
        {
            if (!store.Has(volume, schema.Volume) || !store.TryGetTarget(volume, schema.CarriedBy, out EntityId carrier) || !store.Has(carrier, schema.Place))
            {
                throw new InvalidDataException($"{volume} is no volume that somebody with a place can carry.");
            }
        }
        HashSet<(EntityId Body, EntityId Volume)> stays = [];
        foreach (EntityId body in store.With(schema.Inside))
        {
            foreach (ListEntry<WeakId> entry in store.Entries(body, schema.Inside))
            {
                EntityId volume = entry.Value.Target;
                if (!store.Has(body, schema.Place) || (store.Has(body, schema.Away) && !store.Has(body, schema.StaysInVolumes))
                    || !store.Has(volume, schema.Volume) || store.Has(volume, schema.VolumeOff) || (store.Has(volume, schema.Away) && !store.Has(volume, schema.StaysInVolumes))
                    || !stays.Add((body, volume)))
                {
                    throw new InvalidDataException($"{body} cannot be inside {volume}.");
                }
            }
        }
        foreach (EntityId slept in store.With(schema.EnteredAsleep))
        {
            foreach (ListEntry<WeakId> entry in store.Entries(slept, schema.EnteredAsleep))
            {
                if (!stays.Contains(store.Has(slept, schema.Volume) ? (entry.Value.Target, slept) : (slept, entry.Value.Target)))
                {
                    throw new InvalidDataException($"{slept} was to hear of {entry.Value.Target}, and neither is inside the other.");
                }
            }
        }
        foreach (EntityId use in store.With(schema.WhileInside))
        {
            store.TryGetTarget(use, schema.Owner, out EntityId owner);
            store.TryGetTarget(use, schema.WhileInside, out EntityId volume);
            if (!store.Has(use, schema.Ended) && !stays.Contains((owner, volume)))
            {
                throw new InvalidDataException($"{use} was to last while {owner} is inside {volume}, where they are not.");
            }
        }
    }

    // Checks watches or claims, each of which has a rule, one target and a number.
    private static void CheckOrdered(RuleSchema schema, EntityStore store, LinkKind ofRule, LinkKind[] targets, long nextOrder)
    {
        foreach (EntityId held in store.With(ofRule))
        {
            store.TryGetTarget(held, ofRule, out EntityId use);
            if (!store.Has(use, schema.Rule) || targets.Count(kind => store.Has(held, kind)) != (store.Has(held, schema.LostClaim) ? 0 : 1))
            {
                throw new InvalidDataException($"{held} has '{ofRule}' without a rule or without one target.");
            }
            if (!store.TryGet(held, schema.Order, out long order) || order < 0 || order >= nextOrder)
            {
                throw new InvalidDataException($"{held} has '{ofRule}' without a number that was given.");
            }
        }
        foreach (LinkKind kind in targets)
        {
            foreach (EntityId held in store.With(kind))
            {
                if (!store.Has(held, ofRule))
                {
                    throw new InvalidDataException($"{held} has '{kind}' without '{ofRule}'.");
                }
            }
        }
    }

    private static EntityId FindWorld(RuleSchema schema, EntityStore store)
    {
        if (store.With(schema.World).Count != 1)
        {
            throw new InvalidDataException($"The save has {store.With(schema.World).Count} worlds and not one.");
        }
        EntityId world = default;
        foreach (EntityId entity in store.With(schema.World))
        {
            world = entity;
        }
        WorldState state = store.Get(world, schema.World);
        if (state.Tick < 0 || state.TicksPerSecond <= 0 || state.Random == default)
        {
            throw new InvalidDataException($"The world cannot have the state {state}.");
        }
        return world;
    }

    private static void CheckRule(RuleSchema schema, EntityStore store, EntityId use)
    {
        RuleDeclaration rule = store.Get(use, schema.Rule).Declaration;
        if (!store.TryGetTarget(use, schema.Owner, out _))
        {
            throw new InvalidDataException($"The rule '{rule.Name}' ({use}) is attached to nothing.");
        }
        if (rule.State is not null && !store.Has(use, rule.State))
        {
            throw new InvalidDataException($"The rule '{rule.Name}' ({use}) has no state.");
        }
        if (!store.Has(use, schema.Lifetime))
        {
            throw new InvalidDataException($"The rule '{rule.Name}' ({use}) has no lifetime.");
        }
        foreach (ListEntry<RuleTimer> timer in store.Entries(use, schema.Timers))
        {
            if (rule.Timers is null || rule.Timers.IndexOf(timer.Value.Name) < 0)
            {
                throw new InvalidDataException($"The rule '{rule.Name}' has no timer '{timer.Value.Name}'.");
            }
        }
    }
}
