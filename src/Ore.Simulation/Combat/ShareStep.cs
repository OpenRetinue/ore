// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Combat;

/// <summary>Leaves a share of what a blow does, such as by a curve of armour. Content calls it <c>share</c>.</summary>
public sealed record ShareStep : MitigationStep, INamesHarmKind
{
    /// <summary>The share that is left, such as <c>100 / (100 + target.armour)</c>. Above 1 the harm grows, as with a resistance below 0. If it names a source who is gone, all is left.</summary>
    public required Formula Kept { get; init; }

    /// <summary>The least share that is left, from 0 to 1.</summary>
    public double Least { get; init; }

    /// <summary>The least amount that is left of all parts that it counts for together, such as 2, or null for none. It is compared with the harm before resistance, and each part keeps its proportion, so it
    /// raises a blow that was smaller. What resistance and the other steps take away is taken from this amount too. A blow of 0 stays 0.</summary>
    public Formula? LeastAmount { get; init; }

    /// <summary>The kinds of harm that it counts for, with those that belong to them, or empty for all.</summary>
    public IReadOnlyList<DefinitionId> Kinds { get; init; } = [];

    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named => Kinds.Select(static (kind, index) => ($".kinds[{index}]", kind));

    /// <inheritdoc/>
    public override string? FindFault() =>
        Kept.IsConstant && !(Kept.Evaluate(null) >= 0) ? "Its kept is below 0."
            : !(Least >= 0 && Least <= 1) ? "Its least is from 0 to 1."
            : LeastAmount is { IsConstant: true } amount && !(amount.Evaluate(null) >= 0) ? "Its leastAmount is below 0."
            : null;

    /// <inheritdoc/>
    public override IEnumerable<(string Member, Formula Formula)> Formulas => LeastAmount is { } amount ? [(".kept", Kept), (".leastAmount", amount)] : [(".kept", Kept)];

    /// <inheritdoc/>
    protected internal override HarmList<HarmPart> Mitigate(in LandingBlow blow, in HarmList<HarmPart> parts)
    {
        double share = blow.LacksSourceOf(Kept) ? 1 : Math.Max(Least, blow.Evaluate(Kept));
        if (LeastAmount is { } amount && TotalBeforeResistance(parts, Kinds, blow.Kinds) is > 0 and double before)
        {
            share = Math.Max(share, blow.Evaluate(amount) / before);
        }
        return Scale(parts, share, Kinds, blow.Kinds);
    }
}
