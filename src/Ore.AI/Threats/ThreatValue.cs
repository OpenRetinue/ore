// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Threats;

internal sealed class ThreatValue(AwarenessOptions options) : Value<ThreatMade>
{
    private readonly AwarenessOptions _options = options;

    /// <summary>The names of the formulas, once <see cref="ThreatRules.AddThreat"/> has added the rules that have some.</summary>
    public FactNames? Names { get; set; }

    protected override void Describe(in ThreatMade question, QuestionScope scope)
    {
        scope.AddTarget(question.Observer);
        scope.SetSource(question.Source);
    }

    protected override double GetBase(in ThreatMade question, WorldView world)
    {
        // An author who says how much a healing counts does not mean those who only look on.
        if (!question.IsOnlooker && Names is { } names && world.FindParameters<FeelsThreat>(question.Observer, alsoIdle: false) is { } feels && feels.Kinds.TryGetValue(question.Kind, out Formula? formula))
        {
            return Evaluate(names, world, question, formula);
        }
        double threat = _options.GetThreat(world, new Provocation(question.Observer, question.Source, question.Kind, question.Amount)
        {
            Healed = question.Healed,
            IsOnlooker = question.IsOnlooker,
        });
        return threat >= 0 && double.IsFinite(threat) ? threat : throw NoThreat(threat);
    }

    /// <summary>The threat of something, 0 or more, and 0 without asking anybody if there is nothing of it, such as for a blow that missed.</summary>
    public double Of(WorldView world, in ThreatMade made)
    {
        double threat = made.Amount > 0 && !(made.IsOnlooker && GetBase(made, world) == 0) ? Math.Max(0, world.Get(this, made)) : 0;
        return double.IsFinite(threat) ? threat : throw NoThreat(threat);
    }

    /// <summary>The seconds in which threats to an observer halve by their own rule, or null.</summary>
    public float? FindHalvesIn(WorldView world, EntityId observer) => Names is null ? null : world.FindParameters<FeelsThreat>(observer, alsoIdle: false)?.HalvesIn;

    private static double Evaluate(FactNames names, WorldView world, in ThreatMade question, Formula formula)
    {
        FactScope scope = FactScope.Rent(
            names, world, (FactNames.Owner, question.Observer), (CombatRules.Source, question.Source), (FeelsThreat.Healed, question.Healed));
        scope.About = ThreatAmount.Of(question.Amount);
        try
        {
            return Math.Max(0, formula.Evaluate(scope));
        }
        finally
        {
            scope.Return();
        }
    }

    // Text only for the exception that it throws.
    [IgnoreAllocation]
    private static InvalidOperationException NoThreat(double threat) => new($"{threat} is no threat.");
}
