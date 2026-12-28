// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;

namespace Ore.Simulation.Combat;

/// <summary>A blow that does less than a least amount after resistance does nothing. Content calls it <c>threshold</c>.</summary>
public sealed record ThresholdStep : MitigationStep
{
    /// <summary>The least that a blow has to do.</summary>
    public Formula Least { get; init; } = Formula.FromNumber(0);

    /// <inheritdoc/>
    public override string? FindFault() => Least.IsConstant && Least.Evaluate(null) < 0 ? "Its least is below 0." : null;

    /// <inheritdoc/>
    public override IEnumerable<(string Member, Formula Formula)> Formulas => [(".least", Least)];

    /// <inheritdoc/>
    protected internal override HarmList<HarmPart> Mitigate(in LandingBlow blow, in HarmList<HarmPart> parts) =>
        Total(parts, [], null) < blow.Evaluate(Least) ? Scale(parts, 0, [], null) : parts;
}
