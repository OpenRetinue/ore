// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Profiling;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Finds places where a body has ground and is free of others.</content>
internal sealed partial class GroundRunner
{
    private const float MetersBetweenRings = 0.25f;
    private const float MetersBetweenTries = 0.4f;
    private const int LeastTriesInARing = 16;

    // Where walls leave little ground, so that a search in a crowd stays below about a millisecond.
    private const int MostGroundQuestions = 400;

    // More than one, since a narrow gap can lie between two tries.
    private const int MostRingsOutOfReach = 2;

    // In metres.
    private const float LeastMissed = 1e-3f;
    internal const float WidestHole = 3;

    // Less than a wall is thick, so that the near side of one is found before the far side.
    private const float MetersBetweenFineRings = 0.05f;

    internal List<OccupiedPlace> Occupied { get; } = [];
    private readonly List<OccupiedPlace> _occupiedNearRing = [];
    private readonly HashSet<EntityId> _givenRoom = [];
    private readonly List<OccupiedPlace> _roomGiven = [];

    private readonly ClosedGround _closedGround = new();

    // What was found for a request while it was checked, which it needs again when it is carried out.
    private (IReadOnlyList<BodyPlacement> Asked, float Within, BodyPlacement[] Found)? _lastRoom;

    /// <summary>The nearest place for a body where it can stand and is in nobody's way.</summary>
    public bool TryFindRoom(EntityId body, in NavigationPlace wanted, float within, out NavigationPlace found)
    {
        _givenRoom.Clear();
        _roomGiven.Clear();
        _givenRoom.Add(body);
        return TryFindRoomBeside(body, wanted, within, out found, out _);
    }

    /// <summary>The same for a body that is not there yet.</summary>
    public bool TryFindRoom(CylinderShape shape, in NavigationPlace wanted, float within, out NavigationPlace found)
    {
        found = default;
        _givenRoom.Clear();
        _roomGiven.Clear();
        int agentType = -1;
        if (Navigator is not null && _schema.Movement is { } movement)
        {
            int type = movement.FindAgentType(shape);
            if (type < 0)
            {
                return false;
            }
            agentType = AgentTypes[type];
        }
        return TryFindRoomFor(shape, agentType, wanted, within, isInTheWay: true, out found);
    }

    /// <summary>The place nearest to a point that a body can walk to, whoever stands there. Without a navigator it is the point.</summary>
    public bool TryFindNearestReachable(EntityId body, in NavigationPlace wanted, float within, out NavigationPlace found)
    {
        found = wanted;
        return Navigator is null
            || (TryFindAgentType(body, out int agentType)
                && Navigator.TryFindNearestReachable(agentType, _runner.View.GetPlaceOnGround(body), wanted, within, out found));
    }

    /// <summary>Whether there is ground at a place, closed or not, whoever stands there. Without a navigator there always is.</summary>
    public bool TryLocate(EntityId body, in NavigationPlace place, out NavigationPlace ground)
    {
        ground = place;
        return Navigator is null || (TryFindAgentType(body, out int agentType) && Navigator.TryLocate(agentType, place, out ground));
    }

    /// <summary>Whether a way leads a body to within a range of a place, whoever stands there. Without a navigator one always does.</summary>
    public bool CanWalkTo(EntityId body, in NavigationPlace place, float within) =>
        Navigator is null
        || (TryFindAgentType(body, out int agentType) && Navigator.CanReach(agentType, _runner.View.GetPlaceOnGround(body), place, within));

    /// <summary>Whether a body can walk straight to the nearest point of a leg of a path, and from there on to its end. Dear ground on the way to the leg counts as a wall, as for
    /// <see cref="Walk"/>. Without a navigator it always can.</summary>
    public bool CanJoinLeg(EntityId body, Vector3 begin, in NavigationPlace end)
    {
        if (Navigator is null)
        {
            return true;
        }
        if (!TryFindAgentType(body, out int agentType))
        {
            return false;
        }
        NavigationPlace place = _runner.View.GetPlaceOnGround(body);
        Vector2 leg = Level(end.Position - begin);
        float share = leg == Vector2.Zero ? 0 : Math.Clamp(Vector2.Dot(Level(place.Position - begin), leg) / leg.LengthSquared(), 0, 1);
        Vector3 point = Vector3.Lerp(begin, end.Position, share);
        // The leg can lie above or below its ground, so the height is that of the ground where they get to. From another floor no way leads on to the end.
        NavigationPlace reached = Navigator.MoveAlong(agentType, place, point);
        return LengthAlongGround(reached.Position - point) <= LeastMissed
            && Navigator.IsClear(agentType, [reached, end])
            && Navigator.IsClear(agentType, [place, reached], out float cost)
            && cost - Vector3.Distance(place.Position, reached.Position) <= _schema.Movement!.Settings.SpareCostMeters;

        static Vector2 Level(Vector3 way) => new(way.X, way.Z);
    }

    /// <summary>Searches the way of a body to a place, with the corners where it turns and none for hills and hollows.</summary>
    public bool TryFindLevelPath(EntityId body, in NavigationPlace place, List<NavigationPlace> corners)
    {
        corners.Clear();
        return Navigator is not null
            && TryFindAgentType(body, out int agentType)
            && Navigator.FindPath(new PathRequest { AgentType = agentType, Start = _runner.View.GetPlaceOnGround(body), Goals = new(in place) }, corners).Status == PathStatus.Found;
    }

    /// <summary>Finds room for several bodies, for one after the other, or says who has none.</summary>
    public Refusal? FindRoom(IReadOnlyList<BodyPlacement> placements, float within, out IReadOnlyList<BodyPlacement> found)
    {
        if (_lastRoom is { } last && ReferenceEquals(last.Asked, placements) && last.Within == within)
        {
            found = last.Found;
            return null;
        }
        _givenRoom.Clear();
        _roomGiven.Clear();
        foreach (BodyPlacement placement in placements)
        {
            _givenRoom.Add(placement.Body);
        }
        var places = new BodyPlacement[placements.Count];
        found = places;
        for (int index = 0; index < places.Length; index++)
        {
            BodyPlacement placement = placements[index];
            if (!TryFindRoomBeside(placement.Body, placement.Place, within, out NavigationPlace place, out OccupiedPlace taken))
            {
                return NoRoomFor(placement.Body, within);
            }
            places[index] = placement with { Place = place };
            if (taken.Radius > 0)
            {
                _roomGiven.Add(taken);
            }
        }
        _lastRoom = (placements, within, places);
        return null;
    }

    public void ForgetRoom() => _lastRoom = null;

    /// <summary>Finds room for somebody who returns, or says that there is none. Whoever has no body needs none, and whoever left
    /// on a fling or a jump goes on with that.</summary>
    public Refusal? FindRoomToReturn(EntityId entity, float within, out NavigationPlace? found)
    {
        found = null;
        if (!_runner.Store.TryGet(entity, _schema.Place, out NavigationPlace place) || _runner.TryFindFlight(entity, out _))
        {
            return null;
        }
        if (!TryFindRoom(entity, place, within, out NavigationPlace room))
        {
            return NoRoomFor(entity, within);
        }
        found = room.Position != place.Position ? room : null;
        return null;
    }

    /// <summary>Whether a body can stand at a place that the ground joins to another one in a straight line. Bodies in the way do not count.
    /// </summary>
    public bool TryStandNear(EntityId body, in NavigationPlace middle, ref NavigationPlace place)
    {
        if (Navigator is null)
        {
            return true;
        }
        // From where the middle is the walker may have no ground, such as close to a wall. Closed ground will do: the straight line leads out of it, and not through a wall.
        return TryFindAgentType(body, out int agentType)
            && (Navigator.TryLocate(agentType, middle, out _) ? TryGoStraight(agentType, middle, ref place) : TryStand(agentType, ref place));
    }

    /// <summary>Whether <see cref="TryStandNear"/> answers true for every place up to a distance. False also where that is not known.</summary>
    public bool IsOpenAround(EntityId body, in NavigationPlace middle, float distance) =>
        Navigator is null || (TryFindAgentType(body, out int agentType) && Navigator.IsOpen(agentType, middle, distance));

    /// <summary>Adds the directions around a middle in which <see cref="TryStandNear"/> answers false, if somebody has asked in this step.</summary>
    public bool TryAddClosedGround(EntityId body, in NavigationPlace middle, in PlaceAround around, List<(float From, float To)> closed)
    {
        if (Navigator is null || !TryFindAgentType(body, out int agentType))
        {
            return false;
        }
        _closedGround.Refresh(_runner.Tick, Navigator);
        return _closedGround.TryAddTo(closed, agentType, middle, around);
    }

    /// <summary>Keeps for the rest of the step what <see cref="TryAddClosedGround"/> did not know.</summary>
    public void KeepClosedGround(EntityId body, in NavigationPlace middle, in PlaceAround around, ReadOnlySpan<(float From, float To)> closed)
    {
        if (Navigator is not null && TryFindAgentType(body, out int agentType))
        {
            _closedGround.Keep(closed, agentType, middle, around);
        }
    }

    /// <summary>Finds open ground nearest to a point on which a body can stand, whoever is in the way there.</summary>
    public bool TryFindGround(EntityId body, in NavigationPlace wanted, float within, out NavigationPlace ground)
    {
        ground = wanted;
        return Navigator is null
            || (TryFindAgentType(body, out int agentType) && (Navigator.CanStand(agentType, wanted, 0) || Navigator.TryFindNearestGround(agentType, wanted, within, out ground)));
    }

    /// <summary>Whether a body can stand at a place and walk there.</summary>
    public bool CanGetTo(EntityId body, ref NavigationPlace place) =>
        Navigator is null
        || (TryFindAgentType(body, out int agentType)
            && TryStand(agentType, ref place)
            && Navigator.CanReach(agentType, _runner.Store.Get(body, _schema.Place), place, 0));

    public NavigationPlace MoveAlong(EntityId body, Vector3 target)
    {
        NavigationPlace place = _runner.View.GetPlace(body);
        return Navigator is null ? new NavigationPlace(target)
            : TryFindAgentType(body, out int agentType) ? Navigator.MoveAlong(agentType, place, target)
            : place;
    }

    /// <summary>Moves the place of a body along the ground, or answers false if there is no navigator or the body is not on its ground.</summary>
    public bool TryMoveAlong(EntityId body, Vector3 target, out NavigationPlace place)
    {
        place = default;
        if (Navigator is null || !_runner.Store.Has(body, _schema.Body) || !TryFindAgentType(body, out int agentType))
        {
            return false;
        }
        NavigationPlace before = _runner.Store.Get(body, _schema.Place);
        if (!Navigator.TryLocate(agentType, before, out _))
        {
            return false;
        }
        place = Navigator.MoveAlong(agentType, before, target);
        return true;
    }

    /// <summary>Finds the ground around a place that something falls from, for <see cref="Fall"/>.</summary>
    public bool TryFindFallGround(EntityId walker, in NavigationPlace from, float within, out FallGround ground)
    {
        ground = new(-1, null, from, from);
        if (Navigator is null)
        {
            return true;
        }
        int agentType = -1;
        NavigationPlace? start = null;
        if (_runner.Store.Exists(walker) && _runner.Store.Has(walker, _schema.Body) && _runner.Store.Has(walker, _schema.Place)
            && TryFindAgentType(walker, out agentType))
        {
            start = _runner.View.GetPlaceOnGround(walker);
        }
        else if (_schema.Movement?.FindSmallestAgentType(0, 0) is >= 0 and int smallest)
        {
            agentType = AgentTypes[smallest];
        }
        if (agentType < 0)
        {
            return false;
        }
        if (start is null || !TryFindOpenGround(agentType, start, from, within, out NavigationPlace open))
        {
            start = null;
            if (!TryFindOpenGround(agentType, null, from, within, out open))
            {
                return false;
            }
        }
        ground = new(agentType, start, from, open);
        return true;
    }

    /// <summary>The same for a body that is not there yet, or for something without one, which the smallest kind of walker stands for.</summary>
    public bool TryFindFallGround(CylinderShape? body, in NavigationPlace from, float within, out FallGround ground)
    {
        ground = new(-1, null, from, from);
        if (Navigator is null)
        {
            return true;
        }
        int type = _schema.Movement is not { } movement ? -1 : body is { } shape ? movement.FindAgentType(shape) : movement.FindSmallestAgentType(0, 0);
        if (type < 0 || !TryFindOpenGround(AgentTypes[type], null, from, within, out NavigationPlace open))
        {
            return false;
        }
        ground = new(AgentTypes[type], null, from, open);
        return true;
    }

    /// <summary>Where something comes to lie that falls towards a point.</summary>
    public NavigationPlace Fall(in FallGround ground, Vector3 target)
    {
        if (Navigator is null)
        {
            return new(target);
        }
        NavigationPlace found = Navigator.MoveAlong(ground.AgentType, ground.From, target);
        if (IsOpen(ground.AgentType, ground.Start, found))
        {
            return found;
        }
        if (Navigator.TryLocate(ground.AgentType, ground.From, out _))
        {
            // Going on from the open ground could lead around the corner of a wall.
            return ground.Open;
        }
        found = Navigator.MoveAlong(ground.AgentType, ground.Open, target);
        // At the edge of closed ground a way can lead back into it.
        return IsOpen(ground.AgentType, ground.Start, found) ? found : ground.Open;
    }

    private bool IsOpen(int agentType, in NavigationPlace? start, in NavigationPlace place) =>
        Navigator!.CanStand(agentType, place, 0) && (start is not { } from || Navigator.CanReach(agentType, from, place, 0));

    // The nearest place where a walker can stand, and can get to from its start if it has one. From closed ground it goes straight, so
    // that no wall is between. Where ground is missing, what is nearest is on this side of a wall.
    private bool TryFindOpenGround(
        int agentType, in NavigationPlace? start, in NavigationPlace wanted, float within, out NavigationPlace found)
    {
        NavigationPlace middle = _runner.Platforms.OnGroundAt(wanted);
        bool hasGround = Navigator!.TryLocate(agentType, middle, out found);
        if (hasGround && IsOpen(agentType, start, found))
        {
            return true;
        }
        int rings = (int)MathF.Ceiling(within / MetersBetweenRings);
        for (int ring = 1; ring <= rings; ring++)
        {
            float distance = Math.Min(ring * MetersBetweenRings, within);
            if (!TryFindOpenGroundInRing(agentType, start, middle, hasGround, distance, out found))
            {
                continue;
            }
            for (float nearer = (ring - 1) * MetersBetweenRings; nearer < distance; nearer += MetersBetweenFineRings)
            {
                if (TryFindOpenGroundInRing(agentType, start, middle, hasGround, nearer, out NavigationPlace place))
                {
                    found = place;
                    break;
                }
            }
            return true;
        }
        return false;
    }

    private bool TryFindOpenGroundInRing(
        int agentType, in NavigationPlace? start, in NavigationPlace middle, bool hasGround, float distance, out NavigationPlace found)
    {
        int tries = CountTries(distance);
        for (int index = 0; index < tries; index++)
        {
            NavigationPlace place = PlaceInRing(middle, distance, index, tries);
            if (hasGround)
            {
                found = Navigator!.MoveAlong(agentType, middle, place.Position);
            }
            else if (!Navigator!.TryLocate(agentType, place, out found))
            {
                continue;
            }
            if (IsOpen(agentType, start, found))
            {
                return true;
            }
        }
        found = default;
        return false;
    }

    private static int CountTries(float distance) =>
        Math.Max(LeastTriesInARing, (int)MathF.Ceiling(MathF.Tau * distance / MetersBetweenTries));

    private static NavigationPlace PlaceInRing(in NavigationPlace middle, float distance, int index, int tries)
    {
        (float sin, float cos) = MathF.SinCos(index * MathF.Tau / tries);
        return middle with { Position = middle.Position + (new Vector3(sin, 0, cos) * distance) };
    }

    internal bool TryFindAgentType(EntityId body, out int agentType)
    {
        int type = _schema.Movement is { } movement ? movement.FindAgentType(_runner.View, body, _runner.Store.Get(body, _schema.Body)) : -1;
        agentType = type < 0 ? -1 : AgentTypes[type];
        return type >= 0;
    }

    public bool CanStand(CylinderShape shape, NavigationPlace place) =>
        Navigator is null || (_schema.Movement?.FindAgentType(shape) is >= 0 and int type && TryStand(AgentTypes[type], ref place));

    public bool CanStand(EntityId body, NavigationPlace place) => Navigator is null || (TryFindAgentType(body, out int agentType) && TryStand(agentType, ref place));

    private bool TryStand(int agentType, ref NavigationPlace place)
    {
        if (!Navigator!.TryLocate(agentType, place, out NavigationPlace ground)
            || !Navigator.CanStand(agentType, ground, 0)
            || LengthAlongGround(ground.Position - place.Position) > LeastMissed)
        {
            return false;
        }
        place = ground;
        return true;
    }

    private static Refusal NoRoomFor(EntityId body, float within) => Refusal.With("{About} finds no room within {Number} m", new("ore:no-room"), about: body, number: within);

    private bool TryFindRoomBeside(
        EntityId body, in NavigationPlace wanted, float within, out NavigationPlace found, out OccupiedPlace taken)
    {
        found = default;
        taken = default;
        CylinderShape shape = _runner.Store.Get(body, _schema.Body);
        int agentType = -1;
        if (Navigator is not null && _schema.Movement is { } movement)
        {
            int type = movement.FindAgentType(_runner.View, body, shape);
            if (type < 0)
            {
                return false;
            }
            agentType = AgentTypes[type];
        }
        bool isInTheWay = _runner.ConditionOf(body) == LifeCondition.Up && BlockingOnTheGround(body) != BodyBlocking.NotInTheWay;
        bool isGroundKnown = Navigator is not null && GroundOfNavigator == _navigatorSeen;
        _closed.SetOwnGround(body, closed: false);
        bool hasFound;
        try
        {
            hasFound = TryFindRoomFor(shape, agentType, wanted, within, isInTheWay, out found);
        }
        finally
        {
            _closed.SetOwnGround(body, closed: true);
            // The ground is as it was, so no walk has to look at its path again.
            if (isGroundKnown)
            {
                _navigatorSeen = GroundOfNavigator;
            }
        }
        if (!hasFound)
        {
            return false;
        }
        taken = isInTheWay ? new(found.Position, shape.Radius, shape.Height) : default;
        return true;
    }

    private bool TryFindRoomFor(CylinderShape shape, int agentType, in NavigationPlace wanted, float within, bool isInTheWay, out NavigationPlace found)
    {
        found = default;
        Occupied.Clear();
        if (isInTheWay)
        {
            Occupied.AddRange(_roomGiven);
            CollectOccupied(wanted.Position, within, shape);
        }
        if (SearchRoom(shape, agentType, wanted, within) is not { } place)
        {
            return false;
        }
        found = place;
        return true;
    }

    // On a slope the farthest places are as much higher or lower as they are away.
    private void CollectOccupied(Vector3 point, float within, CylinderShape shape)
    {
        Vector3 reach = new(within + shape.Radius, within, within + shape.Radius);
        foreach (BroadPhaseHit hit in Bodies.SweepBox(
            new(point - reach, point + reach + new Vector3(0, shape.Height, 0)), Vector3.Zero, 1u << BodyLayer, BroadPhaseOrder.None).Timed(Queries.CollectOccupied))
        {
            EntityId other = new(hit.Key);
            if (!_givenRoom.Contains(other) && BlockingOf(other) != BodyBlocking.NotInTheWay)
            {
                Occupy(other, _runner.Store.Get(other, _schema.Place));
            }
        }
        foreach ((EntityId jumper, EntityId flight) in _runner.Flights.Uses)
        {
            if (!_givenRoom.Contains(jumper)
                && _runner.Exists(flight)
                && !_runner.IsAway(jumper)
                && _runner.ConditionOf(jumper) == LifeCondition.Up
                && _runner.FindLandingOf(flight) is { } landing
                && BlockingOnTheGround(jumper) != BodyBlocking.NotInTheWay)
            {
                Occupy(jumper, landing);
            }
        }
    }

    private void Occupy(EntityId body, in NavigationPlace place)
    {
        CylinderShape shape = _runner.Store.Get(body, _schema.Body);
        Occupied.Add(new(place.Position, shape.Radius, shape.Height));
    }

    // Goes outward in rings, always in the same order.
    internal NavigationPlace? SearchRoom(CylinderShape shape, int agentType, in NavigationPlace wanted, float within)
    {
        // Each other place has to be in a straight line on the ground from here, so that no wall is between.
        NavigationPlace origin = _runner.Platforms.OnGroundAt(wanted);
        NavigationPlace middle = origin;
        bool isBeside = agentType >= 0 && !Navigator!.CanStand(agentType, middle, 0);
        if (isBeside)
        {
            if (!Navigator!.TryLocate(agentType, middle, out _) && Navigator.TryFindNearestGround(agentType, middle, within, out origin))
            {
                // Such as beside a crate on whose top it was wanted. The rings go around the point at the height of the ground.
                middle = middle with { Position = wanted.Position with { Y = origin.Position.Y } };
            }
            else if (!TryFindOpenGround(agentType, null, middle, within, out origin))
            {
                return null;
            }
        }
        int rings = (int)MathF.Ceiling(within / MetersBetweenRings);
        int questions = 0;
        int ringsOutOfReach = 0;
        // From closed ground the nearest open place lies on the very edge, where the first rings can miss it.
        bool hasReached = false;
        for (int ring = (int)(LengthAlongGround(origin.Position - middle.Position) / MetersBetweenRings); ring <= rings; ring++)
        {
            float distance = Math.Min(ring * MetersBetweenRings, within);
            int tries = ring == 0 ? 1 : CountTries(distance);
            bool isInReach = false;
            CollectNearRing(middle.Position, shape, distance);
            for (int index = 0; index < tries; index++)
            {
                NavigationPlace place = PlaceInRing(middle, distance, index, tries);
                bool isOccupied = IsOccupied(shape, place.Position);
                if (isOccupied && isInReach)
                {
                    continue;
                }
                if ((ring > 0 || isBeside) && agentType >= 0)
                {
                    if (++questions > MostGroundQuestions)
                    {
                        return null;
                    }
                    if (!TryGoStraight(agentType, origin, ref place))
                    {
                        continue;
                    }
                    // The ground there can be higher or lower than where the place was wanted.
                    isOccupied = IsOccupied(shape, place.Position);
                }
                isInReach = true;
                if (!isOccupied)
                {
                    return place;
                }
            }
            // Whatever is in reach farther out has something nearer before it that is so too.
            hasReached |= isInReach;
            ringsOutOfReach = isInReach || !hasReached ? 0 : ringsOutOfReach + 1;
            if (ringsOutOfReach == MostRingsOutOfReach)
            {
                return null;
            }
        }
        return null;
    }

    private bool TryGoStraight(int agentType, in NavigationPlace from, ref NavigationPlace place)
    {
        NavigationPlace reached = Navigator!.MoveAlong(agentType, from, place.Position);
        bool isThere = LengthAlongGround(reached.Position - place.Position) <= LeastMissed
            && Navigator.CanStand(agentType, reached, 0);
        place = reached;
        return isThere;
    }

    private void CollectNearRing(Vector3 middle, CylinderShape shape, float distance)
    {
        _occupiedNearRing.Clear();
        foreach (OccupiedPlace other in Occupied)
        {
            if (Math.Abs(LengthAlongGround(other.Position - middle) - distance) < shape.Radius + other.Radius)
            {
                _occupiedNearRing.Add(other);
            }
        }
    }

    private bool IsOccupied(CylinderShape shape, Vector3 position)
    {
        foreach (OccupiedPlace other in _occupiedNearRing)
        {
            Vector3 way = other.Position - position;
            float reach = shape.Radius + other.Radius - LeastMissed;
            if ((way.X * way.X) + (way.Z * way.Z) < reach * reach && way.Y < shape.Height && -way.Y < other.Height)
            {
                return true;
            }
        }
        return false;
    }

    /// <param name="AgentType">For whom it is open.</param>
    /// <param name="Start">From where a walker has to get to it, if from anywhere.</param>
    /// <param name="From">Where things fall from.</param>
    /// <param name="Open">The nearest open ground, which is the same place if that is open.</param>
    public readonly record struct FallGround(int AgentType, NavigationPlace? Start, NavigationPlace From, NavigationPlace Open);

    internal readonly record struct OccupiedPlace(Vector3 Position, float Radius, float Height);
}
