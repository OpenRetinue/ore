// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Globalization;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Simulation.Setup;

namespace Ore.Benchmarks;

/// <summary>Prints the time and the bytes of each load in one process and of its stages, since the first one also pays for the compiler. It serves for traces too.</summary>
internal static class LoadTable
{
    public static void Print(int times)
    {
        MemoryContentFiles files = LargeContent.Make();
        Console.WriteLine($"{"Load",4} {"Seconds",8} {"MB",6} {"Pauses",7} " + string.Join(' ', Enum.GetNames<LoadStage>().Select(static stage => $"{stage + ", MB",13}")));
        for (int time = 1; time <= times; time++)
        {
            Stages stages = new();
            long bytes = GC.GetTotalAllocatedBytes(precise: true);
            TimeSpan paused = GC.GetTotalPauseDuration();
            long start = Stopwatch.GetTimestamp();
            GameSetup setup = LargeContent.Prepare(files);
            if (!setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems, stages))
            {
                throw new InvalidOperationException($"The large content has {problems.Count} problems: " + string.Join('\n', problems.Take(10)));
            }
            TimeSpan took = Stopwatch.GetElapsedTime(start);
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{time,4} {took.TotalSeconds,8:F2} {(GC.GetTotalAllocatedBytes(precise: true) - bytes) / 1e6,6:F0} {(GC.GetTotalPauseDuration() - paused).TotalSeconds,7:F2} ")
                    + string.Join(' ', Enum.GetValues<LoadStage>().Select(stage => string.Create(CultureInfo.InvariantCulture, $"{stages.Took[(int)stage].Time.TotalSeconds:F2} {stages.Took[(int)stage].Bytes / 1e6,4:F0}").PadLeft(13))));
        }
    }

    /// <summary>Prints every problem of content with faults, to compare two versions of the checks.</summary>
    public static void PrintProblems()
    {
        foreach (MadeUpFaults faults in new[] { MadeUpFaults.Check, MadeUpFaults.Finish })
        {
            LargeContent.Prepare(LargeContent.Make(faults)).TryBuild(out _, out IReadOnlyList<ContentProblem> problems);
            Console.WriteLine($"{faults}: {problems.Count} problems");
            foreach (ContentProblem problem in problems)
            {
                Console.WriteLine($"{problem} {problem.JsonPath}");
            }
        }
    }

    private sealed class Stages : IProgress<LoadProgress>
    {
        public LoadCost[] Took { get; } = new LoadCost[Enum.GetValues<LoadStage>().Length];

        public void Report(LoadProgress value) => Took[(int)value.Stage] = value.Took;
    }
}
