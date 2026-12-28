// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Profiling;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Leads walkers around others. It sees all where the step before has left them, so nobody's turn comes first.</content>
internal sealed partial class GroundRunner
{
    // In metres. A way around has to see a group as a whole, and avoidance looks at those who are near.
    private const float NeighborsWithin = 10;
    internal const float AvoidedWithin = 4;
    private const float EdgesWithin = 3;

    // In metres. Whoever is nearer than this to touching a walker may push it.
    private const float NearlyTouching = 0.01f;

    // In metres in one step.
    private const float LeastPush = 5e-4f;

    // All in a crowd give way at once. With the whole of each overlap they would go too far. It does not go for whoever makes
    // way for a walker, since that one does not give way.
    private const float PushedAtOnce = 0.5f;

    // How long after the last put, arrival or walker that caused it a crowd goes on parting. Where there is no room for all, it
    // would tremble for ever.
    internal const float PushSeconds = 10;

    private readonly ProfiledAvoidance? _avoidance;
    private readonly LocalPathPlanner? _planner;

    // In one step for all, so that a crowd does not search at once. Those left over have their turn in the next steps, long before they reach anybody.
    private const int MostSearchesAroundMovable = 4;
    private int _searchesAroundMovable;

    // The walkers that want to move in this step, and whom they have around them.
    private readonly List<Walker> _walkers = [];
    internal List<int> Neighbors { get; } = [];

    // How the bodies are in the way in this step, as far as somebody has come near them, and the index of each.
    internal List<Neighbor> InTheWay { get; } = [];
    internal Dictionary<EntityId, int> InTheWayIndices { get; } = [];
    private readonly List<float> _distances = [];
    internal Dictionary<EntityId, WalkingBody> WalkingBodies { get; } = [];

    // Those who do not walk and may be pushed in this step, and in the next one, with the seconds that they have left for it.
    private readonly Dictionary<EntityId, float> _pushable = [];
    private readonly Dictionary<EntityId, float> _pushableNext = [];
    private readonly List<EntityId> _noLongerPushable = [];

    internal List<AvoidanceAgent> Others { get; } = [];
    private readonly GroundEdge[] _edges = new GroundEdge[16];

    private void BeginAvoiding()
    {
        _searchesAroundMovable = 0;
        _walkers.Clear();
        Neighbors.Clear();
        InTheWay.Clear();
        InTheWayIndices.Clear();
        WalkingBodies.Clear();
        _pushable.Clear();
        _pushableNext.Clear();
        AddWalkingBodies(_walks);
        AddWalkingBodies(_steers);
    }

    private void AddWalkingBodies(StepRules rules)
    {
        foreach ((EntityId body, EntityId use) in rules.Uses)
        {
            if (_runner.IsAwake(use) && (!_runner.Platforms.Rides(body) || WalksOnDeck(use, body)))
            {
                var mover = (IMover)_runner.Store.Get(use, _schema.Rule).Parameters;
                if (TryGetPrecedence(use, body, mover.Precedence, out int precedence))
                {
                    WalkingBodies.Add(body, new WalkingBody(mover.IgnoresOthers, precedence));
                }
            }
        }
    }

    // Whoever has none because the game failed to say it stands in this step, and their walk ends.
    private bool TryGetPrecedence(EntityId use, EntityId body, int own, out int precedence)
    {
        try
        {
            precedence = _schema.Movement!.GetPrecedence(_runner.View, body, own);
            return true;
        }
        catch (Exception error)
        {
            _runner.ReportFailure(IsWalk(use) ? WalkRule.Name : SteerRule.Name, use, error);
            if (_runner.ThrowsOnError)
            {
                throw;
            }
            _finishedWalks.Add((use, WalkResult.Cancelled));
            precedence = 0;
            return false;
        }
    }

    // How long a walker comes no nearer to its goal before everybody counts for it, since it may be about to give up where it is. The time that it needs to come nearer by the
    // least that counts is added, or everybody would count for whoever is slow.
    private const float SecondsToAvoidAll = 0.3f;

    private bool IsStuckForAvoiding(in PathProgress progress, float speed) =>
        progress.StalledSeconds >= SecondsToAvoidAll + (_schema.Movement!.Settings.LeastProgressMeters / speed);

    // Puts those who are in the way of a walker at the end of the list of neighbours, the nearest first. A search for a way around can choose another end within the range,
    // and has to see who stands there.
    private void FindNeighborsOfWalker(int self, float radius, (Vector3 Center, float Range)? otherEnds = null)
    {
        int first = Neighbors.Count;
        FindNeighbors(self, radius);
        if (_schema.Movement!.HasAvoidanceLayers)
        {
            InTheWay[self] = InTheWay[self] with { End = _corners[^1].Position };
            LeaveOutUnavoided(self, first, otherEnds);
        }
    }

    // Those whom a walker has to look at in a step, in the same order: the nearest that its avoidance weighs, whoever does not walk, and whoever may touch it. Gives how many
    // of them are nearer than everybody who was left out, or null if nobody was.
    private int? FindNearestOfWalker(int self)
    {
        int first = Neighbors.Count;
        int weighed = _avoidance?.MostNeighbors ?? 0;
        // Some of them may not count, such as those on another floor.
        int? nearest = FindNeighbors(self, AvoidedWithin + InTheWay[self].Agent.Radius, weighed > int.MaxValue / 2 ? int.MaxValue : weighed * 2);
        if (_schema.Movement!.HasAvoidanceLayers)
        {
            InTheWay[self] = InTheWay[self] with { End = _corners[^1].Position };
            int kept = LeaveOutUnavoided(self, first, nearest: nearest ?? 0);
            nearest = nearest is null ? null : kept;
        }
        return nearest;
    }

    // Gives how many of the nearest are left.
    private int LeaveOutUnavoided(int self, int first, (Vector3 Center, float Range)? otherEnds = null, int nearest = 0)
    {
        Neighbor walker = InTheWay[self];
        int kept = first;
        int keptNearest = 0;
        for (int index = first; index < Neighbors.Count; index++)
        {
            Neighbor other = InTheWay[Neighbors[index]];
            if (Avoids(walker, other)
                || (otherEnds is { } ends && LengthAlongGround(other.Agent.Position - ends.Center) < ends.Range + walker.Agent.Radius + other.Agent.Radius))
            {
                Neighbors[kept++] = Neighbors[index];
                keptNearest += index < first + nearest ? 1 : 0;
            }
        }
        Neighbors.RemoveRange(kept, Neighbors.Count - kept);
        return keptNearest;
    }

    // Whoever is where a walk ends counts for it whatever its mask says, or it would stop in them.
    private static bool Avoids(in Neighbor walker, in Neighbor other) =>
        (walker.Mask & other.Layers) != 0
        || walker.AvoidsAll
        || (walker.End is { } end && LengthAlongGround(other.Agent.Position - end) < walker.Agent.Radius + other.Agent.Radius);

    // Puts all who are in the way at the end of the list of neighbours, the nearest first.
    internal void FindNeighbors(int self, float radius) => FindNeighbors(self, radius, int.MaxValue);

    // Leaves out those who walk and do not touch the body, but for the nearest. Gives how many are nearer than everybody who was left out, or null if nobody was.
    private int? FindNeighbors(int self, float radius, int nearest)
    {
        AvoidanceAgent agent = InTheWay[self].Agent;
        Vector3 position = agent.Position;
        int first = Neighbors.Count;
        _distances.Clear();
        foreach (BroadPhaseHit hit in Bodies.OverlapSphere(position, radius, 1u << BodyLayer, BroadPhaseOrder.None).Timed(Queries.FindNeighbors))
        {
            int other = NeighborOf(new EntityId(hit.Key));
            if (other != self && InTheWay[other].Blocking != BodyBlocking.NotInTheWay)
            {
                _distances.Add(Vector3.DistanceSquared(InTheWay[other].Agent.Position, position));
                Neighbors.Add(other);
            }
        }
        Span<float> distances = CollectionsMarshal.AsSpan(_distances);
        Span<int> found = CollectionsMarshal.AsSpan(Neighbors)[first..];
        int near = Nearest.PutFirst(distances, found, nearest);
        int kept = near;
        for (int index = near; index < found.Length; index++)
        {
            Neighbor other = InTheWay[found[index]];
            if (!other.Walks || LengthAlongGround(other.Agent.Position - position) < agent.Radius + other.Agent.Radius + NearlyTouching)
            {
                (distances[kept], found[kept++]) = (distances[index], found[index]);
            }
        }
        bool leavesOut = kept < found.Length;
        SortByDistance(distances[..near], found[..near]);
        SortByDistance(distances[near..kept], found[near..kept]);
        Neighbors.RemoveRange(first + kept, Neighbors.Count - first - kept);
        return leavesOut ? near : null;
    }

    private void SortByDistance(Span<float> distances, Span<int> found)
    {
        distances.Sort(found);
        for (int start = 0, end; start < found.Length; start = end)
        {
            end = start + 1;
            while (end < found.Length && distances[end] == distances[start])
            {
                end++;
            }
            if (end - start > 1)
            {
                found[start..end].Sort(_comparePlaces ??= ComparePlaces);
            }
        }
    }

    private Comparison<int>? _comparePlaces;

    // Of two as near, where they stand decides. Who was created first does so only for two at the same point.
    private int ComparePlaces(int left, int right)
    {
        Vector3 one = InTheWay[left].Agent.Position;
        Vector3 other = InTheWay[right].Agent.Position;
        int order = (one.X, one.Y, one.Z).CompareTo((other.X, other.Y, other.Z));
        return order != 0 ? order : InTheWay[left].Body.Serial.CompareTo(InTheWay[right].Body.Serial);
    }

    internal int NeighborOf(EntityId body)
    {
        if (!InTheWayIndices.TryGetValue(body, out int index))
        {
            CylinderShape shape = _runner.Store.Get(body, _schema.Body);
            BodyBlocking blocking = BlockingOf(body);
            bool walks = WalkingBodies.ContainsKey(body);
            AvoidanceAgent agent = new()
            {
                Position = _runner.Store.Get(body, _schema.Place).Position,
                Radius = shape.Radius,
                // Whoever stopped for this step, such as because of a stun, is not about to move on.
                Velocity = walks && _runner.Store.TryGet(body, _schema.Velocity, out Vector3 velocity) ? velocity : Vector3.Zero,
                WantedVelocity = Vector3.Zero,
                Weight = _schema.Movement!.GetWeight(_runner.View, body, shape),
                KeepsPlace = !walks && blocking == BodyBlocking.KeepsPlace,
            };
            index = InTheWay.Count;
            InTheWay.Add(new(
                body, agent, shape.Height, blocking, walks, _schema.Movement!.GetAvoidanceLayers(_runner.View, body), _schema.Movement.GetAvoidanceMask(_runner.View, body)));
            InTheWayIndices.Add(body, index);
        }
        return index;
    }

    /// <summary>Whether somebody stands and will stay there, so that others have to go around them.</summary>
    public bool KeepsPlace(EntityId body) =>
        BlockingOf(body) == BodyBlocking.KeepsPlace
        && !TryGetWalk(body, out _)
        && !(_runner.Store.TryGet(body, _schema.Velocity, out Vector3 velocity) && velocity != Vector3.Zero);

    private BodyBlocking BlockingOf(EntityId body)
    {
        return _runner.ConditionOf(body) != LifeCondition.Up || _runner.IsInTheAir(body) ? BodyBlocking.NotInTheWay : BlockingOnTheGround(body);
    }

    // How somebody who is up is in the way, or will be after a landing.
    internal BodyBlocking BlockingOnTheGround(EntityId body)
    {
        if (_schema.Movement is null)
        {
            return BodyBlocking.KeepsPlace;
        }
        ReadOnlySpan<BodyBlocking> claims = _runner.ClaimValuesOn(body, _schema.Movement.Blocking);
        if (claims.IsEmpty)
        {
            return _schema.Movement.GetBlocking(_runner.View, body);
        }
        BodyBlocking last = claims[0];
        foreach (BodyBlocking claim in claims)
        {
            last = claim > last ? claim : last;
        }
        return last;
    }

    // Looks for a way around those who stand on the path, which then replaces it.
    private LocalPathStatus FindWayAround(
        EntityId walk,
        Walk goals,
        EntityId body,
        int agentType,
        NavigationPlace place,
        int firstNeighbor,
        int? goal,
        ref PathProgress progress,
        ref LocalPathProgress around)
    {
        CollectKeepers(firstNeighbor);
        if (Others.Count == 0 && !around.IsOnWayAround)
        {
            return LocalPathStatus.Clear;
        }
        LocalPathRequest request = RequestWayAround(walk, goals, body, agentType, place, goal, progress);
        if (_planner!.WouldSearch(request, CollectionsMarshal.AsSpan(_corners), CollectionsMarshal.AsSpan(Others), around))
        {
            // Only a search has to see the whole group.
            int farther = Neighbors.Count;
            FindNeighborsOfWalker(NeighborOf(body), NeighborsWithin, (request.RangeCenter, request.Range));
            CollectKeepers(farther);
            Neighbors.RemoveRange(farther, Neighbors.Count - farther);
        }
        LocalPathStatus status = AskPlanner(request, ref around);
        if (status == LocalPathStatus.Found)
        {
            TakePath(walk, place, ref progress);
        }
        return status;
    }

    // Looks for a way around those who stand and may be moved too. Where there is none, the walker stays on its path, where it waits and pushes by turns.
    private void FindWayAroundMovable(
        EntityId walk,
        Walk goals,
        EntityId body,
        int agentType,
        NavigationPlace place,
        int firstNeighbor,
        int? goal,
        ref PathProgress progress,
        ref LocalPathProgress around)
    {
        if (!CollectStanding(body, firstNeighbor, goals.GoalPushRange))
        {
            return;
        }
        LocalPathRequest request = RequestWayAround(walk, goals, body, agentType, place, goal, progress);
        StateKind<LocalPathProgress> kind = _schema.Movement!.AroundMovable;
        bool hasLooked = _runner.Store.TryGet(walk, kind, out LocalPathProgress known);
        bool rides = TryGetDeck(place, out _, out PlatformFrame deck);
        known = rides ? TurnToWorld(known, deck) : known;
        if (_planner!.WouldSearch(request, CollectionsMarshal.AsSpan(_corners), CollectionsMarshal.AsSpan(Others), known))
        {
            if (_searchesAroundMovable == MostSearchesAroundMovable)
            {
                return;
            }
            _searchesAroundMovable++;
            int farther = Neighbors.Count;
            FindNeighborsOfWalker(NeighborOf(body), NeighborsWithin, (request.RangeCenter, request.Range));
            CollectStanding(body, farther, goals.GoalPushRange);
            Neighbors.RemoveRange(farther, Neighbors.Count - farther);
        }
        else if (!hasLooked)
        {
            return;
        }
        // A walk does not end because of those whom it can push, so being led around in vain leaves it on its path.
        if (AskPlanner(request, ref known) == LocalPathStatus.Found)
        {
            TakePath(walk, place, ref progress);
            around = around with { IsOnWayAround = true, HasOtherEnd = known.HasOtherEnd || around is { IsOnWayAround: true, HasOtherEnd: true } };
        }
        known = known with { IsOnWayAround = false, HasOtherEnd = false };
        _runner.Store.Set(walk, kind, rides ? TurnToDeck(known, deck) : known);
    }

    private LocalPathRequest RequestWayAround(
        EntityId walk, Walk goals, EntityId body, int agentType, NavigationPlace place, int? goal, PathProgress progress)
    {
        CylinderShape shape = _runner.Store.Get(body, _schema.Body);
        WalkGoal? redirect = _runner.Store.Get(walk, _schema.Movement!.Walk).Redirect;
        NavigationPlace? elsewhere = redirect is { } sent ? WhereNow(sent.Place) : null;
        return new()
        {
            AgentType = agentType,
            Place = place,
            Radius = shape.Radius,
            Height = shape.Height,
            // The first of several goals stands for all, or a walker that changes between them would never give up.
            Goal = (elsewhere ?? goals.Goals[0]).Position,
            Range = redirect?.Range ?? goals.Range,
            RangeCenter = (elsewhere ?? goals.Goals[goal ?? 0]).Position,
            NextCorner = progress.NextCorner,
            StepSeconds = 1f / _runner.TicksPerSecond,
        };
    }

    // All who stand, but for those whom the walker pushes aside. Gives whether any of them may be moved.
    private bool CollectStanding(EntityId body, int firstNeighbor, float goalPushRange)
    {
        Others.Clear();
        bool mayBeMoved = false;
        WalkingBody? walk = WalkOf(body);
        foreach (int near in CollectionsMarshal.AsSpan(Neighbors)[firstNeighbor..])
        {
            Neighbor other = InTheWay[near];
            bool isPushed = GoesBefore(walk, other)
                || (!other.Agent.KeepsPlace && LengthAlongGround(other.Agent.Position - _corners[^1].Position) < goalPushRange);
            if (!isPushed && !WalkingBodies.ContainsKey(other.Body))
            {
                mayBeMoved |= !other.Agent.KeepsPlace;
                Others.Add(other.Agent with { KeepsPlace = true });
            }
        }
        return mayBeMoved;
    }

    private void CollectKeepers(int firstNeighbor)
    {
        Others.Clear();
        foreach (int other in CollectionsMarshal.AsSpan(Neighbors)[firstNeighbor..])
        {
            if (InTheWay[other].Agent is { KeepsPlace: true } agent)
            {
                Others.Add(agent);
            }
        }
    }

    private LocalPathStatus AskPlanner(in LocalPathRequest request, ref LocalPathProgress around) => _planner!.Update(
        request, CollectionsMarshal.AsSpan(_corners), CollectionsMarshal.AsSpan(Others), ref around, _newCorners);

    private void SetWantedVelocity(int walker, Vector3 wanted)
    {
        Neighbor neighbor = InTheWay[walker];
        InTheWay[walker] = neighbor with { Agent = neighbor.Agent with { WantedVelocity = wanted } };
    }

    // All wanted velocities are known by now.
    private void MoveWalkers()
    {
        foreach (Walker walker in _walkers)
        {
            try
            {
                _moves.Add(FindMove(walker));
            }
            catch (Exception error)
            {
                _runner.ReportFailure(walker.IsSteered ? SteerRule.Name : WalkRule.Name, walker.Use, error);
                if (_runner.ThrowsOnError)
                {
                    throw;
                }
                _finishedWalks.Add((walker.Use, WalkResult.Cancelled));
            }
        }
    }

    private BodyMove FindMove(in Walker walker)
    {
        float seconds = 1f / _runner.TicksPerSecond;
        Vector3 way = walker.Wanted;
        Vector3 safeWay = walker.Wanted;
        Vector3 push = Vector3.Zero;
        bool leavesOthers = false;
        if (!walker.IgnoresOthers)
        {
            Neighbor self = InTheWay[NeighborOf(walker.Body)];
            AvoidanceAgent agent = self.Agent;
            CollectOthersOfWalker(self, walker);
            ReadOnlySpan<AvoidanceAgent> others = CollectionsMarshal.AsSpan(Others);
            safeWay = Avoidance.KeepOut(agent, others, walker.Wanted, walker.Speed, seconds);
            way = safeWay;
            if (Navigator is not null
                && WayOut.IsNeeded(agent, others)
                && WayOut.Find(Navigator, walker.AgentType, walker.Place, agent, others) is { } wayOut)
            {
                leavesOthers = true;
                way = safeWay = wayOut * Math.Min(1 / seconds, walker.Speed / wayOut.Length());
            }
            else if (walker.IsSteered)
            {
                push = Avoidance.Push(agent, others, seconds);
                way = FindSteeredWay(agent, others, push, walker.Speed, seconds);
            }
            else if (_avoidance is not null && !others.IsEmpty)
            {
                push = Avoidance.Push(agent, others, seconds);
                int edges = Navigator!.FindEdges(walker.AgentType, walker.Place, EdgesWithin, _edges);
                way = _avoidance.ProposeVelocity(
                    agent, others, _edges.AsSpan(0, edges), walker.Speed, walker.ForcesItsWay);
            }
        }
        NavigationPlace next = walker.IsSteered
            ? Slide(walker.AgentType, walker.Place, way * seconds)
            : PathFollowing.Move(Navigator!, walker.AgentType, walker.Place, way, safeWay, seconds);
        if (!walker.IgnoresOthers
            && !leavesOthers
            && WayOut.EndsInside(InTheWay[NeighborOf(walker.Body)].Agent, CollectionsMarshal.AsSpan(Others), next.Position))
        {
            next = walker.Place;
        }
        if (walker.IsSteered
            && push == Vector3.Zero
            && !leavesOthers
            && StandsStill(walker, next.Position - walker.Place.Position, seconds))
        {
            next = walker.Place;
        }
        Vector3 velocity = (next.Position - walker.Place.Position) / seconds;
        bool isPushed = push.Length() * seconds >= LeastPush;
        // A push can be stronger than it was fast, and then nothing is left of its own way.
        Vector3 alongGround = velocity with { Y = 0 };
        Vector3 own = isPushed
            ? Limit(alongGround - Limit(push, alongGround.Length()), walker.Speed) with { Y = velocity.Y }
            : velocity;
        float facing = _runner.Store.Get(walker.Body, _schema.Facing);
        if (!TurnedWalkers.Contains(walker.Body))
        {
            float most = _schema.Movement!.GetTurnRate(_runner.View, walker.Body) * seconds;
            // Others who are in the way change where it goes with each step, and it would twitch in a crowd.
            facing = Turning.Toward(facing, DirectionToFace(walker), most, out _);
        }
        return new(walker.Body, next, facing, velocity, own, isPushed);
    }

    // Parts those who may be moved from whoever overlaps them.
    private void PushBodies()
    {
        if (_schema.Movement is null)
        {
            return;
        }
        foreach (EntityId body in _runner.Store.With(_schema.PushSeconds))
        {
            float secondsLeft = _runner.Store.Get(body, _schema.PushSeconds);
            LetBePushed(body, secondsLeft);
            try
            {
                LetMakeRoomFor(body, secondsLeft);
            }
            catch (Exception error)
            {
                ReportFailedMove(error);
            }
        }
        // Whoever has just stopped can stand in somebody.
        foreach (EntityId body in _runner.Store.With(_schema.Velocity))
        {
            LetBePushed(body, PushSeconds);
        }
        float mostSpeed = Avoidance.GetMostPushSpeed(default, []);
        foreach (Walker walker in _walkers)
        {
            mostSpeed = Math.Max(mostSpeed, walker.Speed);
        }
        foreach ((EntityId body, float secondsLeft) in _pushable)
        {
            try
            {
                if (Navigator is not null && _avoidance is not null && !_runner.Platforms.Rides(body) && FindPush(body, secondsLeft - (1f / _runner.TicksPerSecond), mostSpeed) is { } move)
                {
                    _moves.Add(move);
                }
            }
            catch (Exception error)
            {
                ReportFailedMove(error);
            }
        }
        _noLongerPushable.Clear();
        foreach (EntityId body in _runner.Store.With(_schema.PushSeconds))
        {
            _noLongerPushable.Add(body);
        }
        foreach (EntityId body in _noLongerPushable)
        {
            _runner.Store.Clear(body, _schema.PushSeconds);
        }
        foreach ((EntityId body, float secondsLeft) in _pushableNext)
        {
            if (secondsLeft > 0)
            {
                _runner.Store.Set(body, _schema.PushSeconds, secondsLeft);
            }
        }
    }

    private void ReportFailedMove(Exception error)
    {
        _runner.ReportFailure(WalkRule.Name, default, error);
        if (_runner.ThrowsOnError)
        {
            ExceptionDispatchInfo.Throw(error);
        }
    }

    private void LetBePushed(EntityId body, float seconds)
    {
        if (_runner.Exists(body) && !_runner.IsAway(body) && !WalkingBodies.ContainsKey(body) && !_runner.TryFindFlight(body, out _))
        {
            _pushable[body] = Math.Max(seconds, _pushable.GetValueOrDefault(body));
        }
    }

    // Whoever keeps their place and has come to stand in others is not pushed, so they have to go.
    private void LetMakeRoomFor(EntityId body, float seconds)
    {
        if (!_runner.Exists(body) || _runner.IsAway(body))
        {
            return;
        }
        int index = NeighborOf(body);
        Neighbor self = InTheWay[index];
        if (!self.Agent.KeepsPlace)
        {
            return;
        }
        int first = Neighbors.Count;
        FindNeighbors(index, self.Agent.Radius);
        foreach (int near in CollectionsMarshal.AsSpan(Neighbors)[first..])
        {
            if (IsOnSameFloor(self, InTheWay[near]))
            {
                LetBePushed(InTheWay[near].Body, seconds);
            }
        }
        Neighbors.RemoveRange(first, Neighbors.Count - first);
    }

    private BodyMove? FindPush(EntityId body, float secondsLeft, float mostSpeed)
    {
        int index = NeighborOf(body);
        Neighbor self = InTheWay[index];
        CylinderShape shape = _runner.Store.Get(body, _schema.Body);
        int type = self.Blocking == BodyBlocking.MayBeMoved ? _schema.Movement!.FindAgentType(_runner.View, body, shape) : -1;
        if (type < 0)
        {
            return null;
        }
        float seconds = 1f / _runner.TicksPerSecond;
        int first = Neighbors.Count;
        // Also those that it would only come upon in this step.
        float within = shape.Radius + (mostSpeed * seconds);
        FindNeighbors(index, Math.Max(within, self.Height));
        CollectOthers(self, first, Neighbors.Count - first, within, secondsLeft);
        ReadOnlySpan<AvoidanceAgent> others = CollectionsMarshal.AsSpan(Others);
        if (!WayOut.Overlaps(self.Agent, others))
        {
            Neighbors.RemoveRange(first, Neighbors.Count - first);
            return null;
        }
        _pushableNext[body] = Math.Max(secondsLeft, _pushableNext.GetValueOrDefault(body));
        NavigationPlace place = _runner.Store.Get(body, _schema.Place);
        Vector3 push = Vector3.Zero;
        for (int other = 0; other < others.Length; other++)
        {
            push += FindWayAside(self, others[other], AgentTypes[type], place, first) is { } aside
                ? Avoidance.PushAside(self.Agent, others[other], aside, seconds)
                : Avoidance.Push(self.Agent, others.Slice(other, 1), seconds) * (others[other].HasPrecedence ? 1 : PushedAtOnce);
        }
        Neighbors.RemoveRange(first, Neighbors.Count - first);
        float speed = Math.Min(mostSpeed, Avoidance.GetMostPushSpeed(self.Agent, others));
        push = Avoidance.KeepOut(self.Agent, others, push, speed, seconds);
        NavigationPlace next = Navigator!.MoveAlong(AgentTypes[type], place, place.Position + (push * seconds));
        Vector3 way = next.Position - place.Position;
        bool isStuck = LengthAlongGround(way) < LeastPush || WayOut.EndsInside(self.Agent, others, next.Position);
        // At the same point as somebody, or with a wall behind it, the shortest way is none.
        if (isStuck
            && WayOut.IsNeeded(self.Agent, others)
            && WayOut.Find(Navigator, AgentTypes[type], place, self.Agent, others) is { } wayOut)
        {
            next = Navigator.MoveAlong(AgentTypes[type], place, place.Position + Limit(wayOut, speed * seconds));
            way = next.Position - place.Position;
            isStuck = LengthAlongGround(way) < LeastPush;
        }
        return isStuck
            ? null
            : new(body, next, _runner.Store.Get(body, _schema.Facing), way / seconds, Vector3.Zero, IsPushed: true);
    }

    // The whole way has to be free, or somebody in a narrow passage would go to and fro in it.
    private Vector3? FindWayAside(in Neighbor self, in AvoidanceAgent other, int agentType, NavigationPlace place, int firstNeighbor) =>
        !Avoidance.TryFindWaysAside(self.Agent, other, out Vector3 aside, out Vector3 acrossTheWay) ? null
            : HasRoom(self, agentType, place, aside, firstNeighbor) ? aside
            : HasRoom(self, agentType, place, acrossTheWay, firstNeighbor) ? acrossTheWay
            : null;

    private bool HasRoom(in Neighbor self, int agentType, NavigationPlace place, Vector3 way, int firstNeighbor)
    {
        Vector3 end = place.Position + way;
        foreach (int near in CollectionsMarshal.AsSpan(Neighbors)[firstNeighbor..])
        {
            Neighbor other = InTheWay[near];
            if (other.Agent.KeepsPlace && IsOnSameFloor(self, other)
                && LengthAlongGround(other.Agent.Position - end) < self.Agent.Radius + other.Agent.Radius - LeastPush)
            {
                return false;
            }
        }
        return LengthAlongGround(Navigator!.MoveAlong(agentType, place, end).Position - end) < LeastPush;
    }

    internal static bool IsOnSameFloor(in Neighbor one, in Neighbor other)
    {
        float up = other.Agent.Position.Y - one.Agent.Position.Y;
        return up < one.Height && -up < other.Height;
    }

    private void CollectOthersOfWalker(in Neighbor self, in Walker walker)
    {
        int first = walker.FirstNeighbor;
        if (walker.NearestCount is not { } nearest)
        {
            CollectOthers(self, first, walker.NeighborCount, AvoidedWithin, PushSeconds);
            return;
        }
        CollectOthers(self, first, nearest, AvoidedWithin, PushSeconds);
        if (Others.Count >= (_avoidance?.MostNeighbors ?? 0))
        {
            AddOthers(self, first + nearest, walker.NeighborCount - nearest, AvoidedWithin, PushSeconds);
            return;
        }
        // Too few of the nearest count, so whoever was left out may.
        first = Neighbors.Count;
        int index = NeighborOf(walker.Body);
        FindNeighbors(index, AvoidedWithin + self.Agent.Radius);
        if (_schema.Movement!.HasAvoidanceLayers)
        {
            LeaveOutUnavoided(index, first);
        }
        CollectOthers(self, first, Neighbors.Count - first, AvoidedWithin, PushSeconds);
        Neighbors.RemoveRange(first, Neighbors.Count - first);
    }

    // Whom a body has to avoid of a part of the list of neighbours. Of these, it pushes those that it overlaps: a walker
    // in this step, and somebody who is pushed in the next, when everybody knows how long that goes on.
    private void CollectOthers(in Neighbor self, int first, int count, float within, float secondsToPush)
    {
        Others.Clear();
        AddOthers(self, first, count, within, secondsToPush);
    }

    private void AddOthers(in Neighbor self, int first, int count, float within, float secondsToPush)
    {
        WalkingBody? ownWalk = WalkOf(self.Body);
        foreach (int near in CollectionsMarshal.AsSpan(Neighbors).Slice(first, count))
        {
            Neighbor other = InTheWay[near];
            Vector3 to = other.Agent.Position - self.Agent.Position;
            float distance = LengthAlongGround(to);
            if (IsOnSameFloor(self, other)
                && distance <= within + other.Agent.Radius
                && (ownWalk is not null || WalkOf(other.Body) is not { } walk || (!walk.IgnoresOthers && Avoids(other, self))))
            {
                if (!GoesBefore(ownWalk, other))
                {
                    Others.Add(other.Agent with { HasPrecedence = MakesWay(self, other) });
                }
                if (distance < self.Agent.Radius + other.Agent.Radius)
                {
                    if (ownWalk is not null)
                    {
                        LetBePushed(other.Body, secondsToPush);
                    }
                    else if (!WalkingBodies.ContainsKey(other.Body))
                    {
                        _pushableNext[other.Body] = Math.Max(secondsToPush, _pushableNext.GetValueOrDefault(other.Body));
                    }
                }
            }
        }
    }

    // Whether a body takes the whole of an overlap with somebody.
    private bool MakesWay(in Neighbor self, in Neighbor other) =>
        !self.Agent.KeepsPlace && GoesBefore(WalkOf(other.Body), self);

    // Whether a walker does not have to look out for somebody, since that one makes way.
    private bool GoesBefore(WalkingBody? walk, in Neighbor other) =>
        walk is { } own
        && !other.Agent.KeepsPlace
        && own.Precedence > (WalkOf(other.Body)?.Precedence ?? 0);

    private WalkingBody? WalkOf(EntityId body) => WalkingBodies.TryGetValue(body, out WalkingBody walk) ? walk : null;

    internal static Vector3 Limit(Vector3 velocity, float speed) =>
        velocity.Length() > speed ? velocity * (speed / velocity.Length()) : velocity;

    internal static float LengthAlongGround(Vector3 vector) => new Vector2(vector.X, vector.Z).Length();

    internal readonly record struct Neighbor(EntityId Body, AvoidanceAgent Agent, float Height, BodyBlocking Blocking, bool Walks, uint Layers, uint Mask)
    {
        /// <summary>Where the walk ends, for a walker whose game says who avoids whom.</summary>
        public Vector3? End { get; init; }

        /// <summary>Whether everybody counts for this walker in this step.</summary>
        public bool AvoidsAll { get; init; }
    }

    private readonly record struct BodyMove(
        EntityId Body, NavigationPlace Place, float Facing, Vector3 Velocity, Vector3 OwnVelocity, bool IsPushed);

    private readonly record struct Walker
    {
        /// <summary>The use of the rule that moves it.</summary>
        public required EntityId Use { get; init; }

        public required EntityId Body { get; init; }

        public required NavigationPlace Place { get; init; }

        public required int AgentType { get; init; }

        public required float Speed { get; init; }

        public required Vector3 Wanted { get; init; }

        /// <summary>What it faces in place of where it goes, or null.</summary>
        public Face? Faces { get; init; }

        public bool IsSteered { get; init; }

        public required bool ForcesItsWay { get; init; }

        public required bool IgnoresOthers { get; init; }

        public required int FirstNeighbor { get; init; }

        public required int NeighborCount { get; init; }

        /// <summary>How many of its neighbours are nearer than everybody who was left out of them, or null if nobody was.</summary>
        public int? NearestCount { get; init; }
    }
}
