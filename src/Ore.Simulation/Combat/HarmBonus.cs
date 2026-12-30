// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.CompilerServices;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>Its owner, or whoever wears it, does more with the blows they strike while a condition holds, such as from behind. It counts in the
/// round <see cref="AtLanding"/>, before resistance. Content calls it <c>ore:harm-bonus</c>, which <see cref="CombatRules.AddHarmBonuses"/>
/// adds.</summary>
/// <remarks>A blow that has left its source, such as an arrow, does not ask its source at the landing. A shot carries copies of the bonuses of its
/// source instead, made with <see cref="CombatRules.CarryBonuses(WorldView, EntityId, BlowStart)"/> when it leaves, whose conditions read where it left from.</remarks>
public sealed record HarmBonus : RuleParameters, INamesHarmKind
{
    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named => Kind is { } kind ? [(".kind", kind)] : [];

    /// <summary>The only kind of harm it is about, with those that belong to it, or null for every part.</summary>
    public DefinitionId? Kind { get; init; }

    /// <summary>What it adds, as a share of the part, such as 0.5 for half as much again.</summary>
    public double Share { get; init; }

    /// <summary>What it adds to the part.</summary>
    public double Adds { get; init; }

    /// <summary>When it counts, read with the roles <c>source</c> and <c>target</c> of the blow, or null for always.</summary>
    public Condition? When { get; init; }

    /// <summary>Where the blow that carries this copy left from, for <c>bearing</c>, <c>behind</c>, <c>height</c> and <c>distance</c>; null
    /// for the bonus of the source itself.</summary>
    public BlowStart? From { get; init; }
}

internal sealed class HarmBonusRule(FactNames names, HarmKinds? kinds) : Rule<HarmBonus>, IContribute<HarmBound<AtLanding>>
{
    internal const string Name = "ore:harm-bonus";

    private readonly FactNames _names = names;
    private readonly HarmKinds? _kinds = kinds;

    // Each shot carries copies of the bonuses of its user, with the same conditions.
    private readonly ConditionalWeakTable<Condition, object> _checked = [];

    protected internal override string? FindFault(HarmBonus parameters) =>
        !double.IsFinite(parameters.Share) || !double.IsFinite(parameters.Adds) ? "what it adds is not finite"
            : parameters.When is { } when && !ReadsOnlyThoseOfBlow(when)
                ? "its condition reads a role that a blow does not have: there are only the '" + CombatRules.Source + "' and the '" + CombatRules.Target + "'"
            : null;

    private bool ReadsOnlyThoseOfBlow(Condition when)
    {
        if (_checked.TryGetValue(when, out _))
        {
            return true;
        }
        if (_names.RolesIn(when).Any(static role => role is not (CombatRules.Source or CombatRules.Target)))
        {
            return false;
        }
        _checked.AddOrUpdate(when, when);
        return true;
    }

    public void Contribute(RuleAnswer rule, in HarmBound<AtLanding> question, Role role, Contributions to)
    {
        HarmBonus bonus = Parameters(rule);
        bool counts = bonus.From is null ? role.IsSource : role.IsMeans;
        if (!counts || (bonus.Kind is { } kind && !HarmKinds.IsWithin(_kinds, question.Kind, kind)) || !Holds(rule.World, rule.Owner, bonus, question.Context))
        {
            return;
        }
        to.Add(bonus.Adds);
        to.Scale(bonus.Share);
    }

    // A shot that somebody has turned away comes from there.
    private bool Holds(WorldView world, EntityId carrier, HarmBonus bonus, in HarmContext context)
    {
        if (bonus.When is not { } when)
        {
            return true;
        }
        // Nothing is known of a source who is gone but where the blow left from.
        if (!world.Exists(context.Source) && _names.NamesRole(when, CombatRules.Source))
        {
            return false;
        }
        BlowOrigin origin = world.PerWorld<BlowOrigin>();
        BlowStart? before = origin.Place;
        FactScope scope = FactScope.Rent(_names, world, CombatRules.Source, context.Source, CombatRules.Target, context.Target);
        origin.Place = world.TryGetProjectile(carrier, out Projectile shot) && shot.FindBlowOrigin(world) is { } start ? start : bonus.From;
        try
        {
            return when.Holds(scope);
        }
        finally
        {
            origin.Place = before;
            scope.Return();
        }
    }
}

// Where the blow whose condition is read left from, while it is read, in place of where its source stands.
internal sealed class BlowOrigin
{
    public BlowStart? Place { get; set; }
}
