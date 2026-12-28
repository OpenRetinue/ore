// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>The kinds of harm of a game, from <see cref="HarmKindRules.AddHarmKinds"/>. A kind that only code names belongs to no family, and nobody
/// resists it but through rules.</summary>
public sealed class HarmKinds
{
    private readonly FactNames _names;
    private readonly Func<DefinitionId, HarmKind?> _find;

    internal HarmKinds(FactNames names, Func<DefinitionId, HarmKind?> find)
    {
        (_names, _find) = (names, find);
        Resistance = new ResistanceOfKinds(this);
    }

    /// <summary>The share of a kind that a target resists, with what rules contribute and the most that the kind allows.</summary>
    public Value<Resistance> Resistance { get; }

    /// <summary>The share of a kind that somebody resists, with its families, what rules contribute and the most that the kind allows, such
    /// as for a sheet. Rules that depend on the attacker count as they do without one.</summary>
    public double GetResistance(WorldView world, EntityId target, DefinitionId kind)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Get(Resistance, new Resistance(new HarmContext { Target = target }, kind));
    }

    /// <summary>Whether content can name a kind. Without any kind of content, it can name all.</summary>
    internal Predicate<DefinitionId> Knows { get; init; } = static _ => true;

    /// <summary>The limits of the game, once it has life with these kinds.</summary>
    internal BlowSteps? Steps { get; set; }

    /// <summary>As <see cref="IsWithin(DefinitionId, DefinitionId)"/>, for a game that may have no kinds of content.</summary>
    internal static bool IsWithin(HarmKinds? kinds, DefinitionId kind, DefinitionId family) => kinds?.IsWithin(kind, family) ?? (kind == family);

    /// <summary>Whether a kind is another one or belongs to it as to a family, also through others.</summary>
    public bool IsWithin(DefinitionId kind, DefinitionId family)
    {
        if (kind == family)
        {
            return true;
        }
        for (HarmKind? one = _find(kind); one is not null; one = FamilyOf(one))
        {
            if (one.Of?.Id == family)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The families that a kind belongs to, the closest first. It is not among them.</summary>
    public IEnumerable<DefinitionId> GetFamilies(DefinitionId kind)
    {
        for (HarmKind? one = _find(kind); one?.Of is { } family; one = FamilyOf(one))
        {
            yield return family.Id;
        }
    }

    /// <inheritdoc cref="GetFamilies(DefinitionId)"/>
    /// <param name="kind">The kind.</param>
    /// <param name="families">Where the families are added.</param>
    [NoAllocation]
    public void GetFamilies(DefinitionId kind, List<DefinitionId> families)
    {
        ArgumentNullException.ThrowIfNull(families);
        for (HarmKind? one = _find(kind); one?.Of is { } family; one = FamilyOf(one))
        {
            families.Add(family.Id);
        }
    }

    /// <summary>What is left of a kind with all that belong to it.</summary>
    public double GetLeft(in HarmOutcome outcome, DefinitionId family) => outcome.GetLeft(family, this);

    /// <summary>Takes away from what is left of a kind with all that belong to it, and from each as large a share.</summary>
    /// <inheritdoc cref="HarmOutcome.Absorb(DefinitionId, double)"/>
    public HarmOutcome Absorb(in HarmOutcome outcome, DefinitionId family, double amount) => outcome.Absorb(family, amount, this);

    /// <summary>The share of a kind that somebody deals more, with its families, 0.2 for a fifth more. It is 0 for nobody. <see cref="Life.Release(WorldView, EntityId, EntityId, in BlowNumbers)"/> counts
    /// it already, and a rule that asks for <see cref="Harm"/> without that multiplies by it.</summary>
    public double GetDealt(WorldView world, EntityId source, DefinitionId kind)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Exists(source) ? AddUp(world, source, kind, static one => one.Dealt) : 0;
    }

    /// <summary>An amount with what its source deals more, for a game that may have no kinds of content.</summary>
    internal static double GetDealtAmount(HarmKinds? kinds, WorldView world, EntityId source, DefinitionId kind, double amount) =>
        amount * Math.Max(0, 1 + (kinds?.GetDealt(world, source, kind) ?? 0));

    internal double GetResisted(WorldView world, EntityId target, DefinitionId kind) => AddUp(world, target, kind, static one => one.Resisted);

    internal double Limit(WorldView world, EntityId target, DefinitionId kind, double share)
    {
        for (HarmKind? one = _find(kind); one is not null; one = FamilyOf(one))
        {
            if (one.Most is { } most)
            {
                share = Math.Min(share, Evaluate(world, target, most));
                break;
            }
        }
        for (HarmKind? one = _find(kind); one is not null; one = FamilyOf(one))
        {
            if (one.Least is { } least)
            {
                return Math.Max(share, Evaluate(world, target, least));
            }
        }
        return share;
    }

    [NoAllocation]
    internal HarmKind? FamilyOf(HarmKind kind) => kind.Of is { } family ? _find(family.Id) : null;

    private double AddUp(WorldView world, EntityId who, DefinitionId kind, Func<HarmKind, Formula?> shareOf)
    {
        double sum = 0;
        for (HarmKind? one = _find(kind); one is not null; one = FamilyOf(one))
        {
            sum += shareOf(one) is { } share ? Evaluate(world, who, share) : 0;
        }
        return sum;
    }

    private float Evaluate(WorldView world, EntityId who, Formula formula)
    {
        FactScope scope = FactScope.Rent(_names, world, FactNames.Owner, who);
        float value = formula.Evaluate(scope);
        scope.Return();
        return value;
    }

    private sealed class ResistanceOfKinds(HarmKinds kinds) : Value<Resistance>
    {
        private readonly HarmKinds _kinds = kinds;

        protected internal override void Describe(in Resistance question, QuestionScope scope) => HarmValues.DescribeLanding(question.Context, scope);

        protected internal override double GetBase(in Resistance question, WorldView world) =>
            _kinds.GetResisted(world, question.Context.Target, question.Kind);

        internal override double Limit(in Resistance question, double value, WorldView world) =>
            _kinds.Limit(world, question.Context.Target, question.Kind, value) is var limited && _kinds.Steps is { } steps ? steps.LimitResistance(limited) : limited;
    }
}
