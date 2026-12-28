// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Characters.Equipment;

/// <summary>
/// The slots that an item takes while it is worn. A game numbers its own slots from 0 to 63. A sword that needs both hands
/// takes two of them, and a robe may take those of the chest and the legs.
/// </summary>
// Without the attribute, JSON would skip the constructor of a struct and leave the set empty.
[method: JsonConstructor]
public readonly record struct SlotSet(ulong Bits)
{
    /// <summary>Whether no slot is in the set.</summary>
    public bool IsEmpty => Bits == 0;

    /// <summary>The set of these slots, numbered from 0 to 63. Another number is an <see cref="ArgumentOutOfRangeException"/>.</summary>
    public static SlotSet Of(params ReadOnlySpan<int> slots)
    {
        ulong bits = 0;
        foreach (int slot in slots)
        {
            bits |= GetBit(slot);
        }
        return new(bits);
    }

    /// <summary>Whether the slot is in the set. A number outside 0 to 63 is an <see cref="ArgumentOutOfRangeException"/>.</summary>
    public bool Contains(int slot) => (Bits & GetBit(slot)) != 0;

    /// <summary>Whether the two sets have a slot in common.</summary>
    public bool Overlaps(SlotSet other) => (Bits & other.Bits) != 0;

    private static ulong GetBit(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slot, 63);
        return 1UL << slot;
    }
}
