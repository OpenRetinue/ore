// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

internal static class DictionaryGrowth
{
    // Smaller ones are no large copy, and many of them never fill up.
    private const int LeastToGrowAhead = 512;

    /// <summary>Makes a table larger if it is soon full, and returns false when nothing was to be done. Tables with an entry for each entity would otherwise all double in the same step.
    /// </summary>
    public static bool GrowAhead<TKey, TValue>(this Dictionary<TKey, TValue> table)
        where TKey : notnull
    {
        int capacity = table.Capacity;
        if (capacity < LeastToGrowAhead || table.Count < capacity / 4 * 3)
        {
            return false;
        }
        table.EnsureCapacity(capacity * 2);
        return true;
    }
}
