// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;

namespace Ore.Simulation.Profiling;

/// <summary>Passes the questions to the navigator and records each kind as a part of its own.</summary>
internal sealed class ProfiledNavigator : INavigator
{
    private readonly INavigator _navigator;
    private readonly ProfilerMarker _locate;
    private readonly ProfilerMarker _getTerrain;
    private readonly ProfilerMarker _canStand;
    private readonly ProfilerMarker _isOpen;
    private readonly ProfilerMarker _canReach;
    private readonly ProfilerMarker _findNearestReachable;
    private readonly ProfilerMarker _findNearestGround;
    private readonly ProfilerMarker _findGroundBelow;
    private readonly ProfilerMarker _findPath;
    private readonly ProfilerMarker _isClear;
    private readonly ProfilerMarker _addHeights;
    private readonly ProfilerMarker _moveAlong;
    private readonly ProfilerMarker _findEdges;

    public ProfiledNavigator(INavigator navigator, StepProfiler profiler)
    {
        _navigator = navigator;
        _locate = profiler.Register(PartGroup.Query, "Navigator.TryLocate");
        _getTerrain = profiler.Register(PartGroup.Query, "Navigator.GetTerrain");
        _canStand = profiler.Register(PartGroup.Query, "Navigator.CanStand");
        _isOpen = profiler.Register(PartGroup.Query, "Navigator.IsOpen");
        _canReach = profiler.Register(PartGroup.Query, "Navigator.CanReach");
        _findNearestReachable = profiler.Register(PartGroup.Query, "Navigator.TryFindNearestReachable");
        _findNearestGround = profiler.Register(PartGroup.Query, "Navigator.TryFindNearestGround");
        _findGroundBelow = profiler.Register(PartGroup.Query, "Navigator.TryFindGroundBelow");
        _findPath = profiler.Register(PartGroup.Query, "Navigator.FindPath");
        _isClear = profiler.Register(PartGroup.Query, "Navigator.IsClear");
        _addHeights = profiler.Register(PartGroup.Query, "Navigator.AddHeights");
        _moveAlong = profiler.Register(PartGroup.Query, "Navigator.MoveAlong");
        _findEdges = profiler.Register(PartGroup.Query, "Navigator.FindEdges");
    }

    public long Revision => _navigator.Revision;

    public long Additions => _navigator.Additions;

    public long CostChanges => _navigator.CostChanges;

    public long VisitedNodes => _navigator.VisitedNodes;

    public IReadOnlyCollection<string> Pieces => _navigator.Pieces;

    public IReadOnlyCollection<string> Terrains => _navigator.Terrains;

    public void SetTerrainCost(string terrain, float cost) => _navigator.SetTerrainCost(terrain, cost);

    public bool IsLoaded(Vector3 point) => _navigator.IsLoaded(point);

    public int AddAgentType(NavigationAgentType agentType) => _navigator.AddAgentType(agentType);

    public bool TryLocate(int agentType, NavigationPlace place, out NavigationPlace ground)
    {
        using ProfilerScope scope = _locate.Begin();
        return _navigator.TryLocate(agentType, place, out ground);
    }

    public string? GetTerrain(NavigationPlace place)
    {
        using ProfilerScope scope = _getTerrain.Begin();
        return _navigator.GetTerrain(place);
    }

    public bool CanStand(int agentType, NavigationPlace place, float radius)
    {
        using ProfilerScope scope = _canStand.Begin();
        return _navigator.CanStand(agentType, place, radius);
    }

    public bool IsOpen(int agentType, NavigationPlace place, float radius)
    {
        using ProfilerScope scope = _isOpen.Begin();
        return _navigator.IsOpen(agentType, place, radius);
    }

    public bool CanReach(int agentType, NavigationPlace start, NavigationPlace goal, float range)
    {
        using ProfilerScope scope = _canReach.Begin();
        return _navigator.CanReach(agentType, start, goal, range);
    }

    public bool TryFindNearestReachable(int agentType, NavigationPlace start, NavigationPlace wanted, float within, out NavigationPlace found)
    {
        using ProfilerScope scope = _findNearestReachable.Begin();
        return _navigator.TryFindNearestReachable(agentType, start, wanted, within, out found);
    }

    public bool TryFindNearestGround(int agentType, NavigationPlace wanted, float within, out NavigationPlace found)
    {
        using ProfilerScope scope = _findNearestGround.Begin();
        return _navigator.TryFindNearestGround(agentType, wanted, within, out found);
    }

    public bool TryFindGroundBelow(int agentType, NavigationPlace place, float depth, out NavigationPlace ground)
    {
        using ProfilerScope scope = _findGroundBelow.Begin();
        return _navigator.TryFindGroundBelow(agentType, place, depth, out ground);
    }

    public long FindSharedGoal(int agentType, NavigationPlace goal, float range)
    {
        using ProfilerScope scope = _findPath.Begin();
        return _navigator.FindSharedGoal(agentType, goal, range);
    }

    public ISharedPathSearch? BeginSharedSearch(int agentType, long goal) => _navigator.BeginSharedSearch(agentType, goal);

    public PathResult FindPath(in PathRequest request, List<NavigationPlace> corners)
    {
        using ProfilerScope scope = _findPath.Begin();
        return _navigator.FindPath(request, corners);
    }

    public bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners)
    {
        using ProfilerScope scope = _isClear.Begin();
        return _navigator.IsClear(agentType, corners);
    }

    public bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners, out float cost)
    {
        using ProfilerScope scope = _isClear.Begin();
        return _navigator.IsClear(agentType, corners, out cost);
    }

    public void AddHeights(int agentType, List<NavigationPlace> corners)
    {
        using ProfilerScope scope = _addHeights.Begin();
        _navigator.AddHeights(agentType, corners);
    }

    public NavigationPlace MoveAlong(int agentType, NavigationPlace start, Vector3 target)
    {
        using ProfilerScope scope = _moveAlong.Begin();
        return _navigator.MoveAlong(agentType, start, target);
    }

    public int FindEdges(int agentType, NavigationPlace place, float radius, Span<GroundEdge> edges)
    {
        using ProfilerScope scope = _findEdges.Begin();
        return _navigator.FindEdges(agentType, place, radius, edges);
    }

    // Nothing in a step asks for it.
    public void FindLines(Vector3 middle, float radius, List<GroundLine> found) => _navigator.FindLines(middle, radius, found);

    public bool SetObstacle(ulong key, in NavigationObstacle obstacle) => _navigator.SetObstacle(key, obstacle);

    public bool RemoveObstacle(ulong key) => _navigator.RemoveObstacle(key);

    public void SetClosed(ulong key, bool closed) => _navigator.SetClosed(key, closed);

    public DeckGround? FindDeck(ulong key) => _navigator.FindDeck(key);

    public INavigator? MakeDeck(ulong shape) => _navigator.MakeDeck(shape);
}

/// <summary>Passes the question of how walkers pass each other to the avoidance and records it as a part of its own.</summary>
internal sealed class ProfiledAvoidance(IAvoidance avoidance, StepProfiler profiler) : IAvoidance
{
    private readonly ProfilerMarker _propose = profiler.Register(PartGroup.Query, "Avoidance.ProposeVelocity");

    public int MostNeighbors => avoidance.MostNeighbors;

    public Vector3 ProposeVelocity(
        in AvoidanceAgent walker,
        ReadOnlySpan<AvoidanceAgent> neighbors,
        ReadOnlySpan<GroundEdge> edges,
        float maxSpeed,
        bool forcesItsWay)
    {
        using ProfilerScope scope = _propose.Begin();
        return avoidance.ProposeVelocity(walker, neighbors, edges, maxSpeed, forcesItsWay);
    }
}
