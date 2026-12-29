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

    /// <summary>The kinds of harm that it counts for, with those that belong to them, or empty for all.</summary>
    public IReadOnlyList<DefinitionId> Kinds { get; init; } = [];

    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named => Kinds.Select(static (kind, index) => ($".kinds[{index}]", kind));

    /// <inheritdoc/>
    public override string? FindFault() =>
        Kept.IsConstant && !(Kept.Evaluate(null) >= 0) ? "Its kept is below 0."
            : !(Least >= 0 && Least <= 1) ? "Its least is from 0 to 1."
            : null;

    /// <inheritdoc/>
    public override IEnumerable<(string Member, Formula Formula)> Formulas => [(".kept", Kept)];

    /// <inheritdoc/>
    protected internal override HarmList<HarmPart> Mitigate(in LandingBlow blow, in HarmList<HarmPart> parts) =>
        blow.LacksSourceOf(Kept) ? parts : Scale(parts, Math.Max(Least, blow.Evaluate(Kept)), Kinds, blow.Kinds);
}
