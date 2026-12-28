// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Characters.Equipment;

/// <summary>
/// Works out a change of what somebody wears before anything moves. The caller asks whether the inventory has room for what
/// comes off, and then does all of the change or none of it. A preview uses the same result and does nothing.
/// </summary>
public static class EquipmentChange
{
    /// <summary>Finds slots for an item where nothing has to come off, as for an item that is picked up.</summary>
    /// <param name="worn">What is worn now.</param>
    /// <param name="item">The item. The slots that it takes now count as free.</param>
    /// <param name="fits">The ways to wear it, the preferred one first. A ring has one for each finger.</param>
    /// <param name="slots">The first way whose slots are all free.</param>
    public static bool TryFindFree(
        ReadOnlySpan<WornItem> worn, int item, ReadOnlySpan<SlotSet> fits, out SlotSet slots) =>
        TryFindFewest(worn, item, fits, out slots, out int comesOff) && comesOff == 0;

    /// <summary>Finds the slots for an item where the fewest others have to come off.</summary>
    /// <param name="worn">What is worn now.</param>
    /// <param name="item">The item. The slots that it takes now count as free.</param>
    /// <param name="fits">The ways to wear it. Of two that are equally good, the first one is taken.</param>
    /// <param name="slots">The best way.</param>
    /// <param name="comesOff">How many other items have to come off for it.</param>
    /// <returns>False when there is no way to wear the item.</returns>
    public static bool TryFindFewest(
        ReadOnlySpan<WornItem> worn, int item, ReadOnlySpan<SlotSet> fits, out SlotSet slots, out int comesOff)
    {
        slots = default;
        comesOff = 0;
        bool found = false;
        foreach (SlotSet fit in fits)
        {
            if (fit.IsEmpty)
            {
                throw new ArgumentException("A way to wear an item takes at least one slot.", nameof(fits));
            }
            int count = 0;
            foreach (WornItem other in worn)
            {
                if (other.Item != item && other.Slots.Overlaps(fit))
                {
                    count++;
                }
            }
            if (!found || count < comesOff)
            {
                found = true;
                slots = fit;
                comesOff = count;
            }
        }
        return found;
    }

    /// <summary>
    /// What is worn after a change of one or more items. An item in the way of a wanted one comes off, with all its slots.
    /// </summary>
    /// <param name="worn">What is worn now.</param>
    /// <param name="wanted">The items to put on, each with its slots. One without slots is taken off.</param>
    /// <param name="after">Gets the items that stay, in their order, and then the wanted ones. It needs room for all of
    /// both lists.</param>
    /// <returns>How many items are worn afterwards.</returns>
    /// <exception cref="ArgumentException">Two wanted items take the same slot, or an item is wanted twice.</exception>
    public static int Plan(ReadOnlySpan<WornItem> worn, ReadOnlySpan<WornItem> wanted, Span<WornItem> after)
    {
        if (after.Length < worn.Length + wanted.Length)
        {
            throw new ArgumentException(
                $"There is room for {after.Length} items, and {worn.Length + wanted.Length} may be needed.", nameof(after));
        }
        for (int index = 0; index < wanted.Length; index++)
        {
            foreach (WornItem earlier in wanted[..index])
            {
                if (earlier.Item == wanted[index].Item || earlier.Slots.Overlaps(wanted[index].Slots))
                {
                    throw new ArgumentException(
                        $"The items {earlier.Item} and {wanted[index].Item} are the same or take the same slot.",
                        nameof(wanted));
                }
            }
        }
        int count = 0;
        foreach (WornItem item in worn)
        {
            if (!IsInTheWay(item, wanted))
            {
                after[count++] = item;
            }
        }
        foreach (WornItem item in wanted)
        {
            if (!item.Slots.IsEmpty)
            {
                after[count++] = item;
            }
        }
        return count;
    }

    /// <summary>
    /// The items that only the first list has. What was worn against what is worn afterwards gives the items that come off,
    /// and the other way round those that are put on. An item that only changes its slots is in neither.
    /// </summary>
    /// <param name="first">The list whose items are looked for.</param>
    /// <param name="second">The list that they are missing from.</param>
    /// <param name="items">Gets the items. It needs room for all of the first list.</param>
    /// <returns>How many there are.</returns>
    public static int FindOnlyInFirst(
        ReadOnlySpan<WornItem> first, ReadOnlySpan<WornItem> second, Span<int> items)
    {
        int count = 0;
        foreach (WornItem item in first)
        {
            if (!Contains(second, item.Item))
            {
                items[count++] = item.Item;
            }
        }
        return count;
    }

    private static bool IsInTheWay(WornItem item, ReadOnlySpan<WornItem> wanted)
    {
        foreach (WornItem other in wanted)
        {
            if (other.Item == item.Item || other.Slots.Overlaps(item.Slots))
            {
                return true;
            }
        }
        return false;
    }

    private static bool Contains(ReadOnlySpan<WornItem> list, int item)
    {
        foreach (WornItem other in list)
        {
            if (other.Item == item)
            {
                return true;
            }
        }
        return false;
    }
}
