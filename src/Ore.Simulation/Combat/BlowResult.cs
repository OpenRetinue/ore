// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Combat;

/// <summary>What was drawn for a blow, before its amounts.</summary>
/// <param name="End">How it ended.</param>
/// <param name="IsCritical">Whether it was critical. For one of which nothing lands this is drawn only if a reaction answers it.</param>
public readonly record struct BlowResult(BlowEnd End, bool IsCritical = false)
{
    /// <summary>The avoidance step that held, or the default when none did.</summary>
    public DefinitionId Avoided { get; init; }

    /// <summary>The share that still lands of a blow that was avoided, such as half of one that was blocked.</summary>
    public double Kept { get; init; }

    /// <summary>By what a critical blow is multiplied, or null for <see cref="BlowNumbers.CriticalFactor"/>. Formulas of a reaction read it as <c>harm.critical</c>,
    /// so a game that draws the amounts in a way of its own sets it to what it multiplies with.</summary>
    public double? CriticalFactor { get; init; }

    /// <summary>Whether the blow does harm: it hit, or it was avoided and kept a share.</summary>
    public bool Lands => End == BlowEnd.Hit || Kept > 0;
}
