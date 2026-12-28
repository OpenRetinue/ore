// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using Ore.Benchmarks.Scenes;
using Ore.Simulation.Profiling;

namespace Ore.Benchmarks;

/// <summary>Prints where a step of a scene spends its time and its bytes, from a separate run with the profiler on, since the
/// profiler's markers would otherwise be in the times that the benchmark measures.</summary>
internal static class PartTable
{
    private const int WarmSteps = 1000;
    private const int MeasuredSteps = 1000;
    private const int MostRows = 30;

    public static void Print(string name, int people)
    {
        SceneKind kind = SceneList.All.FirstOrDefault(kind => kind.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"There is no scene '{name}'.", nameof(name));
        using IScene scene = kind.Create(people, 1);
        RuleErrors errors = new();
        for (int step = 0; step < WarmSteps; step++)
        {
            scene.World.Step();
            errors.Note(scene.World, "the play", step + 1);
            scene.Replenish();
        }
        scene.World.Profiler.Enabled = true;
        (int gen0, int gen1, int gen2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
        TimeSpan paused = GC.GetTotalPauseDuration();
        for (int step = 0; step < MeasuredSteps; step++)
        {
            scene.World.Step();
            errors.Note(scene.World, "the play", WarmSteps + step + 1);
            scene.Replenish();
        }
        (gen0, gen1, gen2) = (GC.CollectionCount(0) - gen0, GC.CollectionCount(1) - gen1, GC.CollectionCount(2) - gen2);
        paused = GC.GetTotalPauseDuration() - paused;
        StepReport report = scene.World.Profiler.Report();
        double all = report.Parts.Sum(part => part.SelfElapsed.TotalMilliseconds);

        Console.WriteLine();
        Console.WriteLine($"Parts of a step of {kind.Name} with {people} people, from {report.Steps} steps with the profiler on (time and bytes are self, per step)");
        Console.WriteLine($"{"Group",-14} {"Part",-30} {"Calls",9} {"Time ms",9} {"Share",6} {"Bytes",10}");
        foreach (PartReading part in report.Parts.OrderByDescending(part => part.SelfElapsed).Take(MostRows))
        {
            double ms = part.SelfElapsed.TotalMilliseconds / report.Steps;
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{part.Group,-14} {part.Name,-30} {(double)part.Calls / report.Steps,9:0.0} {ms,9:0.000} {part.SelfElapsed.TotalMilliseconds / all,6:P0} {part.SelfAllocatedBytes / report.Steps,10:N0}"));
        }
        Console.WriteLine(report.Summary);
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"Collections in those steps: {gen0} of generation 0, {gen1} of 1, {gen2} of 2, pausing {paused.TotalMilliseconds / MeasuredSteps:0.000} ms a step. The pauses are in the time of whichever part was running."));
        errors.Print();
    }
}
