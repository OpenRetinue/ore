// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Definitions;

/// <summary>How often something came.</summary>
/// <param name="Count">How many times it came.</param>
/// <param name="Of">Out of how many.</param>
/// <param name="StandardError">How far <see cref="Share"/> typically is from the true one by chance. It is 0 for what came never or always, though that can still be chance.</param>
public readonly record struct LootShare(long Count, long Of, double StandardError)
{
    /// <summary>The part from 0 to 1, or 0 if there was nothing to count.</summary>
    public double Share => Of == 0 ? 0 : Count / (double)Of;
}

/// <summary>An item, or all with one mark, in the rolls of <see cref="LootOdds"/>.</summary>
/// <param name="Rolls">The rolls that gave any.</param>
/// <param name="Mean">How many such a roll gave on average.</param>
/// <param name="Least">The fewest that such a roll gave.</param>
/// <param name="Most">The most that a roll gave.</param>
public readonly record struct LootFound(LootShare Rolls, double Mean, long Least, long Most);

/// <summary>The item levels in the rolls of <see cref="LootOdds"/>.</summary>
/// <param name="Least">The lowest.</param>
/// <param name="Mean">The average.</param>
/// <param name="Most">The highest.</param>
public readonly record struct LootLevels(int Least, double Mean, int Most);
