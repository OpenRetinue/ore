// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Frozen;
using Ore.Content;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>A set of items: the whole bonus its wearer has for each number of its different pieces worn.</summary>
/// <remarks>The game says which kinds of item are pieces, and counts them. Two of one kind are one piece. <see cref="WorldView.FindWorn"/> finds what is worn, and
/// <see cref="WorldView.TryGetWearer"/> is false for what is in a set of weapons that is not in use. Count again at <see cref="ItemsChanged"/> and
/// <see cref="SetChosen"/>, and put the new bonus in place of the one before, also when there is none any more.</remarks>
/// <typeparam name="TGift">What a bonus is, as the game defines it.</typeparam>
/// <param name="Id">The id of the set.</param>
public sealed record ItemSet<TGift>(DefinitionId Id)
{
    /// <summary>The bonus by the number of pieces worn. Each is the whole bonus at that number, not an addition to the lower ones.</summary>
    public IReadOnlyDictionary<int, TGift> Bonuses { get; init; } = FrozenDictionary<int, TGift>.Empty;

    /// <summary>The bonus of the highest number declared up to <paramref name="worn"/>, or false when none is.</summary>
    /// <param name="worn">How many different pieces are worn.</param>
    /// <param name="bonus">The whole bonus.</param>
    public bool TryGetBonus(int worn, out TGift? bonus)
    {
        int best = 0;
        bonus = default;
        foreach ((int count, TGift gift) in Bonuses)
        {
            if (count > best && count <= worn)
            {
                (best, bonus) = (count, gift);
            }
        }
        return best > 0;
    }
}
