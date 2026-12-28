// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Finds the nearest of many without sorting all.</summary>
internal static class Nearest
{
    /// <summary>Puts the nearest first, in any order.</summary>
    /// <param name="distances">How far each is.</param>
    /// <param name="found">Who they are, moved along with their distances.</param>
    /// <param name="count">How many are wanted.</param>
    /// <returns>How many are first now: with everybody who is as far away as the last one wanted, or the order in which they came would decide between them.</returns>
    public static int PutFirst(Span<float> distances, Span<int> found, int count)
    {
        if (count <= 0 || count >= distances.Length)
        {
            return Math.Clamp(count, 0, distances.Length);
        }
        int last = count - 1;
        int low = 0;
        int high = distances.Length - 1;
        while (low < high)
        {
            float middle = MedianOf(distances[low], distances[(low + high) / 2], distances[high]);
            int left = low;
            int right = high;
            while (left <= right)
            {
                while (distances[left] < middle)
                {
                    left++;
                }
                while (distances[right] > middle)
                {
                    right--;
                }
                if (left <= right)
                {
                    Swap(distances, found, left++, right--);
                }
            }
            if (last <= right)
            {
                high = right;
            }
            else if (last >= left)
            {
                low = left;
            }
            else
            {
                break;
            }
        }
        int first = count;
        for (int index = count; index < distances.Length; index++)
        {
            if (distances[index] == distances[last])
            {
                Swap(distances, found, index, first++);
            }
        }
        return first;
    }

    private static float MedianOf(float one, float two, float three) => Math.Max(Math.Min(one, two), Math.Min(Math.Max(one, two), three));

    private static void Swap(Span<float> distances, Span<int> found, int one, int other)
    {
        (distances[one], distances[other]) = (distances[other], distances[one]);
        (found[one], found[other]) = (found[other], found[one]);
    }
}
