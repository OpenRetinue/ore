// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;

namespace Ore.Characters.Equipment;

/// <summary>
/// Sets of slots of which one is in use at a time, such as a sword with a shield and a bow. Each set has slots of its own,
/// and everything stays in its slots when another set is chosen. Changing sets is therefore one number that changes, needs no
/// room in the inventory and cannot fail halfway.
/// </summary>
public sealed class WeaponSets
{
    /// <param name="sets">The slots of each set.</param>
    /// <exception cref="ArgumentException">There is no set, a set has no slots, or two sets share one.</exception>
    public WeaponSets(ImmutableArray<SlotSet> sets)
    {
        if (sets.IsDefaultOrEmpty)
        {
            throw new ArgumentException("There has to be at least one set.", nameof(sets));
        }
        for (int index = 0; index < sets.Length; index++)
        {
            if (sets[index].IsEmpty)
            {
                throw new ArgumentException($"The set {index} has no slots.", nameof(sets));
            }
            for (int earlier = 0; earlier < index; earlier++)
            {
                if (sets[earlier].Overlaps(sets[index]))
                {
                    throw new ArgumentException($"The sets {earlier} and {index} share a slot.", nameof(sets));
                }
            }
        }
        Sets = sets;
    }

    /// <summary>The slots of each set, which is chosen by its index.</summary>
    public ImmutableArray<SlotSet> Sets { get; }

    /// <summary>
    /// Whether an item in these slots is in use, so that it is seen and has its effects. Slots outside all sets always are.
    /// It also tells which ways to wear an item belong to the chosen set.
    /// </summary>
    /// <param name="slots">The slots of the item.</param>
    /// <param name="chosen">The index of the chosen set.</param>
    public bool IsInUse(SlotSet slots, int chosen)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chosen);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chosen, Sets.Length);
        for (int index = 0; index < Sets.Length; index++)
        {
            if (index != chosen && Sets[index].Overlaps(slots))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Whether an item in these slots belongs to a set, so that it is in use only with that one.</summary>
    /// <param name="slots">The slots of the item.</param>
    public bool IsInAnySet(SlotSet slots)
    {
        foreach (SlotSet set in Sets)
        {
            if (set.Overlaps(slots))
            {
                return true;
            }
        }
        return false;
    }
}
