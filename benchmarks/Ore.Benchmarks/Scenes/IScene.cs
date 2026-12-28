// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;

namespace Ore.Benchmarks.Scenes;

/// <summary>A world that goes on in a steady loop, for the step profiler, the gate and the benchmarks.</summary>
public interface IScene : IDisposable
{
    World World { get; }

    /// <summary>Gives the world what it needs to go on, such as new orders. Call it between steps.</summary>
    void Replenish();
}
