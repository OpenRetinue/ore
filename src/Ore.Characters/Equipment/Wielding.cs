// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Characters.Equipment;

/// <summary>
/// The rules of holding things in the hands that <see cref="EquipmentChange"/> leaves to the game: which hand an item that
/// fits either goes to, and which held item acts. An item that needs both hands takes both slots, so that putting it on
/// takes off what is in either hand, which <see cref="EquipmentChange.Plan"/> already does.
/// </summary>
public static class Wielding
{
    /// <summary>
    /// Puts the ways to wear an item that lie within the preferred slots first, each group in its own order. A wearer
    /// remembers the hand it last chose, so that a dagger put on after a sword goes where the player put the last one.
    /// </summary>
    /// <param name="fits">The ways to wear the item, the game's order.</param>
    /// <param name="preferred">The slots that the wearer prefers. Empty keeps the order.</param>
    /// <param name="ordered">Gets the ways in the new order. It needs room for all of them.</param>
    public static void PreferSlots(ReadOnlySpan<SlotSet> fits, SlotSet preferred, Span<SlotSet> ordered)
    {
        if (ordered.Length < fits.Length)
        {
            throw new ArgumentException($"There is room for {ordered.Length} ways, and there are {fits.Length}.", nameof(ordered));
        }
        int count = 0;
        foreach (SlotSet fit in fits)
        {
            if (!preferred.IsEmpty && IsWithin(fit, preferred))
            {
                ordered[count++] = fit;
            }
        }
        foreach (SlotSet fit in fits)
        {
            if (preferred.IsEmpty || !IsWithin(fit, preferred))
            {
                ordered[count++] = fit;
            }
        }
    }

    /// <summary>
    /// The held item that acts for a question, such as the melee weapon that strikes: the first in use, in the order of the
    /// slots, that passes the test, or a later one. A game puts the hand that the wearer chose first and then the others. An item in
    /// several of the slots counts once, at the first.
    /// </summary>
    /// <param name="worn">What is worn now.</param>
    /// <param name="slots">The slots to look in, in order.</param>
    /// <param name="sets">The weapon sets, or null when there are none.</param>
    /// <param name="chosen">The index of the chosen set, ignored without sets.</param>
    /// <param name="test">The question.</param>
    /// <param name="number">Which of those that pass, from 0.</param>
    /// <returns>The index in <paramref name="worn"/>, or -1.</returns>
    public static int FindActive<TTest>(ReadOnlySpan<WornItem> worn, ReadOnlySpan<int> slots, WeaponSets? sets, int chosen, TTest test, int number = 0)
        where TTest : IItemTest
    {
        for (int hand = 0; hand < slots.Length; hand++)
        {
            int index = FindIn(worn, slots[hand], sets, chosen);
            if (index >= 0 && !IsInAny(worn[index].Slots, slots[..hand]) && test.Passes(worn[index].Item) && number-- == 0)
            {
                return index;
            }
        }
        return -1;
    }

    internal static bool IsInAny(SlotSet item, ReadOnlySpan<int> slots)
    {
        foreach (int slot in slots)
        {
            if (item.Contains(slot))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The index in <paramref name="worn"/> of the item in use that takes <paramref name="slot"/>, or -1.</summary>
    /// <param name="worn">What is worn now.</param>
    /// <param name="slot">The slot.</param>
    /// <param name="sets">The weapon sets, or null when there are none.</param>
    /// <param name="chosen">The index of the chosen set, ignored without sets.</param>
    public static int FindIn(ReadOnlySpan<WornItem> worn, int slot, WeaponSets? sets, int chosen)
    {
        for (int index = 0; index < worn.Length; index++)
        {
            if (worn[index].Slots.Contains(slot) && (sets is null || sets.IsInUse(worn[index].Slots, chosen)))
            {
                return index;
            }
        }
        return -1;
    }

    private static bool IsWithin(SlotSet fit, SlotSet preferred) => (fit.Bits & ~preferred.Bits) == 0;
}
