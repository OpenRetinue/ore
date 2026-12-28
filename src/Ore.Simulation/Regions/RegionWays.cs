// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Numerics;
using Ore.Content;
using Ore.Simulation.Things;

namespace Ore.Simulation.Regions;

/// <summary>Says what to walk to first for a place in another region, such as for a marker at the edge of a map: a link of the pieces, a stop of a platform or an exit.</summary>
/// <remarks>It takes the way through the fewest regions, and of several links to the next one the nearest in a straight line. It knows only what the content says, so it also leads to a door
/// that is locked or an exit that is switched off, and does not know which link is nearer on foot.</remarks>
/// <param name="map">The pieces and regions.</param>
/// <param name="levels">The things among which the exits are.</param>
/// <param name="arrivals">Where the exits lead.</param>
public sealed class RegionWays(RegionMap map, Levels levels, Arrivals arrivals)
{
    private readonly RegionMap _map = map ?? throw new ArgumentNullException(nameof(map));
    private readonly Lazy<AreaLink[][]> _links = new(() => FindLinks(map, levels, arrivals));

    // For each region that was asked for, how many others lie before it from each region, or -1 without a way.
    private readonly ConcurrentDictionary<int, int[]> _stepsTo = [];

    /// <summary>Finds the first point to walk to. In the region of the place it is the place itself.</summary>
    /// <param name="from">Where somebody stands. Where pieces of several regions lie above each other, the highest floor below counts.</param>
    /// <param name="to">The place.</param>
    /// <param name="at">The point.</param>
    /// <returns>Whether a way is known. There is none if either of the two is in no piece.</returns>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public bool TryFindFirst(Vector3 from, in NamedPlace to, out Vector3 at)
    {
        at = default;
        int start = RegionAt(from);
        int end = to.Region is { } region ? _map.FindRegion(region) : RegionAt(to.At);
        if (start < 0 || end < 0)
        {
            return false;
        }
        if (start == end)
        {
            at = to.At;
            return true;
        }
        int[] steps = _stepsTo.GetOrAdd(end, static (end, links) => CountSteps(links, end), _links.Value);
        float nearest = float.PositiveInfinity;
        foreach (AreaLink link in _links.Value[start])
        {
            float distance = Vector3.DistanceSquared(from, link.Point);
            if (steps[start] > 0 && steps[link.Neighbour] == steps[start] - 1 && distance < nearest)
            {
                (nearest, at) = (distance, link.Point);
            }
        }
        return steps[start] > 0;
    }

    private int RegionAt(Vector3 feet) => _map.FindPieceAt(feet) is >= 0 and int piece ? _map.RegionOf(piece) : -1;

    private static int[] CountSteps(AreaLink[][] links, int end)
    {
        int[] steps = new int[links.Length];
        Array.Fill(steps, -1);
        steps[end] = 0;
        bool goesOn = true;
        for (int step = 0; goesOn; step++)
        {
            goesOn = false;
            for (int area = 0; area < links.Length; area++)
            {
                if (steps[area] < 0 && links[area].Any(link => steps[link.Neighbour] == step))
                {
                    steps[area] = step + 1;
                    goesOn = true;
                }
            }
        }
        return steps;
    }

    private static AreaLink[][] FindLinks(RegionMap map, Levels levels, Arrivals arrivals)
    {
        List<AreaLink>[] links = [.. Enumerable.Range(0, map.Regions.Count)
            .Select(area => Enumerable.Range(0, map.Regions.GetLinkCount(area)).Select(index => map.Regions.GetLink(area, index)).ToList())];
        foreach (PlacedThing thing in levels.All)
        {
            foreach (RegionExit exit in levels.RulesOf(thing).OfType<RegionExit>())
            {
                // A level that is no region can have things in all of them.
                int own = thing.Piece is { } named ? map.RegionOf(map.FindPiece(named.Id))
                    : map.FindRegion(levels.LevelOf(thing)) is >= 0 and int level ? level
                    : map.FindPieceAt(thing.At) is >= 0 and int piece ? map.RegionOf(piece) : -1;
                int other = map.FindRegion(arrivals.RegionOf(exit.To.Definition));
                if (own >= 0 && other >= 0 && own != other)
                {
                    links[own].Add(new(other, thing.At));
                }
            }
        }
        return [.. links.Select(static of => of.ToArray())];
    }
}
