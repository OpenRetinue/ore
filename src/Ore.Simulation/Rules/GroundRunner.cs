// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation.Movement;
using Ore.Simulation.Profiling;

namespace Ore.Simulation.Rules;

/// <summary>The bodies on the ground of a world: where they are, how they move, turn, make room and block the way. It holds the navigator
/// and the solid ground.</summary>
internal sealed partial class GroundRunner
{
    private readonly RuleRunner _runner;
    private readonly RuleSchema _schema;
    private GroundSeen _navigatorSeen;
    private readonly Dictionary<string, DefinitionId> _terrains = new(StringComparer.Ordinal);

    // Counts the walkers that wanted a path against those that searched, since the work of the searches in a step is bounded.
    private readonly ProfilerMarker _pathQueue;

    public GroundRunner(RuleRunner runner, RuleSchema schema, INavigator? navigator, IAvoidance? avoidance, WorldPhysics? physics)
    {
        (_runner, _schema) = (runner, schema);
        ISolidGround? ground = physics?.Ground;
        Bodies = new BroadPhase(physics?.SpatialIndexes?.CreateIndex());
        _apart = new BroadPhase(physics?.SpatialIndexes?.CreateIndex());
        StepProfiler profiler = runner.Profiler;
        _solidPieces = new SolidPieces(ground);
        Ground = ground;
        _decks = navigator is null ? null : new GroundWithDecks(navigator, runner, schema);
        _closed = new ClosedWays(navigator, _decks, ground as SolidObstacles);
        Navigator = _decks is null ? null : new ProfiledNavigator(_decks, profiler);
        _avoidance = avoidance is null ? null : new ProfiledAvoidance(avoidance, profiler);
        _planner = Navigator is null ? null : new LocalPathPlanner(Navigator);
        AgentTypes = navigator is null ? [] : schema.Movement?.AddTo(navigator) ?? [];
        LearnTerrains();
        TakeGroundAsSeen();
        Queries = new BodyQueries(profiler);
        _pathQueue = profiler.Register(PartGroup.Query, "Ground.PathQueue");
    }

    /// <summary>The markers of the searches in the bodies.</summary>
    public BodyQueries Queries { get; }

    public ISolidGround? Ground { get; }
}
