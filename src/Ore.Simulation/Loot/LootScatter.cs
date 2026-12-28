// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Loot;

/// <summary>Spreads what falls out of something evenly around it, so that nothing lies on something else.</summary>
public static class LootScatter
{
    // For things of which the size is not known, in metres.
    internal const float DefaultSpacing = 0.4f;

    // As in the head of a sunflower: each place is turned from the one before by the golden angle.
    private const float GoldenAngle = 2.3999632f;

    // Of the square of the spacing, for each place, with which neighbours are just over one spacing apart.
    private const float AreaPerPlace = 0.45f;

    // In metres.
    private const float LeastMissed = 0.01f;

    // In metres, how near something that lies there already counts as in the way, and how far around it is looked for.
    private const float LeastFromOthers = DefaultSpacing / 2;
    private const float OthersWithin = 3;

    /// <summary>Where one of several things lies from the middle. How many there are need not be known.</summary>
    /// <param name="index">Which one, from 0. Later ones lie further out.</param>
    /// <param name="clearRadius">How far from the middle nothing lies, in metres, such as the radius of a chest and of an item.</param>
    /// <param name="spacing">How far the things are apart at least, in metres.</param>
    /// <param name="turn">Turns all places, in radians. Draw it, or every chest scatters the same way.</param>
    public static Vector3 GetOffset(int index, float clearRadius, float spacing, float turn = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfNegative(clearRadius);
        ArgumentOutOfRangeException.ThrowIfNegative(spacing);
        float radius = MathF.Sqrt((clearRadius * clearRadius) + ((index + 0.5f) * AreaPerPlace * spacing * spacing));
        (float sin, float cos) = MathF.SinCos(turn + (index * GoldenAngle));
        return new Vector3(sin * radius, 0, cos * radius);
    }

    /// <summary>Finds where things come to lie that fall out of something, each as in <see cref="WorldView.TryMoveAlong"/>. Where a wall or a
    /// hole is in the way, the next place further out is taken. Only where the ground has not enough of them do things lie on others.
    /// </summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="walker">Who is to get there, as in <see cref="WorldView.TryMoveAlong"/>.</param>
    /// <param name="from">The middle.</param>
    /// <param name="count">How many things there are.</param>
    /// <param name="clearRadius">As in <see cref="GetOffset"/>.</param>
    /// <param name="spacing">As in <see cref="GetOffset"/>.</param>
    /// <param name="turn">As in <see cref="GetOffset"/>.</param>
    /// <returns>As many places as there are things. All are the middle if there is no ground near it.</returns>
    public static IReadOnlyList<NavigationPlace> FindPlaces(
        WorldView world, EntityId walker, NavigationPlace from, int count, float clearRadius, float spacing, float turn = 0)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (!world.TryFindFallGround(walker, from, out GroundRunner.FallGround ground))
        {
            return [.. Enumerable.Repeat(from, count)];
        }
        List<NavigationPlace> places = [];
        for (int index = 0; places.Count < count && index < MostTries(count); index++)
        {
            if (TryFall(world, ground, from.Position + GetOffset(index, clearRadius, spacing, turn), out NavigationPlace found))
            {
                places.Add(found);
            }
        }
        if (places.Count == 0 && count > 0)
        {
            places.Add(ground.Open);
        }
        for (int index = 0; places.Count < count; index++)
        {
            places.Add(places[index]);
        }
        return places;
    }

    /// <summary>Finds a place on the ground beside somebody or a volume such as a chest, or beside whoever has the bag that is asked about.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="who">Who, a volume or an item.</param>
    /// <param name="index">Which one of several, from 0.</param>
    /// <param name="place">The place.</param>
    /// <param name="by">Who is to get there, or the default for whoever it is beside.</param>
    /// <returns>Whether they stand or lie somewhere.</returns>
    public static bool TryFindBeside(WorldView world, EntityId who, int index, out NavigationPlace place, EntityId by = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (!TryFindMiddle(world, who, ref by, out place, out float radius))
        {
            return false;
        }
        place = FindPlaces(world, by, place, index + 1, radius, DefaultSpacing)[index];
        return true;
    }

    /// <summary>Finds the next place on the ground beside somebody or something at which nothing lies, as <see cref="TryFindBeside"/> does otherwise. Where the ground has none, it
    /// is one at which something lies. What was laid down in the same step before counts once it has landed.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="who">Who, a volume or an item.</param>
    /// <param name="place">The place.</param>
    /// <param name="by">Who is to get there, or the default for whoever it is beside.</param>
    /// <returns>Whether they stand or lie somewhere.</returns>
    public static bool TryFindFreeBeside(WorldView world, EntityId who, out NavigationPlace place, EntityId by = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!TryFindMiddle(world, who, ref by, out place, out float radius))
        {
            return false;
        }
        place = FindFree(world, by, place, 1, radius, turn: 0)[0];
        return true;
    }

    private static bool TryFindMiddle(WorldView world, EntityId who, ref EntityId by, out NavigationPlace middle, out float radius)
    {
        while (world.TryGetHolder(who, out EntityId holder))
        {
            who = holder;
        }
        radius = 0;
        if (world.IsVolume(who))
        {
            (middle, radius) = FindMiddle(world, who, by);
        }
        else if (world.TryGetPlaceOnGround(who, out middle) || world.TryGetGround(who, out middle))
        {
            by = by == default ? who : by;
            radius = world.TryGetBody(who, out CylinderShape body) ? body.Radius : 0;
        }
        else
        {
            return false;
        }
        return true;
    }

    /// <summary>Places around the owner of a rule for what falls out of it, beside what lies there already if there is room, and how each thing is
    /// turned there.</summary>
    /// <param name="rule">The rule, whose random numbers turn the places.</param>
    /// <param name="by">Who is to get there, or the default for nobody.</param>
    /// <param name="count">How many things there are.</param>
    internal static (NavigationPlace Place, float Facing)[] FindFreePlaces(RuleContext rule, EntityId by, int count)
    {
        WorldView world = rule.World;
        (NavigationPlace middle, float radius) = FindMiddle(world, rule.Owner, by);
        float turn = (float)rule.Random.NextDouble() * MathF.Tau;
        // The one number that turns the places turns the things too, against the way of the places, or all would point alike from the middle.
        return [.. FindFree(world, by, middle, count, radius, turn).Select((place, index) => (place, (3 * turn) - (index * GoldenAngle)))];
    }

    // As many places as are asked for, those first at which nothing lies.
    private static List<NavigationPlace> FindFree(WorldView world, EntityId by, NavigationPlace middle, int count, float radius, float turn)
    {
        List<EntityId> near = [];
        world.FindItemsNear(middle.Position, OthersWithin, near);
        List<Vector3> others = [.. near.Select(item => world.TryGetGround(item, out NavigationPlace place) ? place.Position : middle.Position)];
        List<NavigationPlace> places = [];
        if (world.TryFindFallGround(by, middle, out GroundRunner.FallGround ground))
        {
            for (int index = 0; places.Count < count && index < MostTries(count + others.Count); index++)
            {
                Vector3 target = middle.Position + GetOffset(index, radius, DefaultSpacing, turn);
                // Before the ground is asked, which takes long where a hundred things lie.
                if (!IsTaken(others, target) && TryFall(world, ground, target, out NavigationPlace found))
                {
                    places.Add(found);
                }
            }
        }
        return places.Count == count ? places
            : [.. FindPlaces(world, by, middle, count + others.Count, radius, DefaultSpacing, turn).OrderBy(place => IsTaken(others, place.Position)).Take(count)];
    }

    // Whatever lies on another floor counts too, so that nobody has to ask for the height of the ground.
    private static bool IsTaken(List<Vector3> others, Vector3 position)
    {
        foreach (Vector3 other in others)
        {
            if (Vector2.DistanceSquared(new(other.X, other.Z), new(position.X, position.Z)) < LeastFromOthers * LeastFromOthers)
            {
                return true;
            }
        }
        return false;
    }

    // In a corner behind a chest a quarter of them is free, and near its hole fewer.
    private static int MostTries(int count) => (6 * count) + 40;

    // Whether nothing is in the way there.
    private static bool TryFall(WorldView world, in GroundRunner.FallGround ground, Vector3 target, out NavigationPlace found)
    {
        found = world.Fall(ground, target);
        return Math.Abs(found.Position.X - target.X) < LeastMissed && Math.Abs(found.Position.Z - target.Z) < LeastMissed;
    }

    // The ground is looked for only so far above and below a place, and a volume can reach deep into it.
    private const float BetweenHeights = 1;

    private static (NavigationPlace Middle, float Radius) FindMiddle(WorldView world, EntityId thing, EntityId by)
    {
        if (!world.IsVolume(thing))
        {
            return (world.GetPlaceOnGround(thing), world.TryGetBody(thing, out CylinderShape body) ? body.Radius : 0);
        }
        Volume volume = world.GetVolume(thing);
        Vector3 size = volume.Shape.Size;
        NavigationPlace bottom = new(volume.Position - new Vector3(0, size.Y / 2, 0));
        NavigationPlace middle = bottom;
        for (float height = 0; height <= size.Y; height += BetweenHeights)
        {
            NavigationPlace place = new(bottom.Position + new Vector3(0, height, 0));
            if (world.TryFindFallGround(by, place, out _))
            {
                middle = place;
                break;
            }
        }
        return (middle, Math.Max(size.X, size.Z) / 2);
    }
}
