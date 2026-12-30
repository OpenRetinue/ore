// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Physics;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

internal sealed class DeflectsRule(Abilities abilities) : Rule<Deflects, DeflectsState>, IDeflectProjectiles, IReactTo<Renewed>
{
    internal const string Name = "abilities:deflects";

    private readonly Abilities _abilities = abilities;
    private readonly AnswerCosts _costs = new(abilities);

    protected internal override Refusal? Check(Deflects parameters, EntityId owner, WorldView world) =>
        world.IsVolume(owner) && FindFaultOnVolume(parameters) is { } fault ? Refusal.Mistake(fault) : null;

    /// <summary>What a volume cannot do of what the rule says, since it faces nowhere and aims at nobody, and what drops from the top of a dome would fall in.</summary>
    [IgnoreAllocation]
    internal static string? FindFaultOnVolume(Deflects parameters) =>
        parameters.Angle < PlannedEffect.FullCircle ? "a volume faces nowhere, so it turns shots away without 'angle'"
        : parameters.To.Contains(DeflectsTo.Facing) ? "a volume faces nowhere, so its 'to' goes without 'facing'"
        : parameters.To.Contains(DeflectsTo.CurrentTarget) ? "a volume aims at nobody, so its 'to' goes without 'currentTarget'"
        : parameters.Bursts ? "what falls from a volume would fall into it, so it goes without 'bursts'"
        : null;

    // Asked when content loads and when somebody gets the rule.
    [IgnoreAllocation]
    protected internal override string? FindFault(Deflects parameters) =>
        parameters.To.Count == 0 ? "'to' says where the shots go"
        : parameters.To.SkipLast(1).Where(IsAlwaysPossible).Select(static to => JsonNamingPolicy.CamelCase.ConvertName(to.ToString())).FirstOrDefault() is { } always
            ? $"nothing stands after '{always}' in 'to', since it is always possible"
        : parameters.Shots is < 1 ? "'shots' is 1 or more"
        : !(parameters.Angle is > 0 and <= PlannedEffect.FullCircle) ? "'angle' is above 0 and at most 360"
        : parameters.Bursts && !parameters.To.Contains(DeflectsTo.Ground) ? "'bursts' goes with 'to' of 'ground'"
        : parameters.Bounce is not null && !parameters.To.Contains(DeflectsTo.Bounce) ? "'bounce' goes with 'to' of 'bounce'"
        : parameters.Bounce is { } bounce && !(bounce.Elasticity is > 0 and <= 1 && bounce.Friction is >= 0 and < 1) ? "'elasticity' is above 0 and at most 1, and 'friction' from 0 to below 1"
        : parameters.Counts.Count == 0 ? "'counts' names somebody"
        : parameters.Targets.Count == 0 ? "'targets' names somebody"
        : parameters.Targets.FirstOrDefault(static kind => kind is AbilityPlan.Self or AbilityPlan.Dead or AbilityPlan.Point or AbilityPlan.Direction) is { } nobody
            ? $"'targets' says to whom a shot goes, so it goes without '{nobody}'"
        : parameters.Counts.Concat(parameters.To.Any(static to => to is DeflectsTo.Nearest or DeflectsTo.CurrentTarget) ? parameters.Targets : [])
            .FirstOrDefault(kind => !_abilities.IsKind(kind)) is { } unknown ? _abilities.NameKinds(unknown)
        : parameters.Counts.Contains(AbilityPlan.Dead) ? "'counts' says whose shots, also once they are dead, so it goes without 'dead'"
        : _costs.FindFault(parameters.Costs) is { } unpayable ? unpayable
        : Abilities.TryGetConstant(parameters.Chance, out float chance) && !(chance is >= 0 and <= 1) ? "'chance' is from 0 to 1"
        : parameters.Strays is { } strays && PlannedShooting.FindFault(strays) is { } fault ? fault.TrimEnd('.')
        : FindRoleFault("chance", parameters.Chance) ?? FindRoleFault("sideways", parameters.Strays?.Sideways) ?? FindRoleFault("upward", parameters.Strays?.Upward)
            ?? FindRoleFault("chance", parameters.Strays?.Chance);

    [IgnoreAllocation]
    private string? FindRoleFault(string name, Formula? formula) =>
        formula is not null && _abilities.Names.RolesIn(formula).FirstOrDefault(static role => role is not (FactNames.Owner or CombatRules.Source)) is { } role
            ? $"'{name}' reads the '{role}', and there is only the '{CombatRules.Source}', who shot it, beside whoever is struck, who has no role"
            : null;

    private static bool IsAlwaysPossible(DeflectsTo to) => to is DeflectsTo.Nowhere or DeflectsTo.Ground or DeflectsTo.Facing or DeflectsTo.Bounce;

    public void React(RuleContext rule, in Renewed happened) => SetState(rule, default);

    [NoAllocation]
    public ProjectileDeflection? Deflect(RuleAnswer rule, in ArrivingProjectile arriving)
    {
        WorldView world = rule.World;
        Deflects deflects = Parameters(rule);
        EntityId shooter = arriving.Projectile.Shooter;
        bool isVolume = world.IsVolume(arriving.Body);
        // Whoever made a volume, or nobody.
        EntityId who = !isVolume ? arriving.Body : world.Exists(rule.Source) ? rule.Source : default;
        if ((who != default && !_abilities.CountsShotsOf(world, who, Abilities.GetSourceOfShot(world, arriving.Id), deflects.Counts))
            || (!isVolume && !PlannedEffect.IsWithin(deflects.Angle, -arriving.Projectile.Velocity, PlannedEffect.Forward(world, who)))
            || ((deflects.Marks.Count > 0 || deflects.ExceptMarks.Count > 0) && !world.AbilityFitsMarks(AbilityOf(world, arriving.Id), deflects.Marks, deflects.ExceptMarks))
            || Evaluate(world, deflects.Chance, who, shooter) is not (> 0 and var chance)
            || !(who == default ? deflects.Costs.Count == 0 : _costs.TryPay(rule, deflects.Costs, isVolume ? who : null)))
        {
            return null;
        }
        if (deflects.Shots is { } most)
        {
            int turned = State(rule).Turned + 1;
            SetStateIfApplied(rule, new(turned));
            if (turned >= most)
            {
                rule.EndIfApplied();
            }
        }
        float? seconds = _abilities.Options.Entities.TryGet(world, arriving.Id, out EntityDefinition? shot) ? shot.Projectile?.Seconds : null;
        return Turn(world, deflects, arriving, who, seconds) with { Chance = chance, Shooter = who };
    }

    private static DefinitionId AbilityOf(WorldView world, EntityId projectile) => Abilities.TryGetOrigin(world, projectile, out AbilityOrigin origin) ? origin.Ability : default;

    private float Evaluate(WorldView world, Formula formula, EntityId body, EntityId shooter)
    {
        if (Abilities.TryGetConstant(formula, out float always))
        {
            return always;
        }
        bool isThere = world.Exists(shooter);
        if (body == default || (!isThere && _abilities.Names.NamesRole(formula, CombatRules.Source)))
        {
            return 0;
        }
        FactScope scope = isThere ? FactScope.Rent(_abilities.Names, world, FactNames.Owner, body, CombatRules.Source, shooter)
            : FactScope.Rent(_abilities.Names, world, FactNames.Owner, body);
        try
        {
            return formula.Evaluate(scope);
        }
        finally
        {
            scope.Return();
        }
    }

    private ProjectileDeflection Turn(WorldView world, Deflects deflects, in ArrivingProjectile arriving, EntityId who, float? seconds)
    {
        Projectile projectile = arriving.Projectile;
        for (int index = 0; index < deflects.To.Count; index++)
        {
            switch (deflects.To[index])
            {
                case DeflectsTo.Nowhere:
                    return ProjectileDeflection.Vanish();
                case DeflectsTo.Ground:
                    return deflects.Bursts ? ProjectileDeflection.Drop(projectile.Gravity > 0 ? projectile.Gravity : Gravity.MetersPerSecondSquared, seconds ?? projectile.Seconds) : ProjectileDeflection.Fall();
                case DeflectsTo.Facing:
                    return Fly(world, deflects, arriving, who, PlannedEffect.Forward(world, who) * projectile.Velocity.Length(), target: default, seconds);
                // If a body runs into it from behind, it flies away from the surface already.
                case DeflectsTo.Bounce when Vector3.Dot(projectile.Velocity, arriving.Normal) < 0:
                    Vector3 off = ProjectileBounce.Reflect(projectile.Velocity, arriving.Normal, deflects.Bounce?.Elasticity ?? 1, deflects.Bounce?.Friction ?? 0);
                    return Fly(world, deflects, arriving, who, off, target: default, seconds);
                case DeflectsTo.Shooter when TryAim(world, projectile, projectile.Shooter, out Vector3 back) && LeadsAway(world, arriving, back):
                    return Fly(world, deflects, arriving, who, back, projectile.Shooter, seconds);
                case DeflectsTo.CurrentTarget when TryFindCurrentTarget(world, deflects, arriving, out EntityId present, out Vector3 way):
                    return Fly(world, deflects, arriving, who, way, present, seconds);
                case DeflectsTo.Nearest when who != default && TryFindNearest(world, deflects, arriving, who, seconds ?? projectile.Seconds, out EntityId nearest, out Vector3 there):
                    return Fly(world, deflects, arriving, who, there, nearest, seconds);
            }
        }
        return Fly(world, deflects, arriving, who, -projectile.Velocity, target: default, seconds);
    }

    // What a volume turns away does not go through it, such as to a shooter who has walked in.
    private static bool LeadsAway(WorldView world, in ArrivingProjectile arriving, Vector3 velocity) =>
        !world.IsVolume(arriving.Body) || Vector3.Dot(velocity, arriving.Normal) > 0;

    private ProjectileDeflection Fly(
        WorldView world, Deflects deflects, in ArrivingProjectile arriving, EntityId who, Vector3 velocity, EntityId target, float? seconds) =>
        ProjectileDeflection.Turn(velocity) with
        {
            Target = target,
            Seconds = seconds,
            Straying = FindStraying(world, deflects.Strays, who, arriving.Projectile.Shooter),
        };

    private ProjectileStraying FindStraying(WorldView world, AbilityStraying? strays, EntityId body, EntityId shooter) => strays is null ? default
        : ProjectileStraying.FromDegrees(
            strays.Sideways is { } sideways ? Evaluate(world, sideways, body, shooter) : 0,
            strays.Upward is { } upward ? Evaluate(world, upward, body, shooter) : 0,
            strays.Chance is { } chance ? Evaluate(world, chance, body, shooter) : 1);

    // An ability at work goes before the order that waits for it or began it.
    private bool TryFindCurrentTarget(WorldView world, Deflects deflects, in ArrivingProjectile arriving, out EntityId target, out Vector3 way)
    {
        (target, way) = (default, default);
        using RentedList<EntityId> rules = new();
        world.FindRules(arriving.Body, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (!world.IsAwake(rule))
            {
                continue;
            }
            object parameters = world.GetParameters(rule);
            EntityId who = parameters is AbilityAction action ? action.Target.Who : parameters is UseAbility order ? order.Target.Who : default;
            if (who != default && CanGoTo(world, deflects, arriving, arriving.Body, who, out Vector3 there))
            {
                (target, way) = (who, there);
                if (parameters is AbilityAction)
                {
                    return true;
                }
            }
        }
        return target != default;
    }

    private bool TryFindNearest(WorldView world, Deflects deflects, in ArrivingProjectile arriving, EntityId from, float seconds, out EntityId nearest, out Vector3 way)
    {
        Projectile projectile = arriving.Projectile;
        using RentedList<EntityId> found = new();
        world.FindTargets(projectile.Position, projectile.Velocity.Length() * seconds, found.List);
        way = default;
        BestTarget best = new();
        foreach (EntityId who in found.List)
        {
            if (who == projectile.Shooter || !world.TryGetAim(who, out TargetShape shape))
            {
                continue;
            }
            float distance = Vector3.DistanceSquared(projectile.Position, shape.Middle);
            if (best.IsBeatenBy(who, distance) && CanGoTo(world, deflects, arriving, from, who, out Vector3 there))
            {
                best.Set(who, distance);
                way = there;
            }
        }
        nearest = best.Who;
        return nearest != default;
    }

    private bool CanGoTo(WorldView world, Deflects deflects, in ArrivingProjectile arriving, EntityId from, EntityId who, out Vector3 way) =>
        TryAim(world, arriving.Projectile, who, out way) && who != from && LeadsAway(world, arriving, way) && _abilities.Fits(world, from, who, deflects.Targets)
            && world.IsClear(arriving.Projectile.Position, who, SolidFor.Shots);

    private static bool TryAim(WorldView world, in Projectile projectile, EntityId who, out Vector3 velocity)
    {
        velocity = default;
        float speed = projectile.Velocity.Length();
        return speed > 0 && world.Exists(who) && world.TryGetAim(who, out TargetShape shape)
            && ProjectileAim.TryFind(projectile.Position, shape.Middle, speed, projectile.Gravity, out velocity, out _);
    }
}
