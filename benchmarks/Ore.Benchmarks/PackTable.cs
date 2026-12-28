// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Globalization;
using Ore.Benchmarks.Scenes;
using Ore.Simulation.Formations;
using Ore.Simulation.Stances;

namespace Ore.Benchmarks;

/// <summary>Prints what packs cost that choose their stance and face the enemy, and what those cost who look for a pack, without the profiler.</summary>
internal static class PackTable
{
    private const int WarmSteps = 1000;
    private const int MeasuredSteps = 2000;
    private const int Rounds = 5;

    private readonly record struct Row(double Mean, double Slow, long Bytes, int InPacks, int Stances, int Turns);

    public static void Print()
    {
        PackKind[] kinds = Enum.GetValues<PackKind>();
        Row[][] rows = [.. kinds.Select(static _ => new Row[Rounds])];
        // In turn, so that a slow moment of the machine meets all.
        for (int round = 0; round < Rounds; round++)
        {
            for (int kind = 0; kind < kinds.Length; kind++)
            {
                rows[kind][round] = Measure(kinds[kind]);
            }
        }
        Console.WriteLine($"120 wolves in 20 camps, {MeasuredSteps} steps, the median of {Rounds} runs");
        Console.WriteLine($"{"Wolves",-14} {"ms a step",10} {"fastest",10} {"99 of 100",10} {"Bytes",10} {"In packs",9} {"Stances",8} {"Turns",6}");
        for (int kind = 0; kind < kinds.Length; kind++)
        {
            Row[] sorted = [.. rows[kind].OrderBy(static row => row.Mean)];
            Row median = sorted[Rounds / 2];
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{kinds[kind],-14} {median.Mean,10:0.0000} {sorted[0].Mean,10:0.0000} {median.Slow,10:0.0000} {median.Bytes,10:N0} {median.InPacks,9} {median.Stances,8} {median.Turns,6}"));
        }
    }

    private static Row Measure(PackKind kind)
    {
        using Packs packs = Packs.Create(kind);
        int stances = 0, turns = 0;
        for (int step = 0; step < WarmSteps; step++)
        {
            Step(packs);
        }
        packs.World.Events.Listen<StanceChanged>(_ => stances++);
        packs.World.Events.Listen<FormationFaced>(_ => turns++);
        double[] times = new double[MeasuredSteps];
        long bytes = 0;
        for (int step = 0; step < MeasuredSteps; step++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            Step(packs, replenishes: false);
            times[step] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            packs.World.Events.Deliver();
            packs.Replenish();
        }
        double mean = times.Average();
        Array.Sort(times);
        return new(mean, times[MeasuredSteps * 99 / 100], bytes / MeasuredSteps, packs.InPacks, stances, turns);
    }

    private static void Step(Packs packs, bool replenishes = true)
    {
        packs.World.Step();
        if (packs.World.Errors.Count > 0)
        {
            throw new InvalidOperationException(packs.World.Errors[0].ToString());
        }
        if (replenishes)
        {
            packs.Replenish();
        }
    }
}
