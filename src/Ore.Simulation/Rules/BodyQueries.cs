// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Profiling;

namespace Ore.Simulation.Rules;

/// <summary>The parts for the searches in the places of the bodies, one for each place in the code that asks.</summary>
internal sealed class BodyQueries(StepProfiler profiler)
{
    public ProfilerMarker FindNear { get; } = profiler.Register(PartGroup.Query, "Bodies.FindNear");

    public ProfilerMarker FindTouching { get; } = profiler.Register(PartGroup.Query, "Bodies.FindTouching");

    public ProfilerMarker CollectOccupied { get; } = profiler.Register(PartGroup.Query, "Bodies.CollectOccupied");

    public ProfilerMarker FindNeighbors { get; } = profiler.Register(PartGroup.Query, "Bodies.FindNeighbors");

    public ProfilerMarker FindItemsNear { get; } = profiler.Register(PartGroup.Query, "Bodies.FindItemsNear");

    public ProfilerMarker FindCrossings { get; } = profiler.Register(PartGroup.Query, "Bodies.FindCrossings");

    public ProfilerMarker TryFindTouch { get; } = profiler.Register(PartGroup.Query, "Bodies.TryFindTouch");
}
