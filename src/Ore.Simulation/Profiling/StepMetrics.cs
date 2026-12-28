// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.Metrics;

namespace Ore.Simulation.Profiling;

/// <summary>Lets tools such as dotnet-counters and OpenTelemetry read what the profilers of the worlds recorded. The instruments are
/// observable: their callbacks run when a tool asks, on its thread, so the step is not slowed by them.</summary>
internal static class StepMetrics
{
    /// <summary>The name of the meter that holds the instruments.</summary>
    public const string MeterName = "Ore.Simulation";

    private static readonly Lock Gate = new();
    private static readonly List<WeakReference<StepProfiler>> Profilers = [];
    private static readonly Meter Meter = new(MeterName);

    static StepMetrics()
    {
        Meter.CreateObservableCounter<long>("ore.step.part.calls", () => Measure(static part => part.Calls), "{call}", "How often a part of the step ran.");
        Meter.CreateObservableCounter<double>(
            "ore.step.part.duration",
            () => Measure(static part => part.SelfElapsed.TotalSeconds),
            "s",
            "The time a part of the step took, without the parts inside it.");
        Meter.CreateObservableCounter<long>(
            "ore.step.part.allocated",
            () => Measure(static part => part.SelfAllocatedBytes),
            "By",
            "What a part of the step allocated on the stepping thread, without the parts inside it.");
    }

    public static void Watch(StepProfiler profiler)
    {
        lock (Gate)
        {
            foreach (WeakReference<StepProfiler> known in Profilers)
            {
                if (known.TryGetTarget(out StepProfiler? other) && other == profiler)
                {
                    return;
                }
            }
            Profilers.Add(new WeakReference<StepProfiler>(profiler));
        }
    }

    private static List<Measurement<T>> Measure<T>(Func<PartReading, T> value)
        where T : struct
    {
        List<Measurement<T>> found = [];
        List<PartReading> readings = [];
        lock (Gate)
        {
            Profilers.RemoveAll(static known => !known.TryGetTarget(out _));
            foreach (WeakReference<StepProfiler> known in Profilers)
            {
                if (!known.TryGetTarget(out StepProfiler? profiler))
                {
                    continue;
                }
                readings.Clear();
                profiler.ReadAll(readings);
                foreach (PartReading part in readings)
                {
                    found.Add(new Measurement<T>(
                        value(part),
                        new KeyValuePair<string, object?>("world", profiler.Id),
                        new KeyValuePair<string, object?>("group", part.Group.ToString()),
                        new KeyValuePair<string, object?>("part", part.Name)));
                }
            }
        }
        return found;
    }
}
