// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Globalization;
using Ore.Benchmarks.Scenes;
using Ore.Simulation.Actors;

namespace Ore.Benchmarks;

/// <summary>Prints how long the steps of a scene take, a row for each seed, and over several seeds their mean and spread. Two builds whose plays differ show two fights, of which one may have more to
/// do, so one seed cannot tell a slower engine from another fight. The attacks and deaths of the same steps stand beside the times.</summary>
internal static class StepTimes
{
    private static readonly string[] Columns = ["Median", "95%", "99%", "Slowest", "Mean", "Bytes", "Attacks", "Deaths"];

    public static void Print(string name, int people, int warmSteps, int steps, int seeds)
    {
        SceneKind kind = SceneList.All.FirstOrDefault(kind => kind.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"There is no scene '{name}', but {string.Join(", ", SceneList.All.Select(static kind => kind.Name))}.", nameof(name));
        ArgumentOutOfRangeException.ThrowIfLessThan(steps, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(seeds, 1);
        // Has the methods compiled.
        Play(kind, people, 1, warmSteps, steps, new());

        RuleErrors errors = new();
        Console.WriteLine($"{kind.Name} with {people} people, {steps} steps after {warmSteps}: times in ms, bytes a step");
        Console.WriteLine($"{"Seed",-6} {string.Join(" ", Columns.Select(static column => $"{column,9}"))}");
        double[][] rows = new double[seeds][];
        for (int seed = 1; seed <= seeds; seed++)
        {
            rows[seed - 1] = Play(kind, people, seed, warmSteps, steps, errors);
            Write($"{seed}", rows[seed - 1]);
        }
        if (seeds == 1)
        {
            errors.Print();
            return;
        }
        double[] means = [.. Columns.Select((_, column) => rows.Average(row => row[column]))];
        Write("Mean", means);
        Write("Spread", [.. means.Select((mean, column) => Math.Sqrt(rows.Sum(row => Math.Pow(row[column] - mean, 2)) / (seeds - 1)))]);
        errors.Print();
    }

    private static double[] Play(SceneKind kind, int people, int seed, int warmSteps, int steps, RuleErrors errors)
    {
        using IScene scene = kind.Create(people, seed);
        string play = $"seed {seed}";
        for (int step = 0; step < warmSteps; step++)
        {
            scene.World.Step();
            errors.Note(scene.World, play, step + 1);
            scene.Replenish();
        }
        int attacks = 0, deaths = 0;
        scene.World.Events.Listen<Attacked>(_ => attacks++);
        scene.World.Events.Listen<Died>(_ => deaths++);
        double[] times = new double[steps];
        long bytes = 0;
        for (int step = 0; step < steps; step++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            scene.World.Step();
            times[step] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes += GC.GetAllocatedBytesForCurrentThread() - before;
            errors.Note(scene.World, play, warmSteps + step + 1);
            scene.Replenish();
        }
        return [SlowestSteps.At(times, 0.5), SlowestSteps.At(times, 0.95), SlowestSteps.At(times, 0.99), times.Max(), times.Average(), (double)bytes / steps, attacks, deaths];
    }

    private static void Write(string label, double[] row) =>
        Console.WriteLine($"{label,-6} {string.Join(" ", row.Select(static (value, column) => value.ToString(column < 5 ? "0.000" : "0.#", CultureInfo.InvariantCulture).PadLeft(9)))}");
}
