// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <summary>Works out the numbers of harm from what rules contribute.</summary>
internal sealed class HarmValues(Value<Resistance>? resistance, HarmKinds? kinds, BlowSteps steps)
{
    // Formulas give floats, of which 0.9 and 0.1 are a little less than 1 together.
    private const double AllButRounding = 1 - 1e-6;

    private readonly Value<Resistance> _resistance = resistance ?? kinds?.Resistance ?? new NoResistance();
    private readonly BlowSteps _steps = steps;

    public HarmKinds? Kinds { get; } = kinds;

    private readonly Round<AtRelease> _release = new(kinds);
    private readonly Round<AtLanding> _landing = new(null);

    /// <summary>What the source and its weapon deal, with the parts that their rules add.</summary>
    public BlowNumbers Release(WorldView world, in HarmContext context, in BlowNumbers blow) =>
        _release.WorkOut(world, context, blow with { Parts = world.AddHarm(context, Combine(blow.Parts)) });

    public BlowNumbers Land(WorldView world, in HarmContext context, in BlowNumbers blow) =>
        _landing.WorkOut(world, context, blow);

    public HarmList<HarmRange> Land(WorldView world, in HarmContext context, in HarmList<HarmRange> parts) =>
        _landing.WorkOut(world, context, Combine(parts));

    public HarmList<HarmPart> Resist(WorldView world, in HarmContext context, in HarmList<DrawnHarm> drawn)
    {
        HarmList<HarmPart> parts = default;
        foreach (DrawnHarm part in drawn)
        {
            double before = CheckedAmount.Limit(part.Amount);
            double share = _steps.LimitResistance(world.Get(_resistance, new Resistance(context, part.Kind)));
            parts.Add(new HarmPart(part.Kind, before, share >= AllButRounding ? 0 : CheckedAmount.Limit(before * (1 - share)), 0));
        }
        return parts;
    }

    /// <summary>Adds up the parts of one kind that are always there, each with a most that is no less than its least.</summary>
    public static HarmList<HarmRange> Combine(in HarmList<HarmRange> parts)
    {
        HarmList<HarmRange> combined = default;
        foreach (HarmRange part in parts)
        {
            combined = Combine(combined, part.Raised());
        }
        return combined;
    }

    /// <summary>Adds a part, each bound for itself, so that the most can be below the least.</summary>
    public static HarmList<HarmRange> Combine(in HarmList<HarmRange> parts, in HarmRange part)
    {
        if (!part.IsAlwaysThere)
        {
            return parts.With(part);
        }
        HarmList<HarmRange> combined = default;
        bool isIn = false;
        foreach (HarmRange other in parts)
        {
            bool isSame = !isIn && other.IsAlwaysThere && other.Kind == part.Kind;
            isIn |= isSame;
            combined.Add(isSame ? other with { Least = other.Least + part.Least, Most = other.Most + part.Most } : other);
        }
        return isIn ? combined : combined.With(part);
    }

    /// <summary>The parts, each with a most that is no less than its least.</summary>
    public static HarmList<HarmRange> Raise(in HarmList<HarmRange> parts)
    {
        HarmList<HarmRange> raised = default;
        foreach (HarmRange part in parts)
        {
            raised.Add(part.Raised());
        }
        return raised;
    }

    /// <summary>Whether <see cref="Combine(in HarmList{HarmRange}, in HarmRange)"/> adds a part to one that is there, so that it takes no room.</summary>
    public static bool IsAddedUp(in HarmList<HarmRange> parts, in HarmRange added)
    {
        foreach (HarmRange other in parts)
        {
            if (added.IsAlwaysThere && other.IsAlwaysThere && other.Kind == added.Kind)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>States whose rules say what a target resists.</summary>
    public static void DescribeLanding(in HarmContext context, QuestionScope scope)
    {
        Describe<AtLanding>(context, scope);

        static void Describe<TRound>(in HarmContext context, QuestionScope scope)
            where TRound : struct, IBlowRound => TRound.Describe(context, scope);
    }

    // The kinds say what the source deals more.
    private sealed class Round<TRound>(HarmKinds? kinds)
        where TRound : struct, IBlowRound
    {
        private readonly BoundValue<TRound> _bound = new(kinds);
        private readonly PartChanceValue<TRound> _part = new();
        private readonly HitChanceValue<TRound> _hit = new();
        private readonly CriticalChanceValue<TRound> _critical = new();
        private readonly CriticalFactorValue<TRound> _factor = new();

        public BlowNumbers WorkOut(WorldView world, in HarmContext context, in BlowNumbers blow) => new(
            WorkOut(world, context, blow.Parts),
            CheckedAmount.Finite(world.Get(_hit, new HitChance<TRound>(context, blow.HitChance))),
            blow.CanBeCritical ? CheckedAmount.Finite(world.Get(_critical, new CriticalChance<TRound>(context, blow.CriticalChance))) : 0,
            blow.CanBeCritical ? CheckedAmount.Finite(world.Get(_factor, new CriticalFactor<TRound>(context, blow.CriticalFactor))) : blow.CriticalFactor,
            blow.CanBeCritical);

        public HarmList<HarmRange> WorkOut(WorldView world, in HarmContext context, in HarmList<HarmRange> parts)
        {
            HarmList<HarmRange> result = default;
            foreach (HarmRange part in parts)
            {
                HarmRange range = new(
                    part.Kind,
                    CheckedAmount.Finite(
                        world.Get(_bound, new HarmBound<TRound>(context, part.Kind, IsMost: false, part.Least))),
                    CheckedAmount.Finite(
                        world.Get(_bound, new HarmBound<TRound>(context, part.Kind, IsMost: true, part.Most))),
                    CheckedAmount.Finite(world.Get(_part, new PartChance<TRound>(context, part.Kind, part.Chance))));
                result.Add(range.Raised());
            }
            return result;
        }
    }

    private sealed class BoundValue<TRound>(HarmKinds? kinds) : Value<HarmBound<TRound>>
        where TRound : struct, IBlowRound
    {
        private readonly HarmKinds? _kinds = kinds;

        protected internal override void Describe(in HarmBound<TRound> question, QuestionScope scope) =>
            TRound.Describe(question.Context, scope);

        protected internal override double GetBase(in HarmBound<TRound> question, WorldView world) =>
            question.Base * Math.Max(0, 1 + (_kinds?.GetDealt(world, question.Context.Source, question.Kind) ?? 0));
    }

    private sealed class PartChanceValue<TRound> : Value<PartChance<TRound>>
        where TRound : struct, IBlowRound
    {
        protected internal override void Describe(in PartChance<TRound> question, QuestionScope scope) =>
            TRound.Describe(question.Context, scope);

        protected internal override double GetBase(in PartChance<TRound> question, WorldView world) => question.Base;
    }

    private sealed class HitChanceValue<TRound> : Value<HitChance<TRound>>
        where TRound : struct, IBlowRound
    {
        protected internal override void Describe(in HitChance<TRound> question, QuestionScope scope) =>
            TRound.Describe(question.Context, scope);

        protected internal override double GetBase(in HitChance<TRound> question, WorldView world) => question.Base;
    }

    private sealed class CriticalChanceValue<TRound> : Value<CriticalChance<TRound>>
        where TRound : struct, IBlowRound
    {
        protected internal override void Describe(in CriticalChance<TRound> question, QuestionScope scope) =>
            TRound.Describe(question.Context, scope);

        protected internal override double GetBase(in CriticalChance<TRound> question, WorldView world) => question.Base;
    }

    private sealed class CriticalFactorValue<TRound> : Value<CriticalFactor<TRound>>
        where TRound : struct, IBlowRound
    {
        protected internal override void Describe(in CriticalFactor<TRound> question, QuestionScope scope) =>
            TRound.Describe(question.Context, scope);

        protected internal override double GetBase(in CriticalFactor<TRound> question, WorldView world) => question.Base;
    }

    // Resists nothing but what rules contribute.
    private sealed class NoResistance : Value<Resistance>
    {
        protected internal override void Describe(in Resistance question, QuestionScope scope) => DescribeLanding(question.Context, scope);

        protected internal override double GetBase(in Resistance question, WorldView world) => 0;
    }
}
