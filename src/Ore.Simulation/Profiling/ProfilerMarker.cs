// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Profiling;

/// <summary>A part of the step that records its calls, time and allocations while <see cref="StepProfiler.Enabled"/>. Get it from
/// <see cref="StepProfiler.Register"/> when setting up; the default marker records nothing.</summary>
public readonly record struct ProfilerMarker
{
    private readonly StepProfiler? _profiler;
    private readonly int _part;

    internal ProfilerMarker(StepProfiler profiler, int part)
    {
        _profiler = profiler;
        _part = part;
    }

    /// <summary>Adds to what the part says about its search, as <see cref="PartReading.Examined"/> and
    /// <see cref="PartReading.Matched"/>. Nothing happens while the profiler is off.</summary>
    public void Count(long examined, long matched)
    {
        if (_profiler is { Enabled: true } profiler)
        {
            profiler.Count(_part, examined, matched);
        }
    }

    /// <summary>Starts timing. Dispose the scope, usually with <c>using</c>, when the part is over. It costs a branch while the profiler
    /// is off.</summary>
    public ProfilerScope Begin() => _profiler is { Enabled: true } profiler ? profiler.Begin(_part) : default;
}

/// <summary>The time that a part is running. Disposing it ends the part.</summary>
public readonly ref struct ProfilerScope
{
    private readonly StepProfiler? _profiler;

    internal ProfilerScope(StepProfiler profiler) => _profiler = profiler;

    /// <summary>Ends the part.</summary>
    public void Dispose() => _profiler?.End();
}
