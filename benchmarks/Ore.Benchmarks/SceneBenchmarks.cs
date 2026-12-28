// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using BenchmarkDotNet.Attributes;
using Ore.Benchmarks.Scenes;

namespace Ore.Benchmarks;

/// <summary>One step of each scene, with what it needs between the steps given before each.</summary>
[MemoryDiagnoser]
[Config(typeof(StepDistributionConfig))]
public class SceneBenchmarks
{
    private IScene _scene = null!;

    [Params("Battle", "Movers", "Wounds", "Company", "Camp", "Regions", "Spells")]
    public string Name { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        SceneKind kind = SceneList.All.Single(scene => scene.Name == Name);
        _scene = kind.Create(kind.People, 1);
    }

    [IterationSetup]
    public void Replenish() => _scene.Replenish();

    [GlobalCleanup]
    public void Cleanup() => _scene.Dispose();

    [Benchmark]
    public void Step() => _scene.World.Step();
}
