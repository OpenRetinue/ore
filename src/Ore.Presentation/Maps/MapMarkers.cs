// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Exploration;

namespace Ore.Presentation.Maps;

/// <summary>Collects what a map shows. It changes nothing, and once warm it allocates nothing, so ask in each frame.</summary>
public sealed class MapMarkers
{
    private readonly MapMarkerSource[] _sources;
    private readonly ExploredRegions? _explored;

    /// <summary>Makes a map of its sources.</summary>
    /// <param name="sources">The sources. The markers come in their order.</param>
    /// <param name="explored">Which ground was seen. A source with a <see cref="MapMarkerSource.LeastExplored"/> needs it.</param>
    /// <exception cref="ArgumentException">Two sources have one name, or one needs to know what was seen.</exception>
    public MapMarkers(IEnumerable<MapMarkerSource> sources, ExploredRegions? explored = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        (_sources, _explored) = ([.. sources], explored);
        if (_sources.DistinctBy(static source => source.Name).Count() < _sources.Length)
        {
            throw new ArgumentException("Two sources have the same name, so their markers could not be told apart.", nameof(sources));
        }
        if (explored is null && _sources.FirstOrDefault(static source => source.LeastExplored > 0) is { } needing)
        {
            throw new ArgumentException($"The source '{needing.Name}' shows only explored ground, so the map needs to know which that is.", nameof(explored));
        }
    }

    /// <summary>Finds the markers.</summary>
    /// <param name="world">The world after a step.</param>
    /// <param name="focus">What the map looks at.</param>
    /// <param name="found">Gets the markers in place of what it has.</param>
    public void Find(WorldView world, in MapFocus focus, List<MapMarker> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        foreach (MapMarkerSource source in _sources)
        {
            int first = found.Count;
            source.AddMarkers(world, focus, found);
            if (source.LeastExplored > 0)
            {
                LeaveOutUnexplored(world, source.LeastExplored, first, found);
            }
        }
    }

    private void LeaveOutUnexplored(WorldView world, float least, int first, List<MapMarker> found)
    {
        int kept = first;
        for (int index = first; index < found.Count; index++)
        {
            if (_explored!.GetDegree(world, found[index].At) >= least)
            {
                found[kept++] = found[index];
            }
        }
        found.RemoveRange(kept, found.Count - kept);
    }
}
