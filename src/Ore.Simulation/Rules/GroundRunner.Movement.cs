// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Moves the bodies. All move before anybody is told.</content>
internal sealed partial class GroundRunner
{
    internal INavigator? Navigator { get; }

    // The numbers that the navigator gave to the kinds of walkers.
    internal int[] AgentTypes { get; }

    private readonly StepRules _walks = new();

    private readonly List<BodyMove> _moves = [];
    private readonly List<EntityId> _rested = [];
    private readonly List<(EntityId Walk, WalkResult Result)> _finishedWalks = [];
    private readonly List<(EntityId Body, EntityId Walk)> _begunWalks = [];
    private readonly List<Pathless> _pathless = [];
    private readonly List<EntityId> _waited = [];
    private readonly List<NavigationPlace> _corners = [];
    private readonly List<NavigationPlace> _newCorners = [];

    // A walk that wants a path in this step.
    private readonly record struct Pathless((int Priority, int Precedence) Rank, long Since, EntityId Body, EntityId Walk, int AgentType);

    private enum PathTurn
    {
        UseKnown,
        Search,
        Wait,
    }

    internal void MoveBodies()
    {
        _runner.BodiesHaveMoved = true;
        _moves.Clear();
        _finishedWalks.Clear();
        _begunWalks.Clear();
        _pathless.Clear();
        FindTurnedWalkers();
        BeginAvoiding();
        foreach ((EntityId body, EntityId walk) in _walks.Uses)
        {
            if (_runner.IsAwake(walk) && WalkingBodies.ContainsKey(body))
            {
                Advance(walk, body, PathTurn.UseKnown);
            }
        }
        foreach ((EntityId body, EntityId steer) in _steers.Uses)
        {
            if (_runner.IsAwake(steer) && WalkingBodies.ContainsKey(body))
            {
                AdvanceSteered(steer, body);
            }
        }
        _runner.AdvanceFlights();
        SearchPaths();
        MoveWalkers();
        PushBodies();
        StepOntoGround();
        foreach (BodyMove move in _moves)
        {
            SetPlace(move.Body, move.Place, move.Facing);
            _runner.OwnVelocities[move.Body] = move.OwnVelocity;
            if (move.IsPushed)
            {
                _runner.AddCause(move.Body, BodyChangeCauses.Pushed);
            }
        }
        _runner.ApplyFlightMoves();
        SetVelocities();
        _runner.FinishFlights();
        TurnBodies();
        if (_finishedWalks.Count + _runner.FinishedFlights.Count + _runner.LandingCount + _finishedFaces.Count + _faced.Count + _begunWalks.Count == 0)
        {
            return;
        }
        foreach ((EntityId walk, WalkResult result) in _finishedWalks)
        {
            if (_runner.Store.TryGet(walk, _schema.Movement!.Walk, out WalkState state))
            {
                _runner.Store.Set(walk, _schema.Movement.Walk, state with { Result = result });
            }
        }
        _runner.TellLandings();
        _finishing.Clear();
        foreach ((EntityId walk, _) in _finishedWalks)
        {
            _finishing.Add(walk);
        }
        _finishing.AddRange(_runner.FinishedFlights);
        _finishing.AddRange(_finishedFaces);
        foreach (EntityId finished in _finishing)
        {
            // It may have been bound to one that has just ended.
            if (_runner.Exists(finished))
            {
                _runner.EndRule(finished, EndReason.Finished);
            }
        }
        foreach ((EntityId body, EntityId walk) in _begunWalks)
        {
            _runner.Ask(new RuleRequest(RuleRequestKind.TellWalkBegan, body, walk));
        }
        foreach ((EntityId body, EntityId face) in _faced)
        {
            _runner.Ask(new RuleRequest(RuleRequestKind.TellFaced, body, face));
        }
        _runner.SettleAll();
        _runner.LandAll();
    }

    // The work is counted in nodes and not in time, so that a step is the same on each machine.
    private void SearchPaths()
    {
        StateKind<long>? waits = _schema.Movement?.WaitsForPath;
        if (waits is null)
        {
            return;
        }
        // Those who wait still get it again below.
        _waited.Clear();
        foreach (EntityId walk in _runner.Store.With(waits))
        {
            _waited.Add(walk);
        }
        StateKind<SharedSearchSeen> shared = _schema.Movement!.SharedSearch;
        _searchesSeen.Clear();
        foreach (EntityId walk in _waited)
        {
            _runner.Store.Clear(walk, waits);
            if (_runner.Store.TryGet(walk, shared, out SharedSearchSeen seen))
            {
                _searchesSeen.Add(walk, seen);
                _runner.Store.Clear(walk, shared);
            }
        }
        GroupBySharedGoal();
        long most = _schema.Movement.PathNodesPerStep ?? long.MaxValue;
        long used = 0;
        int searched = 0;
        foreach ((_, long since, EntityId body, EntityId walk, _) in _pathless)
        {
            long before = Navigator?.VisitedNodes ?? 0;
            if (used >= most || !ReachBySharing(body, walk, most - used))
            {
                used += (Navigator?.VisitedNodes ?? 0) - before;
                _runner.Store.Set(walk, waits, since);
                Advance(walk, body, PathTurn.Wait);
                continue;
            }
            Advance(walk, body, PathTurn.Search);
            used += Math.Max(1, (Navigator?.VisitedNodes ?? 0) - before);
            searched++;
        }
        KeepSharedSearches();
        _pathQueue.Count(_pathless.Count, searched);
    }

    // The higher priority goes first, then the higher precedence, then whoever has waited longest. Those who ask in the same step go in the order of their walks.
    private void AddPathless(EntityId body, EntityId walk, int agentType)
    {
        long since = _runner.Store.TryGet(walk, _schema.Movement!.WaitsForPath, out long asked) ? asked : _runner.Tick;
        (int, int) rank = (_schema.Movement.GetPathPriority(_runner.View, body), WalkingBodies[body].Precedence);
        int at = _pathless.Count;
        while (at > 0
            && _pathless[at - 1].Rank.CompareTo(rank) is int order
            && (order < 0 || (order == 0 && _pathless[at - 1].Since > since)))
        {
            at--;
        }
        _pathless.Insert(at, new(rank, since, body, walk, agentType));
    }

    // Works out where a walk leads in this step, from the places before it.
    private void Advance(EntityId walk, EntityId body, PathTurn turn)
    {
        try
        {
            if (FindStep(walk, body, turn) is { } result)
            {
                _finishedWalks.Add((walk, result));
            }
        }
        catch (Exception error)
        {
            _runner.ReportFailure(WalkRule.Name, walk, error);
            if (_runner.ThrowsOnError)
            {
                throw;
            }
            _finishedWalks.Add((walk, WalkResult.Cancelled));
        }
    }

    private WalkResult? FindStep(EntityId walk, EntityId body, PathTurn turn)
    {
        BodyMovement movement = _schema.Movement!;
        var goals = (Walk)_runner.Store.Get(walk, _schema.Rule).Parameters;
        if (CheckThatItCanWalk(goals, body) is not null)
        {
            return WalkResult.NoPath;
        }
        NavigationPlace place = _runner.Store.Get(body, _schema.Place);
        int agentType = AgentTypes[movement.FindAgentType(_runner.View, body, _runner.Store.Get(body, _schema.Body))];
        float seconds = 1f / _runner.TicksPerSecond;
        (PathProgress progress, LocalPathProgress around, int? goal, _, bool isPartial, float mostSpeed, WalkGoal? redirect) = _runner.Store.Get(walk, movement.Walk);
        float speed = GetMoveSpeed(walk, redirect?.Speed ?? goals.Speed, body);
        // It has a velocity since the step before if it was on a walk then.
        bool setsOut = goal is null && !_runner.Store.Has(body, _schema.Velocity);
        _corners.Clear();
        foreach (ListEntry<KeptPlace> corner in _runner.Store.Entries(walk, movement.Corners))
        {
            _corners.Add(corner.Value.Place);
        }
        PlatformFrame ground = _runner.Platforms.FrameOf(place);
        TurnToWorld(_corners, ground);
        progress = TurnToWorld(progress, ground);
        around = TurnToWorld(around, ground);

        // Whoever stands and waits for a search has asked for the straight line before, from the same place.
        bool mayBeStraight = _corners.Count > 0 || (progress.StayedSeconds == 0 && !_runner.Store.Has(walk, movement.WaitsForPath));
        if (turn == PathTurn.UseKnown
            && (goal is null || !PathHolds(walk, agentType, progress, isPartial))
            && !(mayBeStraight && TryWalkStraight(walk, goals, redirect, agentType, place, ref progress, ref around, ref goal, ref isPartial)))
        {
            AddPathless(body, walk, agentType);
            return null;
        }
        PathStatus found = turn switch
        {
            PathTurn.UseKnown => PathStatus.Found,
            PathTurn.Search => FindPath(walk, goals, redirect, agentType, place, ref progress, ref around, ref goal, ref isPartial),
            _ => PathStatus.NotYet,
        };
        if (goals.ArrivesAt is { } arrivesAt && found == PathStatus.Found && redirect is null && speed > 0)
        {
            speed = GetSpeedInTime(walk, goals, arrivesAt, progress, place.Position, ref mostSpeed);
        }
        WalkStatus status = WalkStatus.Walking;
        // Whoever was sent elsewhere goes on along the path to where they went before, until there is one to the new goal.
        bool goesOn = false;
        if (found == PathStatus.NotYet && goal is null && PathHolds(walk, agentType, progress, isPartial: false))
        {
            PathProgress before = progress;
            status = PathFollowing.Update(
                Navigator!, agentType, CollectionsMarshal.AsSpan(_corners), place, speed * seconds, seconds, movement.Settings, ref progress);
            goesOn = status is WalkStatus.Walking or WalkStatus.Stalled;
            progress = goesOn ? progress : before;
        }
        int firstNeighbor = Neighbors.Count;
        int? nearest = null;
        if ((found == PathStatus.Found || goesOn) && !goals.IgnoresOthers)
        {
            int self = NeighborOf(body);
            InTheWay[self] = InTheWay[self] with { AvoidsAll = IsStuckForAvoiding(progress, speed) };
            nearest = FindNearestOfWalker(self);
        }
        if (found == PathStatus.Found && !goals.IgnoresOthers)
        {
            LocalPathStatus way = FindWayAround(
                walk, goals, body, agentType, place, firstNeighbor, goal, ref progress, ref around);
            if (way == LocalPathStatus.Clear)
            {
                FindWayAroundMovable(walk, goals, body, agentType, place, firstNeighbor, goal, ref progress, ref around);
            }
            if (way == LocalPathStatus.OffPath && turn == PathTurn.UseKnown)
            {
                AddPathless(body, walk, agentType);
                return null;
            }
            if (way == LocalPathStatus.Stalled)
            {
                NavigationPlace end = _corners[^1];
                return isPartial ? WalkResult.NoPath
                    : Vector3.Distance(place.Position, end.Position) <= movement.Settings.NearGoalMeters
                    && Navigator!.IsClear(agentType, [place, end])
                    ? WalkResult.StoppedNearGoal
                    : WalkResult.GaveUp;
            }
        }
        if (found == PathStatus.Found)
        {
            status = PathFollowing.Update(
                Navigator!,
                agentType,
                CollectionsMarshal.AsSpan(_corners),
                place,
                speed * seconds,
                seconds,
                movement.Settings,
                ref progress);
            if (status == WalkStatus.OffPath && turn == PathTurn.UseKnown)
            {
                AddPathless(body, walk, agentType);
                return null;
            }
        }
        if (found == PathStatus.NotYet && !goesOn && turn == PathTurn.Search)
        {
            // Whoever waits for ground stays where they are, which ends as any other stay. A turn to search comes for certain, so that wait does not count.
            progress = progress with { StayedAt = place.Position, StayedSeconds = progress.StayedSeconds + seconds };
            status = progress.StayedSeconds >= movement.Settings.BlockedSeconds ? WalkStatus.Stalled : WalkStatus.Walking;
        }
        else if ((found == PathStatus.Found || goesOn) && status is WalkStatus.Walking or WalkStatus.OffPath)
        {
            var wanted = PathFollowing.GetWantedVelocity(
                CollectionsMarshal.AsSpan(_corners), place.Position, speed, seconds, progress);
            SetWantedVelocity(NeighborOf(body), wanted);
            if (setsOut)
            {
                _begunWalks.Add((body, walk));
            }
            _walkers.Add(new Walker
            {
                Use = walk,
                Body = body,
                Place = place,
                AgentType = agentType,
                Speed = speed,
                Wanted = wanted,
                Faces = goals.Faces,
                ForcesItsWay = PathFollowing.ForcesItsWay(progress, movement.Settings),
                IgnoresOthers = goals.IgnoresOthers,
                FirstNeighbor = firstNeighbor,
                NeighborCount = Neighbors.Count - firstNeighbor,
                NearestCount = nearest,
            });
        }
        _runner.Store.Set(walk, movement.Walk, new WalkState(TurnToDeck(progress, ground), TurnToDeck(around, ground), goal, Result: null, isPartial, mostSpeed, redirect));
        return found is not (PathStatus.Found or PathStatus.NotYet) || (isPartial && status is WalkStatus.Arrived or WalkStatus.StoppedNearGoal) ? WalkResult.NoPath
            : status switch
            {
                WalkStatus.Arrived => WalkResult.Arrived,
                WalkStatus.StoppedNearGoal => WalkResult.StoppedNearGoal,
                WalkStatus.Stalled => WalkResult.GaveUp,
                _ => null,
            };
    }

    private float GetSpeedInTime(EntityId walk, Walk goals, long arrivesAt, PathProgress progress, Vector3 position, ref float mostSpeed)
    {
        float speed = SpeedFor(LengthLeft(walk, progress, position), arrivesAt);
        if (mostSpeed == 0)
        {
            mostSpeed = goals.MostSpeed ?? Walk.CatchUp * speed;
            if (goals.MostSpeed is null && speed > goals.Speed)
            {
                _runner.Warn(walk, string.Create(CultureInfo.InvariantCulture, $"It has to walk {speed:0.0#} metres per second to be there in time, and usually walks {goals.Speed:0.0#}."));
            }
        }
        return Math.Min(speed, mostSpeed);
    }

    // The step under way moves them too.
    private float SpeedFor(float meters, long arrivesAt) => meters * _runner.TicksPerSecond / Math.Max(1, arrivesAt - _runner.Tick + 1);

    private float LengthLeft(EntityId walk, PathProgress progress, Vector3 position)
    {
        float length = 0;
        int index = 0;
        foreach (ListEntry<KeptPlace> corner in _runner.Store.Entries(walk, _schema.Movement!.Corners))
        {
            if (index++ >= progress.NextCorner)
            {
                Vector3 next = WhereNow(corner.Value).Position;
                length += LengthAlongGround(next - position);
                position = next;
            }
        }
        return length;
    }

    private void SetVelocities()
    {
        _rested.Clear();
        foreach (EntityId body in _runner.Store.With(_schema.Velocity))
        {
            if (!WalkingBodies.ContainsKey(body) || !_runner.OwnVelocities.ContainsKey(body))
            {
                _rested.Add(body);
            }
        }
        foreach (EntityId body in _rested)
        {
            _runner.Store.Clear(body, _schema.Velocity);
        }
        foreach (BodyMove move in _moves)
        {
            if (WalkingBodies.ContainsKey(move.Body))
            {
                _runner.Store.Set(move.Body, _schema.Velocity, move.Velocity);
            }
        }
    }

    private bool PathHolds(EntityId walk, int agentType, PathProgress progress, bool isPartial)
    {
        if (_corners.Count == 0)
        {
            return false;
        }
        GroundSeen ground = GroundNow;
        bool isKnown = _runner.Store.TryGet(walk, _schema.Movement!.PathGround, out GroundSeen known);
        if (isKnown && known.Revision == ground.Revision && (!isPartial || known.Additions == ground.Additions))
        {
            return true;
        }
        // Where the ground has changed there may be a way to the goal by now.
        if (isPartial && isKnown)
        {
            return false;
        }
        ReadOnlySpan<NavigationPlace> left = CollectionsMarshal.AsSpan(_corners)[Math.Clamp(progress.NextCorner - 1, 0, _corners.Count - 1)..];
        // All who walk would look at all of their paths in the step in which a door shuts, so until their turn comes only the leg that they are on counts.
        if (left.Length > 2 && !_runner.TryTakeTurn(walk, _schema.Movement!.PathChecks))
        {
            return Navigator!.IsClear(agentType, left[..2]);
        }
        if (!Navigator!.IsClear(agentType, left))
        {
            return false;
        }
        _runner.Store.Set(walk, _schema.Movement!.PathGround, ground);
        return true;
    }

    private PathStatus FindPath(
        EntityId walk,
        Walk goals,
        WalkGoal? redirect,
        int agentType,
        NavigationPlace place,
        ref PathProgress progress,
        ref LocalPathProgress around,
        ref int? goal,
        ref bool isPartial)
    {
        using RentedList<NavigationPlace> places = new();
        FindGoals(walk, goals, redirect, places.List);
        PathRequest request = new()
        {
            AgentType = agentType,
            Start = place,
            Goals = CollectionsMarshal.AsSpan(places.List),
            Range = redirect?.Range ?? goals.Range,
            AllowNearestReachable = goals.AllowsPartialPath,
            SharedSearch = _sharedSearch,
        };
        PathResult result = Navigator!.FindPath(request, _newCorners);
        isPartial = result.Status == PathStatus.NearestReachable;
        if (result.Status == PathStatus.Found || isPartial)
        {
            goal = result.Goal;
            around = around with { IsOnWayAround = false };
            TakePath(walk, place, ref progress);
        }
        return isPartial ? PathStatus.Found : result.Status;
    }

    public PathStatus? FindWay(EntityId body, in NavigationPlace from, Walk walk, List<NavigationPlace> corners, out long visitedNodes)
    {
        visitedNodes = 0;
        corners.Clear();
        if (Navigator is null || !TryFindAgentType(body, out int agentType))
        {
            return null;
        }
        long before = Navigator.VisitedNodes;
        PathStatus status = Navigator.FindPath(new PathRequest { AgentType = agentType, Start = from, Goals = walk.Goals.ToArray(), Range = walk.Range }, corners).Status;
        visitedNodes = Navigator.VisitedNodes - before;
        corners.Insert(0, from);
        if (corners.Count > 1)
        {
            Navigator.AddHeights(agentType, corners);
        }
        return status;
    }

    public (long Revision, long Additions) GetRevisionOfNavigator() => Navigator is null ? default : (Navigator.Revision, Navigator.Additions);

    // A goal in a straight line on the ground needs no search, unless dear ground lies between. Only the nearest goal counts, since no walk to another one can be
    // shorter, so the path is the one that a search would find. It ends where it comes within range, as a searched one does.
    private bool TryWalkStraight(
        EntityId walk,
        Walk goals,
        WalkGoal? redirect,
        int agentType,
        NavigationPlace place,
        ref PathProgress progress,
        ref LocalPathProgress around,
        ref int? goal,
        ref bool isPartial)
    {
        using RentedList<NavigationPlace> places = new();
        FindGoals(walk, goals, redirect, places.List);
        int nearest = 0;
        NavigationPlace end = places.List[0];
        for (int index = 1; index < places.List.Count; index++)
        {
            NavigationPlace candidate = places.List[index];
            if (Vector3.DistanceSquared(place.Position, candidate.Position) < Vector3.DistanceSquared(place.Position, end.Position))
            {
                (nearest, end) = (index, candidate);
            }
        }
        if (!_decks!.AreOnSameGround(place, end))
        {
            return false;
        }
        _newCorners.Clear();
        _newCorners.Add(place);
        _newCorners.Add(end);
        float length = Vector3.Distance(place.Position, end.Position);
        if (!Navigator!.IsClear(agentType, CollectionsMarshal.AsSpan(_newCorners), out float cost)
            || cost - length > _schema.Movement!.Settings.SpareCostMeters)
        {
            return false;
        }
        float range = redirect?.Range ?? goals.Range;
        if (range > 0 && length <= range)
        {
            _newCorners.RemoveAt(1);
        }
        else if (range > 0)
        {
            _newCorners[1] = end with { Position = place.Position + ((end.Position - place.Position) * ((length - range) / length)) };
        }
        (goal, isPartial) = (nearest, false);
        around = around with { IsOnWayAround = false };
        TakePath(walk, place, ref progress);
        return true;
    }

    private void TakePath(EntityId walk, NavigationPlace place, ref PathProgress progress)
    {
        progress = PathFollowing.ContinueOnNewPath(
            progress, CollectionsMarshal.AsSpan(_corners), CollectionsMarshal.AsSpan(_newCorners), place.Position);
        _corners.Clear();
        _corners.AddRange(_newCorners);
        KeepCorners(walk, place);
        _runner.Store.Set(walk, _schema.Movement!.PathGround, GroundNow);
    }

    /// <summary>How often ground was opened or added since the world began, which the save keeps.</summary>
    public long Additions => GroundNow.Additions;

    private GroundSeen GroundNow
    {
        get
        {
            NoteGroundChanges();
            return _runner.Store.TryGet(_runner.World, _schema.Movement!.GroundChanges, out GroundSeen changes) ? changes : default;
        }
    }

    private GroundSeen GroundOfNavigator => Navigator is null ? default : new(Navigator.Revision, Navigator.Additions, Navigator.CostChanges);

    /// <summary>Takes the ground as it is for the one that the walks know. What is closed again after a load was closed before the save too.</summary>
    internal void TakeGroundAsSeen() => _navigatorSeen = GroundOfNavigator;

    /// <summary>Counts a change of the ground since it was last looked at, such as before the world is saved.</summary>
    internal void NoteGroundChanges()
    {
        if (Navigator is null || _schema.Movement is null || GroundOfNavigator == _navigatorSeen)
        {
            return;
        }
        StateKind<GroundSeen> kind = _schema.Movement.GroundChanges;
        GroundSeen changes = _runner.Store.TryGet(_runner.World, kind, out GroundSeen seen) ? seen : default;
        _runner.Store.Set(_runner.World, kind, new GroundSeen(
            changes.Revision + (Navigator.Revision == _navigatorSeen.Revision ? 0 : 1),
            changes.Additions + (Navigator.Additions == _navigatorSeen.Additions ? 0 : 1),
            changes.CostChanges + (Navigator.CostChanges == _navigatorSeen.CostChanges ? 0 : 1)));
        LearnTerrains();
        _navigatorSeen = GroundOfNavigator;
    }

    internal Refusal? CheckThatItCanWalk(RuleParameters parameters, EntityId body)
    {
        if (parameters is not Walk)
        {
            return null;
        }
        string? problem = Navigator is null ? "the world has no navigator"
            : !_runner.Store.Has(body, _schema.Place) || !_runner.Store.TryGet(body, _schema.Body, out CylinderShape shape) ? "it stands nowhere"
            : _schema.Movement!.FindAgentType(_runner.View, body, shape) < 0 ? "no kind of walker is as large"
            : null;
        return problem is null ? null : new Refusal(problem) { IsMistake = true };
    }

    /// <summary>Whether a walk has looked for a way around those who stand in front of it within <see cref="LocalPathPlanner.SecondsAfterFailure"/>, and found none.</summary>
    /// <param name="walk">The walk.</param>
    /// <param name="isStuck">Whether it has come no nearer in one wait and one push.</param>
    public bool FindsNoWay(EntityId walk, out bool isStuck)
    {
        BodyMovement movement = _schema.Movement!;
        WalkState state = _runner.Store.Get(walk, movement.Walk);
        isStuck = state.Progress.StalledSeconds >= movement.Settings.WaitSeconds + movement.Settings.ForceSeconds;
        return state.Around is { IsOnWayAround: false, SecondsToSearch: > 0 };
    }

    public bool TryGetWalk(EntityId body, out CurrentWalk walk)
    {
        walk = default;
        if (_schema.Movement is not { } movement)
        {
            return false;
        }
        _runner.ThrowIfAskedToChange(body, movement.Moves.Target);
        EntityId use = FindWalk(body, except: default);
        if (use == default)
        {
            return false;
        }
        var goals = (Walk)_runner.Store.Get(use, _schema.Rule).Parameters;
        WalkState state = _runner.Store.Get(use, movement.Walk);
        NavigationPlace? goal = state.Redirect is not null || goals.Goals.Count == 1 ? GoalOf(use, goals, state.Redirect, 0)
            : state.Goal is { } index ? GoalOf(use, goals, null, index)
            : null;
        float speed = GetMoveSpeed(use, state.Redirect?.Speed ?? goals.Speed, body);
        if (goals.ArrivesAt is { } arrivesAt && state is { MostSpeed: > 0 and var mostSpeed, Redirect: null, Progress.NextCorner: > 0 } && speed > 0 && _runner.Store.TryGet(body, _schema.Place, out NavigationPlace place))
        {
            speed = Math.Min(mostSpeed, SpeedFor(LengthLeft(use, state.Progress, place.Position), arrivesAt));
        }
        walk = new CurrentWalk(use, goal, speed)
        {
            WaitsFor = WaitsForRide(use, body) ? WalkWait.Ride : WalkWait.Nothing,
        };
        return true;
    }

    public bool TryGetEndOfPath(EntityId walk, out NavigationPlace end)
    {
        if (_schema.Movement is not { } movement || !_runner.Store.Has(walk, movement.Walk))
        {
            throw new ArgumentException($"{walk} is not a walk.", nameof(walk));
        }
        end = default;
        bool isFound = false;
        foreach (ListEntry<KeptPlace> corner in _runner.Store.Entries(walk, movement.Corners))
        {
            end = WhereNow(corner.Value);
            isFound = true;
        }
        return isFound;
    }

    public void GetPathAhead(EntityId walk, List<NavigationPlace> corners, bool withHeights = true)
    {
        if (_schema.Movement is not { } movement || !_runner.Store.TryGet(walk, movement.Walk, out WalkState state))
        {
            throw new ArgumentException($"{walk} is not a walk.", nameof(walk));
        }
        corners.Clear();
        EntityId body = _runner.OwnerOf(walk);
        if (Navigator is null || !_runner.Store.TryGet(body, _schema.Place, out NavigationPlace place))
        {
            return;
        }
        corners.Add(place);
        int index = 0;
        foreach (ListEntry<KeptPlace> corner in _runner.Store.Entries(walk, movement.Corners))
        {
            if (index++ >= state.Progress.NextCorner)
            {
                corners.Add(WhereNow(corner.Value));
            }
        }
        // Whoever is too large for the ground by now ends the walk in the next step.
        if (withHeights && corners.Count > 1 && TryFindAgentType(body, out int agentType))
        {
            Navigator.AddHeights(agentType, corners);
        }
        corners.RemoveAt(0);
    }

    public float GetCourse(EntityId body, float seconds, List<NavigationPlace> corners, bool withHeights)
    {
        corners.Clear();
        if (!_runner.Store.TryGet(body, _schema.Place, out NavigationPlace place))
        {
            return 0;
        }
        Vector3 velocity = _runner.GetVelocity(body);
        if (velocity != Vector3.Zero)
        {
            if (FindWalk(body, except: default) is var walk && walk != default && _runner.IsAwake(walk))
            {
                GetPathAhead(walk, corners, withHeights);
            }
            if (corners.Count == 0)
            {
                corners.Add(new NavigationPlace(place.Position + (velocity * seconds)));
            }
        }
        corners.Insert(0, place);
        return velocity.Length();
    }

    private float GetMoveSpeed(EntityId use, float given, EntityId body) => GetMoveSpeed(new MoveSpeed(body, use, given));

    public float GetMoveSpeed(in MoveSpeed question)
    {
        BodyMovement movement = _schema.Movement ?? throw new InvalidOperationException("Nobody walks in this game.");
        double speed = _runner.View.Get(movement.Speed, question);
        if (movement.Terrains is { } terrains
            && Navigator is not null
            && GetHoverHeight(question.Of) == 0
            && _runner.Store.TryGet(question.Of, _schema.Place, out NavigationPlace place)
            && Navigator.GetTerrain(place) is { } terrain)
        {
            speed *= Math.Max(0, _runner.View.Get(terrains.Speed, new TerrainSpeed(question.Of, IdOfTerrain(terrain))));
        }
        return float.IsFinite((float)speed)
            ? Math.Max(0, (float)speed)
            : throw new InvalidOperationException($"{question.Of} cannot walk {speed} metres per second.");
    }

    /// <summary>How far above the ground a <see cref="Hover"/> keeps somebody, or 0.</summary>
    [NoAllocation]
    public float GetHoverHeight(EntityId body)
    {
        if (_schema.Movement is not { } movement)
        {
            return 0;
        }
        float height = 0;
        foreach (float claimed in _runner.ClaimValuesOn(body, movement.Hovering))
        {
            height = Math.Max(height, claimed);
        }
        return height > 0 && _runner.ConditionOf(body) == LifeCondition.Up ? height : 0;
    }

    private DefinitionId IdOfTerrain(string name)
    {
        if (!_terrains.ContainsKey(name))
        {
            LearnTerrains();
        }
        return _terrains[name];
    }

    // Content is loaded before the ground, so a name without a record shows only here.
    [IgnoreAllocation]
    private void LearnTerrains()
    {
        if (_schema.Movement?.Terrains is not { } terrains || Navigator is null)
        {
            return;
        }
        foreach (string name in Navigator.Terrains)
        {
            DefinitionId id = new(name);
            _terrains[name] = terrains.Has(id)
                ? id
                : throw new InvalidOperationException($"The ground has the terrain '{name}', and content has none of that name.");
            Navigator.SetTerrainCost(name, terrains.GetPathCost(id));
        }
    }

    // The walk of a body, also one that sleeps.
    private EntityId FindWalk(EntityId body, EntityId except)
    {
        if (_runner.OwnerRules.Of(body) is not { } uses)
        {
            return default;
        }
        foreach (EntityId use in uses)
        {
            if (use != except && _runner.Exists(use) && IsWalk(use))
            {
                return use;
            }
        }
        return default;
    }

    /// <summary>Lets a walk look for its way anew, because its body was carried off the path or stands on other ground now.</summary>
    public void ForgetPath(EntityId body)
    {
        if (_schema.Movement is not { } movement || FindWalk(body, except: default) is var walk && walk == default)
        {
            return;
        }
        _runner.Store.ReplaceAll(walk, movement.Corners, []);
        _runner.Store.Clear(walk, movement.AroundMovable);
        _runner.Store.Clear(walk, movement.LeadsOffDeck);
        WalkState state = _runner.Store.Get(walk, movement.Walk);
        _runner.Store.Set(walk, movement.Walk, new WalkState(default, default, Goal: null, state.Result, IsPartial: false, state.MostSpeed, state.Redirect));
    }

    /// <summary>Ends what moves a body, such as because it was put somewhere, except the rule that asked for that.</summary>
    public void EndMoversOf(EntityId body)
    {
        if (_schema.Movement is not { } movement)
        {
            return;
        }
        // A walk whose body is held has set its claim aside, and has to end too.
        List<EntityId> claims = _runner.ListSources(body, movement.Moves.Target);
        foreach (EntityId claim in claims)
        {
            if (_runner.Store.TryGetTarget(claim, _schema.ClaimOf, out EntityId mover) && mover != _runner.OnBehalfOf)
            {
                if (IsWalk(mover))
                {
                    SetResult(mover, WalkResult.Put);
                }
                _runner.Ask(new RuleRequest(RuleRequestKind.End, mover, mover) { Reason = EndReason.Cancelled });
            }
        }
        _runner.ReturnList(claims);
    }

    internal StepRules? MoversLike(EntityId use) => _runner.Store.Get(use, _schema.Rule).Declaration.Rule switch
    {
        WalkRule => _walks,
        SteerRule => _steers,
        FlingRule or JumpRule or AloftRule => _runner.Flights,
        FaceRule => _faces,
        _ => null,
    };

    private bool IsWalk(EntityId use) => _runner.Store.Get(use, _schema.Rule).Declaration.Rule is WalkRule;

    internal void ForgetWalk(EntityId use, EndReason reason)
    {
        if (IsWalk(use))
        {
            EntityId body = _runner.OwnerOf(use);
            EntityId newWalk = reason == EndReason.Replaced ? FindWalk(body, except: use) : default;
            if (reason == EndReason.Replaced && newWalk == default)
            {
                SetResult(use, WalkResult.Taken);
            }
            _runner.Ask(new RuleRequest(RuleRequestKind.TellWalkEnded, body, use) { NewWalk = newWalk });
        }
    }

    private void SetResult(EntityId walk, WalkResult result)
    {
        StateKind<WalkState> kind = _schema.Movement!.Walk;
        _runner.Store.Set(walk, kind, _runner.Store.Get(walk, kind) with { Result = result });
    }

    internal void LandWalkBegan(in RuleRequest request)
    {
        _runner.Landing.Begin(WalkRule.Name);
        _runner.Landing.AddTarget(request.Entity);
        _runner.TellWhoeverTakesPart(request.Entity, new WalkBegan(request.Entity, request.Asker));
    }

    internal void LandWalkEnded(in RuleRequest request)
    {
        WalkState state = _runner.Store.Get(request.Asker, _schema.Movement!.Walk);
        WalkResult result = state.Result ?? (request.NewWalk == default ? WalkResult.Cancelled : WalkResult.Replaced);
        _runner.Landing.Begin(WalkRule.Name);
        _runner.Landing.AddTarget(request.Entity);
        _runner.TellWhoeverTakesPart(request.Entity, new WalkEnded(request.Entity, request.Asker, result, request.NewWalk) { MostSpeed = state.MostSpeed });
    }
}
