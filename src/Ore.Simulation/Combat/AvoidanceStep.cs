// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Combat;

/// <summary>A way for the target to avoid a blow that would hit, such as a dodge, a parry or a block. The steps of a game are taken
/// in their order after the hit roll, and the first that holds ends the blow or reduces it. Its chance is asked as an
/// <see cref="AvoidanceChance"/>, and nothing is drawn when that is 0 or less, so a target that cannot avoid leaves the draws alone.
/// </summary>
public sealed record AvoidanceStep
{
    /// <summary>What the step is called, which rules name in <see cref="AvoidanceChance.Kind"/> and presentation shows.</summary>
    public required DefinitionId Kind { get; init; }

    /// <summary>How the blow ends when the step holds. It cannot be <see cref="BlowEnd.Hit"/>.</summary>
    public BlowEnd End { get; init; } = BlowEnd.Dodged;

    /// <summary>The chance before rules contribute, where 1 is always. In content it can read the roles <c>source</c> and <c>target</c>, as in
    /// <c>behind ? 0 : target.block_chance</c>.</summary>
    public Formula Chance { get; init; } = Formula.FromNumber(0);

    /// <summary>The share of the blow that still lands when the step holds, such as half for a block, or 0 for none.</summary>
    public double Kept { get; init; }

    /// <summary>The marks of which the ability of a blow needs one for the step to count, or none for all blows. A shot has the ability that shot it. A blow without an
    /// ability has no marks.</summary>
    public IReadOnlyList<DefinitionId> Marks { get; init; } = [];

    /// <summary>The marks with which the ability of a blow leaves the step out, such as spells for a dodge.</summary>
    public IReadOnlyList<DefinitionId> ExceptMarks { get; init; } = [];

    internal bool CountsFor(DefinitionId ability, WorldView world) => world.AbilityFitsMarks(ability, Marks, ExceptMarks);

    internal string? FindFault() =>
        End == BlowEnd.Hit ? "it ends as a hit"
            : Kept is not (>= 0 and < 1) ? "what it keeps is not at least 0 and less than 1"
            : null;
}
