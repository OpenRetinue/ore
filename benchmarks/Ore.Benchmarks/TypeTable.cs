// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Globalization;
using Ore.Benchmarks.Scenes;

namespace Ore.Benchmarks;

/// <summary>Prints which types a step of a scene allocates, from the samples of the runtime: about one for each 100 kB, whatever its type.</summary>
internal sealed class TypeTable : EventListener
{
    private const int WarmSteps = 1000;
    private const int MeasuredSteps = 6000;
    private const int MostRows = 30;
    private const EventKeywords AllocationSampling = (EventKeywords)0x80000000000;

    private readonly ConcurrentQueue<(long Thread, string Type, ulong Size)> _samples = new();

    public static void Print(string name)
    {
        SceneKind kind = SceneList.All.FirstOrDefault(kind => kind.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"There is no scene '{name}'.", nameof(name));
        using IScene scene = kind.Create(kind.People, 1);
        Play(scene, WarmSteps);
        using TypeTable table = new();
        long before = GC.GetAllocatedBytesForCurrentThread();
        Play(scene, MeasuredSteps);
        double bytes = (double)(GC.GetAllocatedBytesForCurrentThread() - before) / MeasuredSteps;
        // The runtime hands the samples over a little later.
        Thread.Sleep(500);
        // The others are of the thread that hands them over.
        (long Thread, string Type, ulong Size)[] samples = table._samples.GroupBy(static sample => sample.Thread).MaxBy(static thread => thread.Count())?.ToArray() ?? [];

        Console.WriteLine();
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Types that a step of {kind.Name} with {kind.People} people allocates, with what the scene adds between steps: {bytes:N0} bytes a step"));
        Console.WriteLine($"The rows are estimates from {samples.Length} samples in {MeasuredSteps} steps. One of few bytes is inexact or missing.");
        Console.WriteLine($"{"Bytes",10} {"Size",7} Type");
        foreach (var type in samples.GroupBy(static sample => (sample.Type, sample.Size)).OrderByDescending(static type => type.Count()).Take(MostRows))
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{bytes * type.Count() / samples.Length,10:N0} {type.Key.Size,7:N0} {type.Key.Type}"));
        }
    }

    protected override void OnEventSourceCreated(EventSource eventSource)
    {
        if (eventSource.Name == "Microsoft-Windows-DotNETRuntime")
        {
            EnableEvents(eventSource, EventLevel.Informational, AllocationSampling);
        }
    }

    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        if (eventData.EventName?.StartsWith("AllocationSampled", StringComparison.Ordinal) == true)
        {
            _samples.Enqueue((eventData.OSThreadId, (string)eventData.Payload![3]!, (ulong)eventData.Payload[5]!));
        }
    }

    private static void Play(IScene scene, int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            scene.World.Step();
            scene.Replenish();
        }
    }
}
