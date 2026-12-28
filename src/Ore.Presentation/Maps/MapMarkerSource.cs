// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Exploration;

namespace Ore.Presentation.Maps;

/// <summary>Finds one sort of markers for <see cref="MapMarkers"/>. It reads the world between steps and changes nothing. A game adds its own by deriving from it.</summary>
/// <param name="name">What it is called, unlike the other sources of a map.</param>
public abstract class MapMarkerSource(string name)
{
    /// <summary>What it is called.</summary>
    public string Name { get; } = name;

    /// <summary>To which degree the ground of a marker must have been uncovered, as <see cref="ExploredRegions.GetDegree"/> says. At 0, which it is at first, unexplored ground shows markers too.</summary>
    public float LeastExplored { get; init; }

    /// <summary>Adds the markers. What is hidden or away is for the source to leave out.</summary>
    /// <param name="world">The world after a step.</param>
    /// <param name="focus">What the map looks at.</param>
    /// <param name="markers">Where to add them. It may have those of other sources.</param>
    public abstract void AddMarkers(WorldView world, in MapFocus focus, List<MapMarker> markers);
}
