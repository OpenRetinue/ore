// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Formations;

/// <summary>Finds places for several who are sent to the same point.</summary>
public static class FormationPlaces
{
    // In metres, between two who stand side by side.
    private const float SpareRoom = 0.1f;
    private const int MostRings = 8;

    // Whoever stands so near to a place is on it, in metres.
    private const float OnPlace = 0.3f;

    /// <summary>Finds a place for each of some bodies: at the goal, in the formation around it, and where that has no room or no ground, as
    /// close to the goal as there is. They share them as in a <see cref="Formation"/>. Whoever stands there now does not count.</summary>
    /// <param name="world">The world.</param>
    /// <param name="goal">Where they are sent.</param>
    /// <param name="facing">Where they look there, as for <see cref="WorldView.GetFacing"/>.</param>
    /// <param name="formation">The places around the goal, or none.</param>
    /// <param name="bodies">Who is sent.</param>
    /// <param name="found">Gets the places in place of what it has, in the order of the bodies.</param>
    /// <returns>Whether there is room for all. Without it the list stays empty.</returns>
    public static bool TryFind(
        WorldView world,
        NavigationPlace goal,
        float facing,
        IReadOnlyList<FormationPlace> formation,
        IReadOnlyList<EntityId> bodies,
        List<NavigationPlace> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(formation);
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        (EntityId largest, float radius) = FindLargest(world, bodies);
        float apart = (2 * radius) + SpareRoom;
        List<NavigationPlace> places = [];
        foreach (Vector3 position in ListPositions(goal.Position, facing, formation, apart))
        {
            if (places.Count == bodies.Count)
            {
                break;
            }
            NavigationPlace place = goal with { Position = position };
            if (world.TryStandNear(largest, goal, ref place)
                && places.TrueForAll(other => Vector3.Distance(other.Position, place.Position) >= apart - 1e-3f))
            {
                places.Add(place);
            }
        }
        if (places.Count < bodies.Count)
        {
            return false;
        }
        int[] numbers = PlaceSharing.Share(
            [.. bodies.Select(who => world.GetPlace(who).Position)], [.. places.Select(static place => place.Position)]);
        found.AddRange(numbers.Select(number => places[number]));
        return true;
    }

    /// <summary>Finds places for those who follow somebody, in the formation of their group as in <see cref="TryFind"/>, for somebody who is not there yet.</summary>
    /// <param name="world">The world.</param>
    /// <param name="leader">Whom they follow.</param>
    /// <param name="at">Where that one will stand.</param>
    /// <param name="toward">What that one will look at.</param>
    /// <param name="followers">Who follows. If there is not room for all, the first of them have a place.</param>
    /// <returns>Who gets which place. Whoever finds no room is not in it.</returns>
    /// <exception cref="InvalidOperationException">One of them has no place.</exception>
    public static IReadOnlyList<(EntityId Who, NavigationPlace Place)> FindBehind(
        WorldView world, EntityId leader, NavigationPlace at, Vector3 toward, IReadOnlyList<EntityId> followers)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(followers);
        IReadOnlyList<FormationPlace> formation =
            world.TryGetGroup(leader, out EntityId group) && world.FindParameters<Formation>(group, alsoIdle: false) is { } own ? own.Places : [];
        Vector3 way = toward - at.Position;
        List<EntityId> bodies = [leader, .. followers];
        List<NavigationPlace> found = [];
        while (bodies.Count > 1 && !TryFind(world, at, MathF.Atan2(way.X, way.Z), formation, bodies, found))
        {
            bodies.RemoveAt(bodies.Count - 1);
        }
        if (bodies.Count == 1)
        {
            return [];
        }
        // The leader comes to stand in the middle, whoever would have the shortest way there.
        int middle = found.IndexOf(found.MinBy(place => Vector3.Distance(place.Position, at.Position)));
        (found[0], found[middle]) = (found[middle], found[0]);
        return [.. bodies.Zip(found).Skip(1)];
    }

    /// <summary>Gives a place to those for whom neither the formation nor the way of the leader has room. Whoever stands near the leader with room to all others stays there. The
    /// others get the places closest to the leader that are free, or stay where they are if there is none.</summary>
    /// <param name="world">The world.</param>
    /// <param name="middle">Where the leader is or will stand.</param>
    /// <param name="facing">How the formation is turned.</param>
    /// <param name="near">How far from the leader is near.</param>
    /// <param name="followers">All followers.</param>
    /// <param name="laid">Their places, in the same order. Those without anybody are filled in.</param>
    internal static void LayBeside(WorldView world, in NavigationPlace middle, float facing, float near, List<EntityId> followers, Span<Follower> laid)
    {
        float radius = 0;
        EntityId largest = default;
        for (int index = 0; index < laid.Length; index++)
        {
            if (laid[index].Who != default)
            {
                continue;
            }
            world.TryGetBody(followers[index], out CylinderShape body);
            if (largest == default || body.Radius > radius)
            {
                (radius, largest) = (body.Radius, followers[index]);
            }
        }
        float apart = (2 * radius) + SpareRoom;
        // First of all, or somebody from afar would get the spot of whoever stands there.
        for (int index = 0; index < laid.Length; index++)
        {
            NavigationPlace own = world.GetPlaceOnGround(followers[index]);
            NavigationPlace found = own;
            if (laid[index].Who == default
                && GroundRunner.LengthAlongGround(own.Position - middle.Position) <= near
                && IsFree(own.Position, middle.Position, apart, laid)
                && world.TryStandNear(followers[index], middle, ref found))
            {
                laid[index] = laid[index] with { Who = new WeakId(followers[index]), Place = new(own) };
            }
        }
        int next = NextWithoutPlace(laid, 0);
        for (int ring = 1; next < laid.Length && (ring == 1 || ring * apart <= near); ring++)
        {
            for (int index = 0; next < laid.Length && index < CountOnRing(ring); index++)
            {
                NavigationPlace place = middle with { Position = PositionOnRing(middle.Position, facing, apart, ring, index) };
                // The ground can move the place.
                if (IsFree(place.Position, middle.Position, apart, laid)
                    && world.TryStandNear(largest, middle, ref place)
                    && IsFree(place.Position, middle.Position, apart, laid))
                {
                    laid[next] = laid[next] with { Who = new WeakId(followers[next]), Place = new(place) };
                    next = NextWithoutPlace(laid, next + 1);
                }
            }
        }
        for (; next < laid.Length; next = NextWithoutPlace(laid, next + 1))
        {
            laid[next] = laid[next] with { Who = new WeakId(followers[next]), Place = new(world.GetPlaceOnGround(followers[next])) };
        }
    }

    private static int NextWithoutPlace(ReadOnlySpan<Follower> laid, int from)
    {
        while (from < laid.Length && laid[from].Who != default)
        {
            from++;
        }
        return from;
    }

    /// <summary>Finds a place inside a volume for each of some bodies, such as on the deck of a platform. The places that are given are shared out first, as in
    /// <see cref="FindAt"/>. The others stand around the middle. Those of them who are nearest go farthest from the side where the first of the bodies comes from, or they would stand in the way
    /// of the rest. If all are inside already, each keeps their place.</summary>
    /// <param name="world">The world.</param>
    /// <param name="volume">The volume. Its underside is a little below the ground in it.</param>
    /// <param name="bodies">Who is sent. If there is not room for all, the first of them has a place.</param>
    /// <param name="given">Places inside in which they stand if they can, or none.</param>
    /// <returns>Who gets which place. Whoever has no way there or finds no room is not in it.</returns>
    /// <exception cref="InvalidOperationException">It is not a volume, or one of them has no place.</exception>
    public static IReadOnlyList<(EntityId Who, NavigationPlace Place)> FindInside(
        WorldView world, EntityId volume, IReadOnlyList<EntityId> bodies, IReadOnlyList<Vector3>? given = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(bodies);
        if (bodies.Count == 0)
        {
            return [];
        }
        Volume deck = world.GetVolume(volume);
        List<EntityId> party = [.. bodies];
        EntityId first = bodies[0];
        Vector3 from = (IsInside(world, first, deck) ? FindSomebodyOutside(world, deck, party) : null) ?? world.GetPlace(first).Position;
        Vector3 inward = (deck.Position - from) with { Y = 0 };
        List<NavigationPlace> places = FindPlaces(world, volume, deck, party, inward);
        if (places.Count == 0 && given is not { Count: > 0 })
        {
            return [];
        }
        party.RemoveAll(who => places.Count > 0 && places[0] is var place && !world.CanGetTo(who, ref place));
        if (party.TrueForAll(who => IsInside(world, who, deck)))
        {
            return [.. party.Select(who => (who, world.GetPlace(who)))];
        }
        List<(EntityId Who, NavigationPlace Place)> found = Share(world, given ?? [], party, deck);
        float width = 2 * FindLargest(world, party).Radius;
        places.RemoveAll(place => found.Exists(one => GroundRunner.LengthAlongGround(one.Place.Position - place.Position) < width));
        party.RemoveAll(who => found.Exists(one => one.Who == who));
        places = [.. places.Take(party.Count).OrderByDescending(place => Vector3.Dot(place.Position, inward))];
        party = [.. party.OrderBy(who => Vector3.Distance(world.GetPlace(who).Position, deck.Position))];
        if (places.Count > 0 && party.IndexOf(first) is var at && at >= places.Count)
        {
            (party[at], party[places.Count - 1]) = (party[places.Count - 1], party[at]);
        }
        return [.. found, .. party.Zip(places)];
    }

    /// <summary>Shares out places that are given, such as those in front of a gate. Whoever stands on one keeps it. Then each in turn gets the nearest that is free and to which they can
    /// get. A place is not free if somebody who is not among the bodies stands there or walks there.</summary>
    /// <param name="world">The world.</param>
    /// <param name="places">The places. The ground is looked for at each, near its height.</param>
    /// <param name="bodies">Who is sent, the first of them before the others.</param>
    /// <returns>Who gets which place. Whoever gets none is not in it.</returns>
    /// <exception cref="InvalidOperationException">One of them has no place.</exception>
    public static IReadOnlyList<(EntityId Who, NavigationPlace Place)> FindAt(WorldView world, IReadOnlyList<Vector3> places, IReadOnlyList<EntityId> bodies)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(bodies);
        return Share(world, places, bodies, deck: null);
    }

    // With a deck, only what is on it counts: somebody can stand beside it and near a place at its edge.
    private static List<(EntityId Who, NavigationPlace Place)> Share(WorldView world, IReadOnlyList<Vector3> places, IReadOnlyList<EntityId> bodies, Volume? deck)
    {
        List<Vector3> left = [.. places];
        List<(EntityId Who, NavigationPlace Place)> found = [];
        foreach (EntityId who in bodies)
        {
            NavigationPlace own = world.GetPlace(who);
            if (IsOnDeck(own) && left.FindIndex(place => GroundRunner.LengthAlongGround(place - own.Position) <= OnPlace && Math.Abs(place.Y - own.Position.Y) <= OnPlace) is >= 0 and int stands)
            {
                left.RemoveAt(stands);
                found.Add((who, own));
            }
        }
        List<(Vector3 Position, float Radius)> strangers = FindStrangers(world, bodies);
        foreach (EntityId who in bodies)
        {
            if (found.Exists(one => one.Who == who))
            {
                continue;
            }
            Vector3 from = world.GetPlace(who).Position;
            world.TryGetBody(who, out CylinderShape body);
            foreach (Vector3 position in left.OrderBy(place => Vector3.Distance(place, from)))
            {
                NavigationPlace place = new(position);
                if (world.CanGetTo(who, ref place)
                    && IsOnDeck(place)
                    && !strangers.Exists(one => GroundRunner.LengthAlongGround(one.Position - place.Position) < one.Radius + body.Radius && Math.Abs(one.Position.Y - place.Position.Y) < body.Height))
                {
                    left.Remove(position);
                    found.Add((who, place));
                    break;
                }
            }
        }
        return found;

        bool IsOnDeck(NavigationPlace place) => deck is not { } on || on.Shape.Contains(on.Position, place.Position);
    }

    // Where all others stand and where they walk to.
    private static List<(Vector3 Position, float Radius)> FindStrangers(WorldView world, IReadOnlyList<EntityId> bodies)
    {
        List<(Vector3 Position, float Radius)> strangers = [];
        List<EntityId> found = [];
        world.FindPlaced(found);
        foreach (EntityId who in found)
        {
            if (bodies.Contains(who) || !world.IsUp(who) || !world.TryGetBody(who, out CylinderShape body) || !world.TryGetPlace(who, out NavigationPlace place))
            {
                continue;
            }
            strangers.Add((place.Position, body.Radius));
            if (world.TryGetWalk(who, out CurrentWalk walk))
            {
                strangers.AddRange((walk.Goal is { } goal ? [goal] : ((Walk)world.GetParameters(walk.Walk)).Goals).Select(end => (end.Position, body.Radius)));
            }
        }
        return strangers;
    }

    private static bool IsInside(WorldView world, EntityId who, Volume deck) => deck.Shape.Contains(deck.Position, world.GetPlace(who).Position);

    private static Vector3? FindSomebodyOutside(WorldView world, Volume deck, List<EntityId> party)
    {
        foreach (EntityId who in party)
        {
            if (!IsInside(world, who, deck))
            {
                return world.GetPlace(who).Position;
            }
        }
        return null;
    }

    // Those nearest to the middle first, and of those that are equally near, to the centimetre, the farthest inward.
    private static List<NavigationPlace> FindPlaces(WorldView world, EntityId volume, Volume deck, List<EntityId> party, Vector3 inward)
    {
        (EntityId largest, float radius) = FindLargest(world, party);
        List<EntityId> inside = [];
        world.FindInside(volume, inside);
        inside.RemoveAll(who => party.Contains(who) || !world.IsUp(who));

        float apart = (2 * radius) + SpareRoom;
        Vector3 bottom = deck.Position - new Vector3(0, deck.Shape.Size.Y / 2, 0);
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, deck.Shape.Facing);
        (float Most, int Count) x = Spread(deck.Shape.Size.X);
        (float Most, int Count) z = Spread(deck.Shape.Size.Z);
        List<NavigationPlace> places = [];
        for (int column = 0; column < x.Count; column++)
        {
            for (int row = 0; row < z.Count; row++)
            {
                Vector3 offset = new((column * apart) - x.Most, 0, (row * apart) - z.Most);
                NavigationPlace place = new(bottom + Vector3.Transform(offset, turn));
                if ((deck.Shape.Kind == VolumeShapeKind.Box || offset.Length() <= (deck.Shape.Size.X / 2) - radius)
                    && world.TryStandNear(largest, new NavigationPlace(bottom), ref place)
                    && deck.Shape.Contains(deck.Position, place.Position)
                    && inside.TrueForAll(other => IsClearOf(world, other, place, radius)))
                {
                    places.Add(place);
                }
            }
        }
        return
        [
            .. places.OrderBy(place => MathF.Round(GroundRunner.LengthAlongGround(place.Position - bottom), 2)).ThenByDescending(place => Vector3.Dot(place.Position, inward)),
        ];

        (float Most, int Count) Spread(float size)
        {
            int count = Math.Max(0, (int)MathF.Floor(((size - (2 * radius)) / apart) + 1e-3f)) + 1;
            return ((count - 1) * apart / 2, count);
        }
    }

    private static (EntityId Who, float Radius) FindLargest(WorldView world, IReadOnlyList<EntityId> bodies)
    {
        (EntityId Who, float Radius) largest = default;
        foreach (EntityId who in bodies)
        {
            if (world.TryGetBody(who, out CylinderShape body) && body.Radius > largest.Radius)
            {
                largest = (who, body.Radius);
            }
        }
        return largest;
    }

    private static bool IsClearOf(WorldView world, EntityId other, NavigationPlace place, float radius) =>
        !world.TryGetBody(other, out CylinderShape body)
            || Vector3.Distance(world.GetPlace(other).Position, place.Position) >= radius + body.Radius;

    private static IEnumerable<Vector3> ListPositions(
        Vector3 goal, float facing, IReadOnlyList<FormationPlace> formation, float apart)
    {
        yield return goal;
        foreach (FormationPlace place in formation)
        {
            yield return place.GetPosition(goal, facing);
        }
        for (int ring = 1; ring <= MostRings; ring++)
        {
            // A little less than would touch, so that rounding does not cost a place.
            int count = CountOnRing(ring);
            for (int index = 0; index < count; index++)
            {
                yield return PositionOnRing(goal, facing, apart, ring, index);
            }
        }
    }

    private static int CountOnRing(int ring) => (int)(MathF.Tau * ring * 0.98f);

    // The first is behind.
    private static Vector3 PositionOnRing(Vector3 goal, float facing, float apart, int ring, int index)
    {
        float angle = facing + MathF.PI + (MathF.Tau * index / CountOnRing(ring));
        return goal + (new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)) * ring * apart);
    }

    private static bool IsFree(Vector3 position, Vector3 middle, float apart, ReadOnlySpan<Follower> others)
    {
        const float Rounding = 1e-3f;
        if (GroundRunner.LengthAlongGround(position - middle) < apart - Rounding)
        {
            return false;
        }
        foreach (Follower other in others)
        {
            if (other.Who != default && GroundRunner.LengthAlongGround(position - other.Place.Place.Position) < apart - Rounding)
            {
                return false;
            }
        }
        return true;
    }
}
