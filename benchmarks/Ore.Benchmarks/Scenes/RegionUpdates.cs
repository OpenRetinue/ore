// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Regions;

namespace Ore.Benchmarks.Scenes;

/// <summary>Updates the regions of a scene as a host does between steps, and says what the last update allocated.</summary>
public sealed class RegionUpdates
{
    private int _removed;

    /// <summary>What the last update allocated on this thread.</summary>
    public long LastBytes { get; private set; }

    /// <summary>Whether the last update has removed anybody or anything.</summary>
    public bool LastHasRemoved { get; private set; }

    /// <summary>The options with which this knows what is removed.</summary>
    public RegionOptions Watch(RegionOptions options) => options with { Departing = (_, _) => _removed++ };

    public void Run(WorldRegions regions)
    {
        int removed = _removed;
        long before = GC.GetAllocatedBytesForCurrentThread();
        regions.Update();
        LastBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        LastHasRemoved = _removed != removed;
    }
}
