// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Simulation.Items.Modifiers;

/// <summary>Where a game keeps its rarities and modifiers.</summary>
public sealed record ModifierOptions
{
    /// <summary>The folder of the <see cref="ItemRarity"/> definitions.</summary>
    public string RarityFolder { get; init; } = "rarities";

    /// <summary>The folder of the <see cref="ItemModifier{TGift}"/> definitions.</summary>
    public string Folder { get; init; } = "modifiers";

    /// <summary>A formula for the luck of a draw of loot, such as <c>killer.luck</c>, or null for 0. It reads what the formulas of the table read, and each name that reads
    /// somebody whom the draw does not have is 0, such as the killer in the table of a store. It counts by <see cref="ItemRarity.WeightPerLuck"/> and <see cref="ItemRarity.LuckScale"/>.</summary>
    public string? Luck { get; init; }
}
