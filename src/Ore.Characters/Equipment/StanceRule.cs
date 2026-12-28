// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Characters.Equipment;

/// <summary>
/// One line of a <see cref="StanceTable"/>: the stance taken when the main hand and each other hand hold these grips. A grip is
/// 0 or more, <see cref="Empty"/> for a hand that holds nothing, or <see cref="Any"/> for a hand whatever it holds.
/// </summary>
/// <param name="Main">The grip in the main hand.</param>
/// <param name="Off">The grip in the off hand, and in every other one of somebody with more. An item that takes the main hand and others leaves
/// those empty.</param>
/// <param name="Stance">The stance, a number that the game chooses.</param>
public readonly record struct StanceRule(int Main, int Off, int Stance)
{
    /// <summary>Matches a hand that holds nothing.</summary>
    public const int Empty = -1;

    /// <summary>Matches a hand whatever it holds, or nothing.</summary>
    public const int Any = -2;
}
