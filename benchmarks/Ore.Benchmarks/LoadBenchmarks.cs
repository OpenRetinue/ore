// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
using BenchmarkDotNet.Attributes;
using Ore.Content;
using Ore.Simulation.Rules;

namespace Ore.Benchmarks;

/// <summary>What it takes to load and check the content of a large game.</summary>
[MemoryDiagnoser]
[SimpleJob(launchCount: 1, warmupCount: 2, iterationCount: 5)]
public class LoadBenchmarks
{
    private IContentFiles _files = null!;

    [GlobalSetup]
    public void Setup() => _files = LargeContent.Make();

    [Benchmark]
    public RuleSchema Build() => LargeContent.Build(_files);
}
