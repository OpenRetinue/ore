// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Profiling;

/// <summary>What a <see cref="StepProfiler"/> recorded since it was switched on or reset.</summary>
/// <param name="Steps">How many steps were recorded.</param>
/// <param name="Parts">All parts that ran at least once, in the order they were registered.</param>
/// <param name="NestingExceeded">Whether parts ran inside each other more deeply than <see cref="StepProfiler.MostNesting"/>. What ran
/// deeper is counted at the part that had the limit.</param>
public sealed record StepReport(long Steps, IReadOnlyList<PartReading> Parts, bool NestingExceeded)
{
    /// <summary>What the numbers mean. Bytes are what the thread that steps allocated, so work that runs on other threads is not in
    /// them; time is wall-clock time of that thread.</summary>
    public string Summary =>
        $"{Steps} steps. Time is wall-clock time and bytes are what the stepping thread allocated, so what runs on other threads is not counted. "
        + "Elapsed includes the parts inside a part, self does not. "
        + $"A marker takes about {StepProfiler.MarkerCostNanoseconds:0} ns, which is in the time of every part, so a part that is as short says little."
        + (NestingExceeded ? " Parts were nested deeper than " + StepProfiler.MostNesting + ", so some are counted at an outer part." : "");
}
