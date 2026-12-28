// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Navigation.DotRecast;

/// <summary>Whose ground a geometry is.</summary>
/// <param name="Names">The regions, in ordinal order. Where the ground of two meets, Recast takes the later kind, so all meshes of a world have to list them alike.</param>
/// <param name="OfTriangles">For each triangle its place in the names.</param>
/// <param name="OfPrepared">For each prepared obstacle the places of those that have it, which a mesh knows only where regions near it are apart.</param>
/// <param name="Apart">The places of each two that are never there at once.</param>
internal sealed record GroundRegions(string[] Names, int[] OfTriangles, IReadOnlyDictionary<ulong, int[]> OfPrepared, (int One, int Other)[] Apart)
{
    public bool AreApart(int one, int other) => Array.Exists(Apart, pair => pair == (one, other) || pair == (other, one));

    /// <summary>Whether two prepared obstacles are never there at once.</summary>
    public bool AreAllApart(ulong one, ulong other) => OfPrepared[one].All(region => OfPrepared[other].All(another => AreApart(region, another)));

    /// <summary>The largest sets of some regions that can be there at once, in the order of their regions. That is one with all of them where no two are apart.</summary>
    /// <param name="regions">In ascending order.</param>
    public int[][] FindSetsTogether(int[] regions)
    {
        List<int[]> found = [];
        Split(regions);
        found.RemoveAll(one => found.Exists(other => other.Length > one.Length && one.All(other.Contains)));
        found.Sort(static (one, other) => one.AsSpan().SequenceCompareTo(other));
        return [.. found];

        void Split(int[] left)
        {
            foreach ((int one, int other) in Apart)
            {
                if (left.Contains(one) && left.Contains(other))
                {
                    Split([.. left.Where(region => region != one)]);
                    Split([.. left.Where(region => region != other)]);
                    return;
                }
            }
            if (!found.Exists(left.SequenceEqual))
            {
                found.Add(left);
            }
        }
    }
}
