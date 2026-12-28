// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>
/// Leads one walker around those who keep their place, such as through the one gap in a ring of people. The ground
/// stays as it is for everybody else. An instance is for one thread at a time.
/// </summary>
/// <remarks>
/// The way is the shortest one along tangents and arcs of circles around the others. It goes through gaps that are at
/// least 10 cm wider than the walker.
/// </remarks>
public sealed class LocalPathPlanner(INavigator navigator)
{
    /// <summary>How many others count, the nearest first. The walker may be led through the rest.</summary>
    public const int MaxNeighbors = 32;

    // All lengths are in metres. How far ahead somebody in the way is noticed.
    private const float LookAhead = 4;

    // The way leads back to the path at least this far ahead, and at most twice as far.
    private const float Horizon = 9;

    private const float Margin = 0.03f;
    private const float Tolerance = 1e-3f;
    private const float MaxArcStep = MathF.PI / 9;

    // Keeps the time of a search in a dense crowd low.
    private const int MaxExpanded = 128;
    private const int RoomOfNodes = 4096;

    private const float CornerProbe = 0.05f;

    // The navigator lets a way cut a corner by a few centimetres.
    private const float LeastCrossing = 0.05f;

    // In metres, and as a share of a short range. Another end is this far inside the range, since the ground there can be higher or lower.
    private const float InsideRange = 0.1f;

    private const int MaxEdges = 64;

    /// <summary>How long after a search that found no way the next one starts, unless the walker is a metre away from there.</summary>
    public const float SecondsAfterFailure = 1;

    // A walker that is pressed into somebody would search in each step.
    private const float SecondsAfterSuccess = 0.25f;

    private const int MaxSearches = 5;

    // A walker can also go to and fro in so small a space that it is never far enough away for its searches to count.
    private const float SecondsToCount = 10;
    private const float LeastProgress = 1;

    private readonly INavigator _navigator = navigator ?? throw new ArgumentNullException(nameof(navigator));

    // The walker is the first, where its way ends the second, and then come the others. Corners of the path and of the
    // ground are circles without a radius.
    private readonly List<Circle> _circles = [];
    private readonly List<Node> _nodes = [];
    private readonly List<int> _expanded = [];
    private readonly PriorityQueue<int, float> _open = new();
    private readonly (Vector3 Position, float Radius, float Distance)[] _others = new (Vector3, float, float)[MaxNeighbors];

    // Whether each is on the floor of the walker. To find out costs as much as a dozen of them do otherwise, so it is asked only for those who
    // are in the way.
    private readonly bool?[] _isOnFloor = new bool?[MaxNeighbors];

    // Which of the others the circles after the first two are for.
    private readonly List<int> _otherOf = [];

    // The same circles again, for the test that is made most often.
    private readonly CirclesInTheWay _inTheWay = new(MaxNeighbors);
    private readonly GroundEdge[] _found = new GroundEdge[MaxEdges];
    private readonly Edge[] _edges = new Edge[MaxEdges];
    private LocalPathRequest _request;
    private int _otherCount;
    private int _endOfOthers;
    private int _edgeCount;
    private float _floorHeight;

    // Where the way may end if somebody stands at the end of the path. The first is the second circle.
    private readonly List<Vector2> _otherEnds = [];
    private bool _hasOtherEnds;
    private int _firstOtherEnd;
    private int _lastOtherEnd;

    // The way ends at least this near to here, which tells how long it is at least.
    private Vector2 _aim;
    private float _aimRadius;

    // What is known of the tangents between two circles, for both turns around each. Many nodes lie on one circle.
    private Tangent[] _tangents = [];

    // The search that last cleared each row of the tangents, so that a search clears only the rows it reads.
    private int[] _rowSearches = [];
    private int _search;

    /// <summary>
    /// Looks whether somebody stands on the next metres of the path, and for a way around them. Call it once in each
    /// step, before the walker follows its path, and again after <see cref="LocalPathStatus.OffPath"/>.
    /// </summary>
    /// <param name="request">Who asks.</param>
    /// <param name="corners">The path, with its start first.</param>
    /// <param name="neighbors">
    /// The others, without the walker. Only those with <see cref="AvoidanceAgent.KeepsPlace"/> count, and nobody on
    /// another floor. Give all of them within 8 m or more: a group has to be seen as a whole, or the walker is led
    /// through those that are missing.
    /// </param>
    /// <param name="progress">What is remembered, which is brought up to date.</param>
    /// <param name="way">
    /// Is cleared, and takes the corners of the new path if one was found, with the walker's place first. They lead to
    /// the end of the old path, or to another place within the range if somebody stands there.
    /// </param>
    public LocalPathStatus Update(
        in LocalPathRequest request,
        ReadOnlySpan<NavigationPlace> corners,
        ReadOnlySpan<AvoidanceAgent> neighbors,
        ref LocalPathProgress progress,
        List<NavigationPlace> way)
    {
        ArgumentOutOfRangeException.ThrowIfZero(corners.Length, nameof(corners));
        ArgumentOutOfRangeException.ThrowIfLessThan(request.NextCorner, 1, nameof(request));
        ArgumentNullException.ThrowIfNull(way);
        way.Clear();
        Vector3 position = request.Place.Position;
        progress = Advanced(progress, request);
        if (!IsBlocked(request, corners, neighbors))
        {
            return LocalPathStatus.Clear;
        }
        if (progress.SecondsToSearch > 0)
        {
            return LocalPathStatus.NoWay;
        }
        bool keepsEnd = progress is { IsOnWayAround: true, HasOtherEnd: true };
        if (progress.IsOnWayAround && !keepsEnd)
        {
            progress = progress with { IsOnWayAround = false };
            return LocalPathStatus.OffPath;
        }
        CollectOthers(request, neighbors);
        // A new path would lead to the first end again, and from there perhaps to another one than this.
        if (keepsEnd && (IsTaken(Flat(corners[^1].Position)) || !TryFind(request, corners, way)))
        {
            progress = progress with { IsOnWayAround = false, HasOtherEnd = false };
            return LocalPathStatus.OffPath;
        }
        progress = progress with { SearchedAt = position };
        if (!keepsEnd && !TryFind(request, corners, way))
        {
            progress = progress with { SecondsToSearch = SecondsAfterFailure };
            return LocalPathStatus.NoWay;
        }
        progress = progress with { IsOnWayAround = true, HasOtherEnd = keepsEnd || _hasOtherEnds, SecondsToSearch = SecondsAfterSuccess };
        progress = Count(progress, request.Goal, way);
        return progress.Searches > MaxSearches ? LocalPathStatus.Stalled : LocalPathStatus.Found;
    }

    /// <summary>Whether <see cref="Update"/> would search for a way around, which costs far more than the rest of it.</summary>
    /// <param name="request">Who asks.</param>
    /// <param name="corners">The path, with its start first.</param>
    /// <param name="neighbors">The others, as for <see cref="Update"/>.</param>
    /// <param name="progress">What is remembered, which is not changed.</param>
    public bool WouldSearch(
        in LocalPathRequest request,
        ReadOnlySpan<NavigationPlace> corners,
        ReadOnlySpan<AvoidanceAgent> neighbors,
        in LocalPathProgress progress)
    {
        ArgumentOutOfRangeException.ThrowIfZero(corners.Length, nameof(corners));
        ArgumentOutOfRangeException.ThrowIfLessThan(request.NextCorner, 1, nameof(request));
        LocalPathProgress next = Advanced(progress, request);
        return IsBlocked(request, corners, neighbors) && next.SecondsToSearch <= 0 && (!next.IsOnWayAround || next.HasOtherEnd);
    }

    private static LocalPathProgress Advanced(in LocalPathProgress progress, in LocalPathRequest request)
    {
        Vector3 position = request.Place.Position;
        return progress with
        {
            HasMoved = progress.HasMoved || Vector3.Distance(progress.CountedAt, position) >= LeastProgress,
            SecondsCounted = progress.SecondsCounted + request.StepSeconds,
            SecondsToSearch = Vector3.Distance(progress.SearchedAt, position) >= LeastProgress
                ? 0
                : Math.Max(0, progress.SecondsToSearch - request.StepSeconds),
        };
    }

    // A goal that moves may stay as far away as it was, so it starts the count anew. A walker that is jostled in its
    // place searches often and has not walked to and fro.
    private static LocalPathProgress Count(LocalPathProgress progress, Vector3 goal, List<NavigationPlace> way)
    {
        float length = 0;
        for (int corner = 1; corner < way.Count; corner++)
        {
            length += Vector2.Distance(Flat(way[corner - 1].Position), Flat(way[corner].Position));
        }
        Vector3 position = way[0].Position;
        if (progress.Searches == 0
            || Vector3.Distance(goal, progress.Goal) > 0.01f
            || length <= progress.LeastMetersLeft - LeastProgress)
        {
            return progress with
            {
                Searches = 1,
                LeastMetersLeft = length,
                CountedAt = position,
                HasMoved = false,
                SecondsCounted = 0,
                Goal = goal,
            };
        }
        return progress.HasMoved || progress.SecondsCounted >= SecondsToCount
            ? progress with { Searches = progress.Searches + 1, CountedAt = position, HasMoved = false, SecondsCounted = 0 }
            : progress;
    }

    private bool IsBlocked(
        in LocalPathRequest request, ReadOnlySpan<NavigationPlace> corners, ReadOnlySpan<AvoidanceAgent> neighbors)
    {
        Vector2 from = Flat(request.Place.Position);
        float left = LookAhead;
        for (int corner = request.NextCorner; corner < corners.Length && left > 0; corner++)
        {
            Vector2 to = Flat(corners[corner].Position);
            float length = Vector2.Distance(from, to);
            Vector2 end = length > left ? Vector2.Lerp(from, to, left / length) : to;
            foreach (ref readonly AvoidanceAgent other in neighbors)
            {
                // Who is behind the walker is not in the way, even if they touch.
                Vector2 center = Flat(other.Position);
                if (other.KeepsPlace
                    && Vector2.Dot(center - from, end - from) > 0
                    && DistanceToSegment(center, from, end) < request.Radius + other.Radius - (Margin / 3)
                    && IsOnSameFloor(request, other.Position))
                {
                    return true;
                }
            }
            left -= length;
            from = to;
        }
        return false;
    }

    // Uphill, somebody on the same ground can stand higher than somebody on a bridge, so the heights are compared at
    // the same point.
    private bool IsOnSameFloor(in LocalPathRequest request, Vector3 other)
    {
        NavigationPlace below = _navigator.MoveAlong(request.AgentType, request.Place, other);
        return Math.Abs(below.Position.Y - other.Y) < request.Height;
    }

    private bool IsOnFloor(int other) => _isOnFloor[other] ??= IsOnSameFloor(_request, _others[other].Position);

    // Those who are no others, such as a corner, are on the ground of the walker.
    private bool IsCircleOnFloor(int circle) => circle < 2 || circle >= _endOfOthers || IsOnFloor(_otherOf[circle - 2]);

    private void CollectOthers(in LocalPathRequest request, ReadOnlySpan<AvoidanceAgent> neighbors)
    {
        _request = request;
        _otherCount = 0;
        Vector2 start = Flat(request.Place.Position);
        foreach (ref readonly AvoidanceAgent other in neighbors)
        {
            Vector2 center = Flat(other.Position);
            float distance = Vector2.Distance(center, start);
            if (!other.KeepsPlace
                || (_otherCount == MaxNeighbors && distance >= _others[^1].Distance))
            {
                continue;
            }
            int at = _otherCount == MaxNeighbors ? MaxNeighbors - 1 : _otherCount++;
            for (; at > 0 && _others[at - 1].Distance > distance; at--)
            {
                _others[at] = _others[at - 1];
            }
            _others[at] = (other.Position, request.Radius + other.Radius + Margin, distance);
        }
        _isOnFloor.AsSpan().Clear();
    }

    private bool TryFind(
        in LocalPathRequest request,
        ReadOnlySpan<NavigationPlace> corners,
        List<NavigationPlace> way)
    {
        _circles.Clear();
        _nodes.Clear();
        _expanded.Clear();
        _open.Clear();
        // Room for a search among many from the first one on, since a list that doubles copies all nodes in one step. Each node is queued too.
        _nodes.EnsureCapacity(RoomOfNodes);
        _open.EnsureCapacity(RoomOfNodes);
        Vector2 start = Flat(request.Place.Position);
        (Vector2 _, int _, float lastTaken) = FindFree(corners, request.NextCorner, start, float.PositiveInfinity);
        (Vector2 target, int rest, float _) =
            FindFree(corners, request.NextCorner, start, Math.Max(Horizon, lastTaken));
        _hasOtherEnds = false;
        (_aim, _aimRadius) = (target, 0);
        if (rest < 0)
        {
            if (!TryFindOtherEnds(request, corners[^1].Position))
            {
                return false;
            }
            (target, rest) = (_otherEnds[0], corners.Length);
        }
        float height = request.Place.Position.Y;
        _circles.Add(new(start, 0, height));
        _circles.Add(new(target, 0, corners[Math.Min(rest, corners.Length - 1)].Position.Y));
        _otherOf.Clear();
        _inTheWay.Clear();
        for (int i = 0; i < _otherCount; i++)
        {
            (Vector3 position, float radius, float distance) = _others[i];
            // The walker may already touch somebody.
            float nearest = Math.Min(distance, Vector2.Distance(Flat(position), target)) - Tolerance;
            if (nearest > 0 && _isOnFloor[i] != false)
            {
                Circle circle = new(Flat(position), Math.Min(radius, nearest), position.Y);
                _circles.Add(circle);
                _inTheWay.Add(circle.Center, circle.Radius - Tolerance);
                _otherOf.Add(i);
            }
        }
        _endOfOthers = _circles.Count;
        for (int corner = request.NextCorner; corner < rest; corner++)
        {
            _circles.Add(new(Flat(corners[corner].Position), 0, corners[corner].Position.Y));
        }
        _firstOtherEnd = _circles.Count;
        for (int end = 1; _hasOtherEnds && end < _otherEnds.Count; end++)
        {
            _circles.Add(new(_otherEnds[end], 0, _circles[1].Height));
        }
        _lastOtherEnd = _circles.Count - 1;
        AddCornersOfGround(request);
        int tangents = 4 * _circles.Count * _circles.Count;
        if (_tangents.Length < tangents)
        {
            _tangents = new Tangent[2 * tangents];
            _rowSearches = new int[2 * 2 * _circles.Count];
            _search = 0;
        }
        else if (_rowSearches.Length < 2 * _circles.Count)
        {
            _rowSearches = new int[2 * 2 * _circles.Count];
            _search = 0;
        }
        _search++;

        _floorHeight = request.Height / 2;
        _nodes.Add(new(0, 1, 0, 0, -1, 0, start) { Place = request.Place });
        _open.Enqueue(0, 0);
        while (_expanded.Count < MaxExpanded && _open.TryDequeue(out int index, out _))
        {
            if (!IsCircleOnFloor(_nodes[index].Circle) || IsBeaten(_nodes[index]) || !IsOnGround(request.AgentType, index))
            {
                continue;
            }
            Node node = _nodes[index];
            bool isEnd = node.Circle == 1 || (node.Circle >= _firstOtherEnd && node.Circle <= _lastOtherEnd);
            if (isEnd && _hasOtherEnds && Vector3.Distance(node.Place.Position, request.RangeCenter) > request.Range)
            {
                continue;
            }
            float free = FreeArc(node.Circle, node.Turn, node.Angle);
            float clear = ClearArc(node, free);
            _nodes[index] = node with { Free = Math.Min(free, clear + MaxArcStep), Clear = clear };
            _expanded.Add(index);
            if (isEnd)
            {
                Write(request.AgentType, index, corners[rest..], way);
                return true;
            }
            Expand(index);
        }
        return false;
    }

    // The first place on the path that is free and at least this far along, or the last free one. Without one beyond
    // somebody on the path there is none, or the way would lead around everybody and back to the walker, and the next
    // corner is -1. Also gives how far along the last taken place is.
    private (Vector2 Place, int NextCorner, float LastTaken) FindFree(
        ReadOnlySpan<NavigationPlace> corners, int nextCorner, Vector2 from, float least)
    {
        const float Spacing = 0.1f;
        (Vector2 Place, int NextCorner) free = (from, nextCorner);
        float before = 0;
        float lastTaken = 0;
        bool isBeyond = false;
        for (int corner = nextCorner; corner < corners.Length && before <= 2 * Horizon; corner++)
        {
            Vector2 to = Flat(corners[corner].Position);
            float length = Vector2.Distance(from, to);
            int count = Math.Max(1, (int)MathF.Ceiling(Math.Min(length, 2 * Horizon) / Spacing));
            float spacing = length <= 2 * Horizon ? length / count : Spacing;
            for (int i = 1; i <= count; i++)
            {
                float along = before + (i * spacing);
                bool isCorner = i == count && length <= 2 * Horizon;
                Vector2 place = isCorner ? to : Vector2.Lerp(from, to, i * spacing / length);
                if (IsTaken(place))
                {
                    lastTaken = along;
                    continue;
                }
                free = (place, isCorner ? corner + 1 : corner);
                isBeyond = lastTaken > 0;
                if (along >= least)
                {
                    return (free.Place, free.NextCorner, lastTaken);
                }
            }
            before += length;
            from = to;
        }
        return (free.Place, lastTaken > 0 && !isBeyond ? -1 : free.NextCorner, lastTaken);
    }

    // Where the edge of the range meets the room that somebody takes. Between two such places the edge is either free or taken, so
    // without any that is free nobody gets into the range.
    private bool TryFindOtherEnds(in LocalPathRequest request, Vector3 end)
    {
        _otherEnds.Clear();
        Vector2 center = Flat(request.RangeCenter);
        float radius = Vector2.Distance(Flat(end), center);
        radius -= Math.Min(InsideRange, radius * InsideRange);
        if (!(radius > 0) || Vector3.Distance(end, request.RangeCenter) > request.Range + Tolerance || !IsTaken(Flat(end)))
        {
            return false;
        }
        for (int i = 0; i < _otherCount; i++)
        {
            Vector2 way = Flat(_others[i].Position) - center;
            float distance = way.Length();
            float taken = _others[i].Radius + (2 * Tolerance);
            if (distance == 0 || distance > radius + taken || distance < Math.Abs(radius - taken))
            {
                continue;
            }
            way /= distance;
            float along = ((radius * radius) - (taken * taken) + (distance * distance)) / (2 * distance);
            float aside = MathF.Sqrt(Math.Max(0, (radius * radius) - (along * along)));
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 place = center + (way * along) + (new Vector2(-way.Y, way.X) * (side * aside));
                if (!IsTaken(place))
                {
                    _otherEnds.Add(place);
                }
            }
        }
        _hasOtherEnds = _otherEnds.Count > 0;
        (_aim, _aimRadius) = (center, radius);
        return _hasOtherEnds;
    }

    private bool IsTaken(Vector2 place)
    {
        for (int i = 0; i < _otherCount; i++)
        {
            if (Vector2.Distance(Flat(_others[i].Position), place) < _others[i].Radius && IsOnFloor(i))
            {
                return true;
            }
        }
        return false;
    }

    // A way between somebody and a wall can turn at a corner of the ground where the path has none. The shortest way
    // turns only where the ground is cut in, and not along a wall or in an inner corner.
    private void AddCornersOfGround(in LocalPathRequest request)
    {
        _edgeCount = _navigator.FindEdges(request.AgentType, request.Place, Horizon, _found);
        ReadOnlySpan<GroundEdge> edges = _found.AsSpan(0, _edgeCount);
        for (int i = 0; i < edges.Length; i++)
        {
            (Vector3 start, Vector3 stop) = edges[i];
            _edges[i] = new(Flat(start), Flat(stop), start.Y, stop.Y);
            for (int end = 0; end < 2; end++)
            {
                Vector3 corner = end == 0 ? start : stop;
                Vector3 along = end == 0 ? stop : start;
                int other = FindNext(edges, i, corner, out Vector3 next);
                if (other >= 0 && other < i)
                {
                    // The other edge has already added this corner.
                    continue;
                }
                if (other < 0)
                {
                    AddCorner(new(Flat(corner), 0, corner.Y));
                    continue;
                }
                Vector2 first = Direction(corner, along);
                Vector2 second = Direction(corner, next);
                Vector2 beside = Flat(corner) + (Vector2.Normalize(first + second) * CornerProbe);
                if ((first + second).Length() >= 0.1f
                    && !_navigator.CanStand(request.AgentType, new(new(beside.X, corner.Y, beside.Y), request.Place.Region), 0))
                {
                    AddCorner(new(Flat(corner), 0, corner.Y)
                    {
                        FirstWall = Flat(along) - Flat(corner),
                        SecondWall = Flat(next) - Flat(corner),
                    });
                }
            }
        }
    }

    private static int FindNext(ReadOnlySpan<GroundEdge> edges, int edge, Vector3 corner, out Vector3 next)
    {
        for (int i = 0; i < edges.Length; i++)
        {
            bool isStart = Vector3.Distance(edges[i].Start, corner) < 0.01f;
            if (i != edge && (isStart || Vector3.Distance(edges[i].End, corner) < 0.01f))
            {
                next = isStart ? edges[i].End : edges[i].Start;
                return i;
            }
        }
        next = default;
        return -1;
    }

    private static Vector2 Direction(Vector3 from, Vector3 to)
    {
        Vector2 way = Flat(to) - Flat(from);
        return way == Vector2.Zero ? way : Vector2.Normalize(way);
    }

    private void AddCorner(Circle corner)
    {
        for (int i = 0; i < _circles.Count; i++)
        {
            if (Vector2.Distance(_circles[i].Center, corner.Center) < Math.Max(_circles[i].Radius, 0.01f) && IsCircleOnFloor(i))
            {
                if (i >= _endOfOthers)
                {
                    _circles[i] = corner;
                }
                return;
            }
        }
        _circles.Add(corner);
    }

    // Whether a way that leaves a corner of the ground in this direction starts in the wall.
    private static bool LeadsIntoWall(in Circle corner, Vector2 direction)
    {
        float turn = Math.Sign(Cross(corner.FirstWall, corner.SecondWall));
        return turn * Cross(direction, corner.SecondWall) > LeastCrossing
            && turn * Cross(corner.FirstWall, direction) > LeastCrossing;
    }

    private static float Cross(Vector2 first, Vector2 second) => (first.X * second.Y) - (first.Y * second.X);

    // How far the walker can go on around a circle until somebody else is in the way, as an angle.
    private float FreeArc(int circle, int turn, float angle)
    {
        Circle around = _circles[circle];
        float free = MathF.Tau;
        for (int i = 2; i < _endOfOthers && around.Radius > 0; i++)
        {
            Circle other = _circles[i];
            Vector2 between = other.Center - around.Center;
            float distance = between.Length();
            if (i == circle
                || distance >= around.Radius + other.Radius
                || distance + other.Radius <= around.Radius
                || !IsCircleOnFloor(i))
            {
                continue;
            }
            if (distance + around.Radius <= other.Radius)
            {
                return 0;
            }
            float cos = ((distance * distance) + (around.Radius * around.Radius) - (other.Radius * other.Radius))
                / (2 * distance * around.Radius);
            float half = MathF.Acos(Math.Clamp(cos, -1, 1));
            float middle = MathF.Atan2(between.Y, between.X);
            if (Math.Abs(MathF.IEEERemainder(angle - middle, MathF.Tau)) < half - Tolerance)
            {
                return 0;
            }
            free = Math.Min(free, PositiveAngle(((middle - angle) * turn) - half + Tolerance));
        }
        return free;
    }

    // How much of the free arc crosses no edge of the ground. It ends at most one step later.
    private float ClearArc(in Node node, float free)
    {
        Circle around = _circles[node.Circle];
        if (around.Radius == 0 || _edgeCount == 0)
        {
            return free;
        }
        Vector2 from = node.At;
        for (float arc = 0; arc < free; arc += MaxArcStep)
        {
            float angle = node.Angle + (node.Turn * Math.Min(arc + MaxArcStep, free));
            Vector2 to = around.Center + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * around.Radius);
            if (CrossesEdge(from, around.Height, to, around.Height))
            {
                return arc;
            }
            from = to;
        }
        return free;
    }

    // Whether a shorter way already came by here.
    private bool IsBeaten(in Node node)
    {
        foreach (int index in _expanded)
        {
            Node other = _nodes[index];
            if (other.Circle != node.Circle || other.Turn != node.Turn)
            {
                continue;
            }
            float radius = _circles[node.Circle].Radius;
            float arc = PositiveAngle((node.Angle - other.Angle) * node.Turn);
            if (radius == 0
                || (other.Length + (arc * radius) <= node.Length + Tolerance
                    && arc <= Math.Min(other.Free, other.Clear)))
            {
                return true;
            }
        }
        return false;
    }

    // Adds every tangent that leaves the circle where the walker can get to.
    private void Expand(int index)
    {
        Node node = _nodes[index];
        Circle around = _circles[node.Circle];
        for (int i = 1; i < _circles.Count; i++)
        {
            Circle next = _circles[i];
            Vector2 between = next.Center - around.Center;
            for (int turn = 1; i != node.Circle && turn >= (next.Radius == 0 ? 1 : -1); turn -= 2)
            {
                ref Tangent tangent = ref TangentBetween(node.Circle, node.Turn, i, turn);
                if (tangent == Tangent.Blocked)
                {
                    continue;
                }
                float across = (turn * next.Radius) - (node.Turn * around.Radius);
                float squared = between.LengthSquared() - (across * across);
                if (squared <= 1e-8f)
                {
                    continue;
                }
                float length = MathF.Sqrt(squared);
                Vector2 way = new Vector2(
                    (length * between.X) + (across * between.Y), (length * between.Y) - (across * between.X))
                    / between.LengthSquared();
                Vector2 side = new(-way.Y, way.X);
                Vector2 from = around.Center - (side * (node.Turn * around.Radius));
                Vector2 to = next.Center - (side * (turn * next.Radius));
                float sweep = around.Radius == 0
                    ? 0
                    : PositiveAngle((AngleOf(from - around.Center) - node.Angle) * node.Turn);
                if (sweep > MathF.Tau - (2 * Tolerance))
                {
                    sweep = 0;
                }
                if (sweep > node.Free)
                {
                    continue;
                }
                if (tangent == Tangent.Unknown)
                {
                    tangent = !LeadsIntoWall(around, way)
                        && !LeadsIntoWall(next, -way)
                        && IsFree(from, to)
                        && !CrossesEdge(from, around.Height, to, next.Height)
                        ? Tangent.Free
                        : Tangent.Blocked;

                    // It is the same line the other way. A corner has only one turn.
                    ref Tangent back = ref TangentBetween(
                        i, next.Radius == 0 ? 1 : -turn, node.Circle, around.Radius == 0 ? 1 : -node.Turn);
                    if (back == Tangent.Unknown)
                    {
                        back = tangent;
                    }
                }
                if (tangent == Tangent.Blocked)
                {
                    continue;
                }
                float total = node.Length + (sweep * around.Radius) + length;
                _open.Enqueue(_nodes.Count, total + Math.Max(0, Vector2.Distance(to, _aim) - _aimRadius));
                _nodes.Add(new(i, turn, AngleOf(to - next.Center), total, index, sweep, to));
            }
        }
    }

    private ref Tangent TangentBetween(int from, int fromTurn, int to, int toTurn)
    {
        int row = (2 * from) + (fromTurn > 0 ? 1 : 0);
        int length = 2 * _circles.Count;
        if (_rowSearches[row] != _search)
        {
            _rowSearches[row] = _search;
            _tangents.AsSpan(row * length, length).Clear();
        }
        return ref _tangents[(row * length) + (2 * to) + (toTurn > 0 ? 1 : 0)];
    }

    private bool IsFree(Vector2 from, Vector2 to)
    {
        int met = _inTheWay.FindMet(from, to, first: 0);
        while (met >= 0 && !IsOnFloor(_otherOf[met]))
        {
            met = _inTheWay.FindMet(from, to, met + 1);
        }
        return met < 0;
    }

    // Finds most walls at less cost than asking for the ground. An edge of another floor is not in the way.
    private bool CrossesEdge(Vector2 from, float fromHeight, Vector2 to, float toHeight)
    {
        Vector2 way = to - from;
        float squared = way.LengthSquared();
        float least = LeastCrossing * MathF.Sqrt(squared);
        Vector2 side = new(-way.Y, way.X);
        float middle = Vector2.Dot(from, side);
        foreach (ref readonly Edge edge in _edges.AsSpan(0, _edgeCount))
        {
            float startAside = Vector2.Dot(edge.Start, side) - middle;
            float endAside = Vector2.Dot(edge.End, side) - middle;
            if (Math.Min(startAside, endAside) > -least || Math.Max(startAside, endAside) < least)
            {
                continue;
            }
            float share = startAside / (startAside - endAside);
            float along = Vector2.Dot(Vector2.Lerp(edge.Start, edge.End, share) - from, way);
            float height = float.Lerp(fromHeight, toHeight, along / squared);
            if (along > least
                && along < squared - least
                && Math.Abs(float.Lerp(edge.StartHeight, edge.EndHeight, share) - height) < _floorHeight)
            {
                return true;
            }
        }
        return false;
    }

    // This is asked only for a node whose turn has come, since most never do.
    private bool IsOnGround(int agentType, int index)
    {
        Node node = _nodes[index];
        if (node.From < 0)
        {
            return true;
        }
        Node before = _nodes[node.From];
        ref Tangent tangent = ref TangentBetween(before.Circle, before.Turn, node.Circle, node.Turn);
        if (tangent == Tangent.Blocked)
        {
            return false;
        }
        NavigationPlace place = before.Place;
        int count = CountCorners(node);
        for (int i = 0; i <= count; i++)
        {
            Vector2 to = i < count ? CornerOf(node, i) : node.At;
            place = MoveTo(agentType, place, to);
            if (Vector2.Distance(Flat(place.Position), to) > 0.01f)
            {
                if (i == count)
                {
                    tangent = Tangent.Blocked;
                }
                return false;
            }
        }
        _nodes[index] = node with { Place = place };
        return true;
    }

    private void Write(int agentType, int last, ReadOnlySpan<NavigationPlace> rest, List<NavigationPlace> way)
    {
        _expanded.Clear();
        for (int index = last; index >= 0; index = _nodes[index].From)
        {
            _expanded.Add(index);
        }
        NavigationPlace place = _nodes[0].Place;
        way.Add(place);
        for (int i = _expanded.Count - 2; i >= 0; i--)
        {
            Node node = _nodes[_expanded[i]];
            for (int corner = 0; corner < CountCorners(node); corner++)
            {
                place = MoveTo(agentType, place, CornerOf(node, corner));
                way.Add(place);
            }
        }
        way.Add(_nodes[last].Place);
        way.AddRange(rest);
    }

    private NavigationPlace MoveTo(int agentType, NavigationPlace from, Vector2 to) =>
        _navigator.MoveAlong(agentType, from, new(to.X, from.Position.Y, to.Y));

    // The arc that leads to a node, as corners outside of the circle, so that no piece cuts into it.
    private static int CountCorners(in Node node) => node.From == 0
        ? 0
        : Math.Max(1, (int)MathF.Ceiling(node.Sweep / MaxArcStep));

    private Vector2 CornerOf(in Node node, int corner)
    {
        Node from = _nodes[node.From];
        Circle circle = _circles[from.Circle];
        float step = node.Sweep / CountCorners(node);
        float angle = from.Angle + (from.Turn * (corner + 0.5f) * step);
        return circle.Center
            + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (circle.Radius / MathF.Cos(step / 2)));
    }

    private static float DistanceToSegment(Vector2 point, Vector2 from, Vector2 to)
    {
        Vector2 way = to - from;
        float squared = way.LengthSquared();
        float share = squared == 0 ? 0 : Math.Clamp(Vector2.Dot(point - from, way) / squared, 0, 1);
        return Vector2.Distance(point, from + (way * share));
    }

    private static float PositiveAngle(float angle)
    {
        angle %= MathF.Tau;
        return angle < 0 ? angle + MathF.Tau : angle;
    }

    private static float AngleOf(Vector2 direction) => MathF.Atan2(direction.Y, direction.X);

    private static Vector2 Flat(Vector3 value) => new(value.X, value.Z);

    private readonly record struct Edge(Vector2 Start, Vector2 End, float StartHeight, float EndHeight);

    private readonly record struct Circle(Vector2 Center, float Radius, float Height)
    {
        /// <summary>The way along one of the walls that meet at a corner of the ground, or zero.</summary>
        public Vector2 FirstWall { get; init; }

        public Vector2 SecondWall { get; init; }
    }

    private enum Tangent : byte
    {
        Unknown,
        Free,
        Blocked,
    }

    /// <param name="Circle">The circle that the walker comes to.</param>
    /// <param name="Turn">1 if it goes around it counterclockwise, from X to Z, and -1 otherwise.</param>
    /// <param name="Angle">Where on the circle it arrives.</param>
    /// <param name="Length">The length of the way up to here.</param>
    /// <param name="From">The node before.</param>
    /// <param name="Sweep">How far it goes around the circle before, as an angle.</param>
    /// <param name="At">Where it arrives.</param>
    private readonly record struct Node(
        int Circle, int Turn, float Angle, float Length, int From, float Sweep, Vector2 At)
    {
        public NavigationPlace Place { get; init; }

        /// <summary>How far the walker can go on around the circle, as an angle, once its turn has come.</summary>
        public float Free { get; init; }

        /// <summary>How much of it is sure to lie on the ground.</summary>
        public float Clear { get; init; }
    }
}
