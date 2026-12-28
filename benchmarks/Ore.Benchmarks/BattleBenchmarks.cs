// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using BenchmarkDotNet.Attributes;
using Ore.Benchmarks.Scenes;

namespace Ore.Benchmarks;

/// <summary>One step of a battle that goes on, with the fallen replaced between the steps.</summary>
[MemoryDiagnoser]
[Config(typeof(StepDistributionConfig))]
public class BattleBenchmarks
{
    private Battle _battle = null!;

    [Params(200, 600)]
    public int People { get; set; }

    [GlobalSetup]
    public void Setup() => _battle = Battle.Create(People / 2);

    [IterationSetup]
    public void Replenish() => _battle.Replenish();

    [GlobalCleanup]
    public void Cleanup() => _battle.Dispose();

    [Benchmark]
    public void Step() => _battle.World.Step();
}
