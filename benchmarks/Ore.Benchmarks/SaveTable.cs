// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Globalization;
using Ore.Benchmarks.Scenes;
using Ore.Simulation.Saves;
using Ore.Simulation.State;

namespace Ore.Benchmarks;

/// <summary>Prints what it costs to take down a world for a save, which the game waits for, and to write it, which may happen on another thread. In the field everybody
/// lasts, as if all had names. The company has no regions, so that only the world itself lasts.</summary>
internal static class SaveTable
{
    private const int WarmSteps = 600;
    private const int Times = 50;

    public static void Print(params ReadOnlySpan<int> counts)
    {
        Write($"{"Scene",-8} {"People",6} {"First ms",9} {"Median ms",10} {"Slowest ms",11} {"KB taken",9} {"Write ms",9} {"KB of JSON",11}");
        RuleErrors errors = new();
        foreach (int count in counts)
        {
            Field field = Field.Create(count, everybodyLasts: true);
            Measure("Field", count, field, field.Party, errors);
        }
        Measure("Company", 40, Company.Create(20), [], errors);
        errors.Print();
    }

    private static void Measure(string name, int people, IScene scene, IReadOnlyList<EntityId> party, RuleErrors errors)
    {
        using IScene played = scene;
        string play = $"{name} {people}";
        for (int step = 0; step < WarmSteps; step++)
        {
            scene.World.Step();
            errors.Note(scene.World, play, step + 1);
            scene.Replenish();
        }
        double[] times = new double[Times];
        double[] writes = new double[Times];
        (long bytes, int size) = (0, 0);
        for (int time = 0; time < Times; time++)
        {
            scene.World.Step();
            errors.Note(scene.World, play, WarmSteps + time + 1);
            scene.World.Events.Deliver();
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            WorldRecord record = WorldRecord.Take(scene.World, party);
            times[time] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            start = Stopwatch.GetTimestamp();
            size = record.ToJson().Length;
            writes[time] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            scene.Replenish();
        }
        double first = times[0];
        Array.Sort(times);
        Array.Sort(writes);
        Write($"{name,-8} {people,6} {first,9:F2} {times[Times / 2],10:F2} {times[^1],11:F2} {bytes / 1000,9} {writes[Times / 2],9:F2} {size / 1000,11}");
    }

    private static void Write(FormattableString line) => Console.WriteLine(line.ToString(CultureInfo.InvariantCulture));
}
