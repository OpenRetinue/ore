// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

internal sealed class GuardedRule(Abilities abilities) : Rule<Guarded, GuardedState>, IIntercept, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<Renewed>, IReactToWatched<Removed>
{
    internal const string Name = "abilities:guarded";

    private readonly Abilities _abilities = abilities;
    private readonly AnswerCosts _costs = new(abilities);

    protected internal override Refusal? Check(Guarded parameters, EntityId owner, WorldView world) =>
        world.IsVolume(owner) ? Refusal.Mistake("nobody steps in for a volume") : null;

    // Asked when content loads and when somebody gets the rule.
    [IgnoreAllocation]
    protected internal override string? FindFault(Guarded parameters) =>
        !(parameters.Distance > 0 && float.IsFinite(parameters.Distance)) ? "'distance' is above 0"
        : parameters.Times is < 1 ? "'times' is 1 or more"
        : !(parameters.Angle is > 0 and <= PlannedEffect.FullCircle) ? "'angle' is above 0 and at most 360"
        : parameters.Counts.Count == 0 ? "'counts' names somebody"
        : parameters.Counts.FirstOrDefault(kind => !_abilities.IsKind(kind)) is { } unknown ? _abilities.NameKinds(unknown)
        : parameters.Counts.Contains(AbilityPlan.Dead) ? "'counts' says whose attacks, also once they are dead, so it goes without 'dead'"
        : _costs.FindFault(parameters.Costs) is { } unpayable ? unpayable
        : Abilities.TryGetConstant(parameters.Chance, out float chance) && !(chance is >= 0 and <= 1) ? "'chance' is from 0 to 1"
        : _abilities.Names.RolesIn(parameters.Chance).FirstOrDefault(static role => role is not (FactNames.Owner or CombatRules.Source or AbilityPlan.Target)) is { } role
            ? $"'chance' reads the '{role}', and there are only the '{CombatRules.Source}', who attacks, and the '{AbilityPlan.Target}', who is guarded, beside the guard, who has no role"
        : null;

    [NoAllocation]
    public Interception? Intercept(RuleAnswer rule, in ArrivingAttack attack)
    {
        WorldView world = rule.World;
        Guarded guarded = Parameters(rule);
        EntityId guard = rule.Source;
        DefinitionId ability = attack.Projectile == default ? attack.Ability : Abilities.TryGetOrigin(world, attack.Projectile, out AbilityOrigin origin) ? origin.Ability : default;
        // It has gone through them on its way, so they have taken it, and whoever is behind them is spared.
        bool hasTaken = attack.Projectile != default && world.HasStruck(attack.Projectile, guard);
        if (guard == attack.Target || guard == attack.Attacker
            || !CanStepIn(world, guard, attack, hasTaken)
            || !AbilityReach.IsWithin(world, guard, new AbilityTarget(attack.Target), guarded.Distance)
            || !PlannedEffect.IsWithin(guarded.Angle, FindWayTo(world, guard, attack), PlannedEffect.Forward(world, guard))
            || !_abilities.CountsShotsOf(world, guard, FindSource(world, attack), guarded.Counts)
            || ((guarded.Marks.Count > 0 || guarded.ExceptMarks.Count > 0) && !world.AbilityFitsMarks(ability, guarded.Marks, guarded.ExceptMarks))
            || !world.CanReach(guard, attack.Target)
            || GetChance(world, guarded, guard, attack) is not (> 0 and var chance)
            || !(hasTaken || _costs.TryPay(rule, guarded.Costs, guard)))
        {
            return null;
        }
        if (guarded.Times is { } most && !hasTaken)
        {
            int taken = State(rule).Taken + 1;
            SetStateIfApplied(rule, new(taken));
            if (taken >= most)
            {
                rule.EndIfApplied();
            }
        }
        return new Interception(guard) { Chance = chance, Ability = ability };
    }

    public void React(RuleContext rule, in Attached happened) => rule.WatchSource();

    public void React(RuleContext rule, in Awoke happened) => rule.WatchSource();

    public void React(RuleContext rule, in Renewed happened)
    {
        SetState(rule, default);
        rule.WatchSource();
    }

    // A renewal can have given them another one.
    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened)
    {
        if (watched == rule.Source)
        {
            rule.End();
        }
    }

    // Whatever is done to them has to be something that the attack could do to them if it had been aimed at them.
    private bool CanStepIn(WorldView world, EntityId guard, in ArrivingAttack attack, bool hasTaken) =>
        world.Has(guard, _abilities.Options.Life) && _abilities.Options.Life.CheckThatItCanAct(world, guard) is null && !world.IsHeld(guard)
            && (attack.Projectile != default ? hasTaken || world.CanStrike(attack.Projectile, guard)
                : _abilities.Find(attack.Ability) is { } ability && _abilities.CheckTarget(world, attack.Attacker, ability, new AbilityTarget(guard)) is null);

    // As for shots that are turned away, what somebody does for their maker counts as the deed of that one.
    private EntityId FindSource(WorldView world, in ArrivingAttack attack) =>
        attack.Projectile != default ? Abilities.GetSourceOfShot(world, attack.Projectile)
            : _abilities.Find(attack.Ability) is { } ability && AbilityOrigins.SeenBy(world, attack.Attacker, ability) is { } maker ? maker : attack.Attacker;

    private static Vector3 FindWayTo(WorldView world, EntityId guard, in ArrivingAttack attack) =>
        attack.Projectile != default ? -world.GetProjectile(attack.Projectile).Velocity
            : world.TryGetPlace(attack.Attacker, out _) ? PlannedEffect.MiddleOf(world, attack.Attacker) - PlannedEffect.MiddleOf(world, guard) : Vector3.Zero;

    private float GetChance(WorldView world, Guarded guarded, EntityId guard, in ArrivingAttack attack)
    {
        if (Abilities.TryGetConstant(guarded.Chance, out float always))
        {
            return always;
        }
        bool isThere = world.Exists(attack.Attacker);
        if (!isThere && _abilities.Names.NamesRole(guarded.Chance, CombatRules.Source))
        {
            return 0;
        }
        FactScope scope = isThere
            ? FactScope.Rent(_abilities.Names, world, [(FactNames.Owner, guard), (AbilityPlan.Target, attack.Target), (CombatRules.Source, attack.Attacker)])
            : FactScope.Rent(_abilities.Names, world, FactNames.Owner, guard, AbilityPlan.Target, attack.Target);
        try
        {
            return guarded.Chance.Evaluate(scope);
        }
        finally
        {
            scope.Return();
        }
    }
}
