// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Formations;

internal static class PlaceSharing
{
    /// <summary>The number of the place for each member, or the count of the places for whoever gets none.</summary>
    public static int[] Share(ReadOnlySpan<Vector3> members, ReadOnlySpan<Vector3> places)
    {
        int[] numbers = new int[members.Length];
        Share(members, places, numbers);
        return numbers;
    }

    /// <summary>As the other, with the numbers written to <paramref name="numbers"/>, which has room for each member.</summary>
    public static void Share(ReadOnlySpan<Vector3> members, ReadOnlySpan<Vector3> places, Span<int> numbers)
    {
        int count = Math.Min(members.Length, places.Length);
        if (members.Length <= places.Length && count <= PlaceAssignment.MaxMembers)
        {
            PlaceAssignment.Assign(members, places[..count], numbers);
            return;
        }
        List<(float Distance, int Member, int Place)> pairs = [];
        for (int member = 0; member < members.Length; member++)
        {
            numbers[member] = places.Length;
            for (int place = 0; place < count; place++)
            {
                pairs.Add((Vector3.DistanceSquared(members[member], places[place]), member, place));
            }
        }
        pairs.Sort();
        HashSet<int> taken = [];
        foreach ((_, int member, int place) in pairs)
        {
            if (numbers[member] == places.Length && taken.Add(place))
            {
                numbers[member] = place;
            }
        }
    }
}
