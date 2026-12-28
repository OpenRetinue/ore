// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using BenchmarkDotNet.Attributes;
using Ore.Benchmarks.Scenes;

namespace Ore.Benchmarks;

/// <summary>What volumes with <c>things:affects</c> cost in a step, empty and with four people in each, against the same people without them.</summary>
[MemoryDiagnoser]
[Config(typeof(StepDistributionConfig))]
public class FireBenchmarks
{
    private Fires _scene = null!;

    [Params(0, 50)]
    public int Volumes { get; set; }

    [Params(0, 200)]
    public int People { get; set; }

    [GlobalSetup]
    public void Setup() => _scene = Fires.Create(People, seed: 1, Volumes);

    [IterationSetup]
    public void Replenish() => _scene.Replenish();

    [GlobalCleanup]
    public void Cleanup() => _scene.Dispose();

    [Benchmark]
    public void Step() => _scene.World.Step();
}
