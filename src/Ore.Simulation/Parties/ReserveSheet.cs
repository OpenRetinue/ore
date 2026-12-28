// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Parties;

/// <summary>The numbers that somebody had as they went into the reserve, for a screen. Nothing in play reads them: whoever comes back has what the rules of that moment say.</summary>
public sealed record ReserveSheet
{
    /// <summary>The current value of each attribute, the levels among them. One that could not be worked out for them is not there.</summary>
    public required IReadOnlyDictionary<DefinitionId, double> Attributes { get; init; }

    /// <summary>The amounts that they have, by the ids of <see cref="Amounts.GameAmounts.ByName"/>.</summary>
    public required IReadOnlyDictionary<string, SheetAmount> Amounts { get; init; }

    /// <summary>Their life, or null for somebody without.</summary>
    public SheetAmount? Life { get; init; }
}

/// <summary>An amount on a <see cref="ReserveSheet"/>.</summary>
/// <param name="Is">How much there was.</param>
/// <param name="Most">The most that there could be.</param>
public readonly record struct SheetAmount(double Is, double Most);

internal enum SheetPart
{
    Attribute,
    Amount,
    Life,
}

/// <summary>One number of a sheet.</summary>
/// <param name="Who">Whose it is.</param>
/// <param name="Part">What it is.</param>
/// <param name="Name">Which attribute or amount, or nothing for life.</param>
/// <param name="Is">Its value.</param>
/// <param name="Most">The most of an amount, or null for an attribute.</param>
internal readonly record struct SavedNumber(DefinitionId Who, SheetPart Part, string Name, double Is, double? Most);
