// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Engines;
using BenchmarkDotNet.Jobs;
using Perfolizer.Mathematics.OutlierDetection;

namespace Ore.Benchmarks;

/// <summary>Measures one step of a warmed world per iteration and keeps every measurement, so that a benchmark reports the
/// median, the 95th percentile and the worst step, with the bytes allocated per step.</summary>
/// <remarks>A hitch is what these look for, so no outlier is removed.</remarks>
public sealed class StepDistributionConfig : ManualConfig
{
    /// <summary>How many steps are measured. A scene that turns should turn within them.</summary>
    public const int Steps = 6000;

    /// <summary>How many steps run before the measured ones: long enough for tiered compilation to have optimised every
    /// method of the step.</summary>
    public const int WarmUpSteps = 3000;

    public StepDistributionConfig()
    {
        // Tiered compilation promotes methods in the background some time after their first calls. Without warm-up steps
        // of its own, the first measured steps run unoptimised code and one recompiles, which shows as a worst step of
        // several milliseconds that steady running never has.
        AddJob(Job.Default.WithStrategy(RunStrategy.Monitoring).WithLaunchCount(1).WithWarmupCount(WarmUpSteps)
            .WithIterationCount(Steps).WithInvocationCount(1).WithUnrollFactor(1).WithOutlierMode(OutlierMode.DontRemove));
        AddColumn(StatisticColumn.Median, StatisticColumn.P95, StatisticColumn.Max);
    }
}
