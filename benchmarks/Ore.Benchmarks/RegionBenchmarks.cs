// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using BenchmarkDotNet.Attributes;
using Ore.Benchmarks.Scenes;

namespace Ore.Benchmarks;

/// <summary>What the regions do between two steps of their scene, which the benchmarks of a step do not measure.</summary>
[MemoryDiagnoser]
[Config(typeof(StepDistributionConfig))]
public class RegionBenchmarks
{
    private Regions _scene = null!;

    /// <summary>How many things the levels place in each of the four regions. With many, sources also reach far, as in a large game.</summary>
    [Params(4, 50)]
    public int Posts { get; set; }

    [GlobalSetup]
    public void Setup() => _scene = Regions.Create(40, seed: 1, Posts, reach: Posts > 4 ? 30 : 6);

    [IterationSetup]
    public void Step()
    {
        _scene.GiveOrders();
        _scene.World.Step();
        _scene.World.Land();
        _scene.World.Events.Deliver();
    }

    [GlobalCleanup]
    public void Cleanup() => _scene.Dispose();

    [Benchmark]
    public void Update() => _scene.UpdateRegions();
}
