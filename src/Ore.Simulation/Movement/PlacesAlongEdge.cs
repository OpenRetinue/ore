// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Places from which somebody reaches a box, such as a door.</summary>
public static class PlacesAlongEdge
{
    // In metres.
    private const float BetweenPlaces = 1;

    // How far the ground may lie beside a place that is closed, such as by the thing itself, and above or below it on a slope.
    private const float MostBeside = 0.5f;
    private const float MostHeight = 2;

    /// <summary>Those of some places that somebody can get to.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="who">Who goes there.</param>
    /// <param name="bottom">The middle of the underside of the box.</param>
    /// <param name="wanted">The places.</param>
    /// <param name="isInReach">Whether the box is in reach from a place, which may be a little beside the one that was wanted.</param>
    public static IReadOnlyList<NavigationPlace> Find(WorldView world, EntityId who, Vector3 bottom, IEnumerable<Vector3> wanted, Func<Vector3, bool> isInReach) =>
        Find(world, who, default, bottom, wanted, isInReach);

    /// <summary>Those of some places at a box that somebody can get to. It is faster for a wide box that closes the ground below itself, since its size is known.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="who">Who goes there.</param>
    /// <param name="box">The box.</param>
    /// <param name="bottom">The middle of its underside.</param>
    /// <param name="wanted">The places.</param>
    /// <param name="isInReach">Whether the box is in reach from a place, which may be a little beside the one that was wanted.</param>
    public static IReadOnlyList<NavigationPlace> Find(
        WorldView world, EntityId who, BoxShape box, Vector3 bottom, IEnumerable<Vector3> wanted, Func<Vector3, bool> isInReach)
    {
        ArgumentNullException.ThrowIfNull(world);
        // Around the closed middle of a box that is wider than any hole there is no ground at its edge to look for.
        float within = Math.Min(box.Size.X, box.Size.Z) / 2 > GroundRunner.WidestHole ? 0 : GroundRunner.WidestHole;
        // From the middle no place is found behind a wall. Under a wide thing there can be no ground, or that of another floor.
        NavigationPlace[] found = !world.TryFindFallGround(who, new(bottom), out GroundRunner.FallGround ground, within) ? []
            : [.. wanted.Select(place => world.Fall(ground, place)).Where(found => isInReach(found.Position)).Distinct()];
        if (ground.Start is not null && found.Length > 0)
        {
            return found;
        }
        NavigationPlace[] beside = [.. FindEach(world, who, wanted).Where(found => isInReach(found.Position)).Distinct()];
        return beside.Length > 0 ? beside : found;
    }

    private static IEnumerable<NavigationPlace> FindEach(WorldView world, EntityId who, IEnumerable<Vector3> wanted)
    {
        foreach (Vector3 place in wanted)
        {
            if (world.TryFindNearestReachable(who, new(place), MostHeight, out NavigationPlace found)
                && new Vector2(found.Position.X - place.X, found.Position.Z - place.Z).Length() <= MostBeside)
            {
                yield return found;
            }
        }
    }

    /// <summary>Places on all sides of a box.</summary>
    /// <param name="box">The box.</param>
    /// <param name="bottom">The middle of its underside.</param>
    /// <param name="away">How far from its edge they are, in metres.</param>
    public static IEnumerable<Vector3> Around(BoxShape box, Vector3 bottom, float away)
    {
        Vector3 half = box.Size / 2;
        foreach (float side in (float[])[-1, 1])
        {
            foreach (float along in Spread(box.Size.X))
            {
                yield return bottom + Vector3.Transform(new(along, 0, side * (half.Z + away)), box.Orientation);
            }
            foreach (float along in Spread(box.Size.Z))
            {
                yield return bottom + Vector3.Transform(new(side * (half.X + away), 0, along), box.Orientation);
            }
        }
    }

    private static IEnumerable<float> Spread(float length)
    {
        int count = Math.Max(1, (int)MathF.Ceiling(length / BetweenPlaces));
        return Enumerable.Range(0, count).Select(index => length * (((index + 0.5f) / count) - 0.5f));
    }
}
