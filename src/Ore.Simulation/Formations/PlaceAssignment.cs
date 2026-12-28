// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Formations;

/// <summary>Decides which member goes to which place, so that together they walk the least.</summary>
public static class PlaceAssignment
{
    /// <summary>One more member doubles the time and the memory that <see cref="Assign"/> takes.</summary>
    public const int MaxMembers = 12;

    // In metres. Rounding alone must not make members swap places.
    private const float Tolerance = 1e-3f;

    /// <summary>
    /// Gives each member a place. Distances are straight lines. When two ways are equally short, to a millimetre for
    /// each member, the earlier member gets the earlier place.
    /// </summary>
    /// <param name="members">Where the members are, at most <see cref="MaxMembers"/>.</param>
    /// <param name="places">As many places as members.</param>
    /// <param name="placeOfMember">Gets the index of the place of each member.</param>
    /// <exception cref="ArgumentException">The counts differ, or a point is not finite.</exception>
    public static void Assign(ReadOnlySpan<Vector3> members, ReadOnlySpan<Vector3> places, Span<int> placeOfMember)
    {
        int count = members.Length;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxMembers, nameof(members));
        if (places.Length != count || placeOfMember.Length != count)
        {
            throw new ArgumentException(
                $"{count} members have {places.Length} places, and room for {placeOfMember.Length} results.");
        }

        // Dynamic programming over subsets. A set of taken places, one bit for each, belongs to as many members, the
        // first ones. The table has the least that the others walk to the places that are left.
        int all = (1 << count) - 1;
        Span<float> leastLeft = stackalloc float[1 << count];
        leastLeft[all] = 0;
        for (int taken = all - 1; taken >= 0; taken--)
        {
            Vector3 member = members[BitOperations.PopCount((uint)taken)];
            float least = float.PositiveInfinity;
            for (int free = all & ~taken; free != 0; free &= free - 1)
            {
                int place = BitOperations.TrailingZeroCount(free);
                least = Math.Min(least, Vector3.Distance(member, places[place]) + leastLeft[taken | (1 << place)]);
            }
            leastLeft[taken] = least;
        }
        if (!float.IsFinite(leastLeft[0]))
        {
            throw new ArgumentException("A member or a place is not at a finite point.");
        }

        int used = 0;
        for (int member = 0; member < count; member++)
        {
            int place = 0;
            while ((used & (1 << place)) != 0
                || Vector3.Distance(members[member], places[place]) + leastLeft[used | (1 << place)]
                    > leastLeft[used] + Tolerance)
            {
                place++;
            }
            placeOfMember[member] = place;
            used |= 1 << place;
        }
    }
}
