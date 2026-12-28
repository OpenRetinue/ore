// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <summary>The steps of a blow that a game can replace, in their order. Like a <see cref="Rule"/>, one object serves every blow,
/// so it has no fields that change.</summary>
public class BlowSteps
{
    private readonly BlowSettings? _settings;
    private readonly ContentRecord<BlowSettings>? _record;
    private readonly FactNames? _names;
    private readonly AvoidanceChanceValue _chance = new();

    /// <summary>Makes the steps of a blow.</summary>
    /// <param name="avoidance">The ways for a target to avoid a blow, in their order, or none.</param>
    /// <param name="mitigation">The steps that lower what a blow does after resistance, in their order, or none.</param>
    /// <exception cref="ArgumentException">A step is not valid.</exception>
    public BlowSteps(IEnumerable<AvoidanceStep>? avoidance = null, IEnumerable<MitigationStep>? mitigation = null)
        : this(new BlowSettings { Avoidance = [.. avoidance ?? []], Mitigation = [.. mitigation ?? []] })
    {
    }

    /// <summary>Makes the steps of a blow as settings say.</summary>
    /// <param name="settings">The settings.</param>
    /// <exception cref="ArgumentException">A step or a limit is not valid.</exception>
    public BlowSteps(BlowSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        foreach ((string member, string fault) in settings.FindFaults(names: null))
        {
            throw new ArgumentException($"The blow settings are not valid at {member}: {fault}", nameof(settings));
        }
        _settings = settings;
    }

    /// <summary>Makes the steps of a blow as the file of <see cref="CombatRules.AddBlowSteps"/> says.</summary>
    /// <param name="record">The file.</param>
    /// <param name="names">The names that its formulas read.</param>
    protected internal BlowSteps(ContentRecord<BlowSettings> record, FactNames names) => (_record, _names) = (record, names);

    /// <summary>The settings: those given, or those of the content as last loaded.</summary>
    public BlowSettings Settings => _settings ?? _record!.ValueOrDefault ?? BlowSettings.None;

    /// <summary>The steps that can keep a blow from landing, in the order in which they are drawn.</summary>
    public IReadOnlyList<AvoidanceStep> Avoidance => Settings.Avoidance;

    /// <summary>Draws how a blow ends. Without a game's own step, that is the hit roll, then the avoidance steps in their order, then
    /// the critical roll of a blow that lands. A roll is drawn only when it is reached.</summary>
    /// <param name="strike">The blow.</param>
    /// <param name="numbers">The ranges and chances after both rounds. A chance can be below 0 or above 1.</param>
    /// <param name="rolls">Reads the state, such as the chance of the target to dodge, and draws.</param>
    protected internal virtual BlowResult DrawResult(in Strike strike, in BlowNumbers numbers, OperationRolls rolls)
    {
        if (!rolls.Random.Chance(numbers.HitChance))
        {
            return new BlowResult(BlowEnd.Missed);
        }
        BlowResult result = new(BlowEnd.Hit);
        HarmContext context = strike.Context;
        IReadOnlyList<AvoidanceStep> avoidance = Settings.Avoidance;
        LandingBlow blow = new(rolls.World, context, null, _names);
        for (int index = 0; index < avoidance.Count; index++)
        {
            AvoidanceStep step = avoidance[index];
            if (!step.CountsFor(context.Ability, rolls.World))
            {
                continue;
            }
            double chance = rolls.World.Get(_chance, new AvoidanceChance(context, step.Kind, blow.Evaluate(step.Chance)));
            if (chance > 0 && rolls.Random.Chance(chance))
            {
                result = new BlowResult(step.End) { Avoided = step.Kind, Kept = step.Kept };
                break;
            }
        }
        return result.Lands ? result with { IsCritical = rolls.Random.Chance(numbers.CriticalChance) } : result;
    }

    /// <summary>Draws the amounts, also of a blow that did not hit, since they are told. Without a game's own step, a critical blow
    /// does what was drawn times its <see cref="BlowResult.CriticalFactor"/>, and one that was avoided but lands does its share.</summary>
    /// <param name="strike">The blow.</param>
    /// <param name="numbers">The ranges and chances after both rounds.</param>
    /// <param name="result">How the blow ended, with the factor of a critical one.</param>
    /// <param name="rolls">Reads the state, and draws.</param>
    protected internal virtual HarmList<DrawnHarm> DrawAmounts(
        in Strike strike, in BlowNumbers numbers, BlowResult result, OperationRolls rolls) =>
        Draw(numbers.Parts, (result.IsCritical ? result.CriticalFactor ?? numbers.CriticalFactor : 1) * (result.Lands && result.End != BlowEnd.Hit ? result.Kept : 1), rolls.Random);

    /// <summary>Lowers what a blow that lands does after resistance, by the mitigation steps in their order.</summary>
    /// <param name="strike">The blow.</param>
    /// <param name="parts">The parts after resistance.</param>
    /// <param name="kinds">The kinds of harm of the content, or null.</param>
    /// <param name="world">The world.</param>
    protected internal virtual HarmList<HarmPart> Mitigate(in Strike strike, in HarmList<HarmPart> parts, HarmKinds? kinds, WorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        IReadOnlyList<MitigationStep> steps = Settings.Mitigation;
        LandingBlow blow = new(world, strike.Context, kinds, _names);
        HarmList<HarmPart> mitigated = parts;
        for (int index = 0; index < steps.Count; index++)
        {
            // A step of a game can take more than there is.
            HarmList<HarmPart> left = default;
            foreach (HarmPart part in steps[index].Mitigate(blow, mitigated))
            {
                left.Add(part with { AfterResistance = CheckedAmount.Limit(part.AfterResistance) });
            }
            mitigated = left;
        }
        return mitigated;
    }

    internal double LimitResistance(double share)
    {
        BlowSettings settings = Settings;
        share = settings.MostResisted is { } most ? Math.Min(share, most) : share;
        return settings.LeastResisted is { } least ? Math.Max(share, least) : share;
    }

    /// <summary>Takes away what the target blocks of a blow that hits, with <see cref="HarmOutcome.Absorb(double)"/>. Without a
    /// game's own step, that is nothing. It comes after the mitigation steps and before the rules that replace the outcome.</summary>
    protected internal virtual HarmOutcome BlockPart(in Strike strike, in HarmOutcome outcome, OperationRolls rolls) => outcome;

    /// <summary>Draws every part once: whether it is there, and how much it does.</summary>
    protected internal static HarmList<DrawnHarm> Draw(in HarmList<HarmRange> parts, double factor, RandomNumbers random)
    {
        HarmList<DrawnHarm> drawn = default;
        foreach (HarmRange part in parts)
        {
            if (part.TryDraw(random, out double amount))
            {
                drawn.Add(new DrawnHarm(part.Kind, amount * factor));
            }
        }
        return drawn;
    }

    private sealed class AvoidanceChanceValue : Value<AvoidanceChance>
    {
        protected internal override void Describe(in AvoidanceChance question, QuestionScope scope) =>
            HarmValues.DescribeLanding(question.Context, scope);

        protected internal override double GetBase(in AvoidanceChance question, WorldView world) => question.Base;
    }
}
