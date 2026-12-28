// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <summary>Armour of the target, asked as <see cref="Armour"/>. Content calls it <c>armour</c>.</summary>
public sealed record ArmourStep : MitigationStep, INamesHarmKind
{
    private static readonly ArmourValue Value = new();

    /// <summary>How it lowers the blow.</summary>
    public ArmourMode Mode { get; init; }

    /// <summary>The armour before what rules contribute, such as <c>target.armour</c>.</summary>
    public Formula Base { get; init; } = Formula.FromNumber(0);

    /// <summary>The kinds of harm that it lowers, with those that belong to them, or empty for all.</summary>
    public IReadOnlyList<DefinitionId> Kinds { get; init; } = [];

    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named => Kinds.Select(static (kind, index) => ($".kinds[{index}]", kind));

    /// <inheritdoc/>
    public override string? FindFault() => Base.IsConstant && Base.Evaluate(null) < 0 ? "Its base is below 0." : null;

    /// <inheritdoc/>
    public override IEnumerable<(string Member, Formula Formula)> Formulas => [(".base", Base)];

    /// <inheritdoc/>
    protected internal override HarmList<HarmPart> Mitigate(in LandingBlow blow, in HarmList<HarmPart> parts)
    {
        double total = Total(parts, Kinds, blow.Kinds);
        double armour = total > 0 ? blow.World.Get(Value, new Armour(blow.Context, blow.Evaluate(Base))) : 0;
        if (armour <= 0)
        {
            return parts;
        }
        double factor = Mode == ArmourMode.Subtract ? Math.Max(0, total - armour) / total : total / (total + armour);
        return Scale(parts, factor, Kinds, blow.Kinds);
    }

    private sealed class ArmourValue : Value<Armour>
    {
        protected internal override void Describe(in Armour question, QuestionScope scope) => HarmValues.DescribeLanding(question.Context, scope);

        protected internal override double GetBase(in Armour question, WorldView world) => question.Base;
    }
}
