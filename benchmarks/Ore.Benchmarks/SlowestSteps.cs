// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using Ore.Benchmarks.Scenes;
using Ore.Simulation.Profiling;

namespace Ore.Benchmarks;

/// <summary>Prints which steps of a scene are the slowest and what they did, against an ordinary step. A step is the same step each time the scene is played, so it plays the scene
/// several times: first to have the methods compiled, then for the times, of which each step keeps its shortest, and last with the profiler on for the parts, whose markers would be
/// in the times. Of those plays each step keeps the one in which it was the quickest.</summary>
internal static class SlowestSteps
{
    private const int WarmSteps = 1000;
    private const int LeastSteps = 1000;
    private const int Plays = 3;
    private const int StepRows = 12;
    private const int PartRows = 25;

    private readonly record struct Timing(double Milliseconds, long Bytes, long BytesBetween, long Methods, int Collections);

    public static void Print(string name, int? people)
    {
        SceneKind kind = SceneList.All.FirstOrDefault(kind => kind.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"There is no scene '{name}', but {string.Join(", ", SceneList.All.Select(static kind => kind.Name))}.", nameof(name));
        int count = people ?? kind.People;
        int steps = Math.Max(LeastSteps, kind.MeasuredSteps);
        RuleErrors errors = new();
        Time(kind, count, steps, new(), "");
        Timing[][] plays = [.. Enumerable.Range(0, Plays).Select(play => Time(kind, count, steps, errors, $"play {play + 1}"))];
        double[] times = [.. Enumerable.Range(0, steps).Select(step => plays.Min(play => play[step].Milliseconds))];
        PartReading[][][] profiled = [.. Enumerable.Range(0, Plays).Select(play => ReadParts(kind, count, steps, errors, $"play {play + 1} by parts"))];
        PartReading[][] parts = [.. Enumerable.Range(0, steps).Select(step => profiled.MinBy(play => TimeOf(play[step]))![step])];

        Write($"{kind.Name} with {count} people, {steps} steps after {WarmSteps}, in ms");
        Write($"{"",-22} {"Median",8} {"95%",8} {"99%",8} {"Slowest",8} {"Methods",8} {"Collections",11}");
        for (int play = 0; play < Plays; play++)
        {
            Write($"{$"Play {play + 1}",-22} {Shares([.. plays[play].Select(static step => step.Milliseconds)])} {plays[play].Sum(static step => step.Methods),8} {plays[play].Sum(static step => step.Collections),11}");
        }
        Write($"{"The shortest of each",-22} {Shares(times)}");
        Write($"Bytes a step: {plays[^1].Average(static step => step.Bytes):0} in the step and {plays[^1].Average(static step => step.BytesBetween):0} between steps, of which the parts tell {parts.Average(static step => step.Sum(static part => part.SelfAllocatedBytes)):0}");

        int[] inOrder = [.. Enumerable.Range(0, steps).OrderByDescending(step => times[step])];
        Write($"");
        Write($"{"Step",6} {"ms",7} {"Parts",7} {"Methods",7} {"Landings",8} {"Choices",7} {"Searches",8}  Parts that took most by themselves, in ms, with the profiler on");
        foreach (int step in inOrder.Take(StepRows))
        {
            string most = string.Join(", ", parts[step].OrderByDescending(static part => part.SelfElapsed).Take(4)
                .Select(static part => string.Create(CultureInfo.InvariantCulture, $"{part.Name} {part.SelfElapsed.TotalMilliseconds:0.00} in {part.Calls}")));
            Write($"{step,6} {times[step],7:0.00} {TimeOf(parts[step]),7:0.00} {plays.Min(play => play[step].Methods),7} {Calls(parts[step], PartGroup.Landing, null),8} {Calls(parts[step], PartGroup.Brain, null),7} {Calls(parts[step], PartGroup.Query, "Navigator.FindPath"),8}  {most}");
        }

        PartReading[][] slow = [.. inOrder.Take(Math.Max(1, steps / 100)).Select(step => parts[step])];
        PartReading[][] ordinary = [.. inOrder.Skip(steps / 4).Take(steps / 2).Select(step => parts[step])];
        Write($"");
        Write($"What the slowest {slow.Length} steps do more than the {ordinary.Length} in the middle, a step, by the time that each part takes by itself");
        Write($"{"Group",-14} {"Part",-30} {"ms slow",9} {"ordinary",9} {"Calls",9} {"ordinary",9}");
        Dictionary<(PartGroup, string), (double Milliseconds, double Calls)> often = Average(ordinary);
        foreach (((PartGroup group, string part), (double milliseconds, double calls)) in Average(slow)
            .OrderByDescending(part => part.Value.Milliseconds - often.GetValueOrDefault(part.Key).Milliseconds).Take(PartRows))
        {
            (double Milliseconds, double Calls) usual = often.GetValueOrDefault((group, part));
            Write($"{group,-14} {part,-30} {milliseconds,9:0.000} {usual.Milliseconds,9:0.000} {calls,9:0.0} {usual.Calls,9:0.0}");
        }
        Write($"{"All parts",-45} {Average(slow).Values.Sum(static part => part.Milliseconds),9:0.000} {often.Values.Sum(static part => part.Milliseconds),9:0.000}");
        errors.Print();
    }

    private static Timing[] Time(SceneKind kind, int people, int steps, RuleErrors errors, string play)
    {
        Timing[] timings = new Timing[steps];
        using IScene scene = Warm(kind, people, errors, play);
        for (int step = 0; step < steps; step++)
        {
            int collections = GC.CollectionCount(0);
            long methods = JitInfo.GetCompiledMethodCount(currentThread: true);
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            scene.World.Step();
            double milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            long after = GC.GetAllocatedBytesForCurrentThread();
            methods = JitInfo.GetCompiledMethodCount(currentThread: true) - methods;
            collections = GC.CollectionCount(0) - collections;
            errors.Note(scene.World, play, WarmSteps + step + 1);
            long between = GC.GetAllocatedBytesForCurrentThread();
            scene.Replenish();
            timings[step] = new(milliseconds, after - before, GC.GetAllocatedBytesForCurrentThread() - between, methods, collections);
        }
        return timings;
    }

    private static PartReading[][] ReadParts(SceneKind kind, int people, int steps, RuleErrors errors, string play)
    {
        PartReading[][] parts = new PartReading[steps][];
        using IScene scene = Warm(kind, people, errors, play);
        StepProfiler profiler = scene.World.Profiler;
        profiler.Enabled = true;
        for (int step = 0; step < steps; step++)
        {
            profiler.Reset();
            scene.World.Step();
            errors.Note(scene.World, play, WarmSteps + step + 1);
            PartReading[] read = new PartReading[profiler.Parts];
            profiler.Read(read);
            parts[step] = [.. read.Where(static part => part.Calls > 0)];
            scene.Replenish();
        }
        return parts;
    }

    private static IScene Warm(SceneKind kind, int people, RuleErrors errors, string play)
    {
        IScene scene = kind.Create(people, 1);
        for (int step = 0; step < WarmSteps; step++)
        {
            scene.World.Step();
            errors.Note(scene.World, play, step + 1);
            scene.Replenish();
        }
        return scene;
    }

    private static Dictionary<(PartGroup, string), (double Milliseconds, double Calls)> Average(PartReading[][] steps) => steps
        .SelectMany(static parts => parts)
        .GroupBy(static part => (part.Group, part.Name))
        .ToDictionary(static part => part.Key, part => (part.Sum(static one => one.SelfElapsed.TotalMilliseconds) / steps.Length, (double)part.Sum(static one => one.Calls) / steps.Length));

    private static double TimeOf(PartReading[] parts) => parts.Sum(static part => part.SelfElapsed.TotalMilliseconds);

    private static long Calls(PartReading[] parts, PartGroup group, string? name) => parts.Where(part => part.Group == group && (name is null || part.Name == name)).Sum(static part => part.Calls);

    private static string Shares(double[] times) => string.Create(CultureInfo.InvariantCulture, $"{At(times, 0.5),8:0.000} {At(times, 0.95),8:0.000} {At(times, 0.99),8:0.000} {times.Max(),8:0.000}");

    internal static double At(double[] values, double share) => values.Order().ElementAt((int)(share * (values.Length - 1)));

    private static void Write(FormattableString line) => Console.WriteLine(line.ToString(CultureInfo.InvariantCulture));
}
