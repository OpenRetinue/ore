// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using OpenPlay = System.Func<string, int, int, (System.Action Step, System.Action Replenish, System.Func<byte[]> Write, System.Action Free)>;

namespace Ore.Benchmarks;

/// <summary>Compares the time of a step in two builds, and ends with exit code 1 when the second is slower.</summary>
/// <remarks>Both play the same scene in one process and take turns after each step, so that whatever else the machine does slows both. The first build plays twice, and how far it is from itself
/// is the error of the comparison. Run it through <c>tools/compare.sh</c>, which also has the methods compiled once and for all.</remarks>
internal static class CompareTable
{
    private const int WarmSteps = 200;
    private const double MostSlower = 0.03;

    /// <param name="before">The folder of the first build.</param>
    /// <param name="after">The folder of the second build.</param>
    /// <param name="scene">The scene that both play.</param>
    /// <param name="people">How many are in it.</param>
    /// <param name="steps">How many steps are measured in each play, after 200 to warm up.</param>
    /// <param name="seeds">How many different plays there are.</param>
    /// <param name="plays">How often each of them is played. The shortest time of each step counts.</param>
    public static void Print(string before, string after, string scene, int people, int steps = 300, int seeds = 1, int plays = 3)
    {
        OpenPlay first = Load(before), again = Load(before), second = Load(after);
        OpenPlay[] builds = [first, again, second];
        double[][] shortest = [.. builds.Select(_ => Enumerable.Repeat(double.MaxValue, steps * seeds).ToArray())];
        double[] bytes = new double[builds.Length];
        bool isSame = true;
        for (int play = 0; play < plays * seeds; play++)
        {
            int seed = play % seeds;
            isSame &= Play(builds, [.. shortest.Select(times => times.AsMemory(seed * steps, steps))], bytes, scene, people, seed + 1, play);
        }
        double[] means = [.. shortest.Select(static times => times.Average())];
        double error = Math.Abs((means[1] / means[0]) - 1);
        double change = (means[2] / Math.Min(means[0], means[1])) - 1;
        bool isSlower = isSame && change > MostSlower && change > 2 * error;
        string verdict = !isSame ? ". They play differently, so the times say little" : isSlower ? ", SLOWER" : "";
        Console.WriteLine($"{Describe($"{scene,-12} {people,5} people", means)}{verdict}");
        Console.WriteLine(Describe($"{"",-12} {"median",12}", [.. shortest.Select(static times => SlowestSteps.At(times, 0.5))]));
        Console.WriteLine(Describe($"{"",-12} {"99 %",12}", [.. shortest.Select(static times => SlowestSteps.At(times, 0.99))]));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{"",-12} {"bytes a step",12}: {bytes[0] / (plays * seeds * steps),7:0} before, {bytes[2] / (plays * seeds * steps),10:0} after"));
        Environment.ExitCode = isSlower ? 1 : Environment.ExitCode;
    }

    private static string Describe(string what, double[] times) => string.Create(
        CultureInfo.InvariantCulture,
        $"{what}: {times[0],7:0.000} ms before, {times[2],7:0.000} ms after, {Math.Round((times[2] / ((times[0] + times[1]) / 2)) - 1, 3),7:+0.0%;-0.0%;0.0%}, error {Math.Abs((times[1] / times[0]) - 1):0.0%}");

    private static bool Play(OpenPlay[] builds, Memory<double>[] shortest, double[] bytes, string scene, int people, int seed, int play)
    {
        (Action Step, Action Replenish, Func<byte[]> Write, Action Free)[] plays = [.. builds.Select(open => open(scene, people, seed))];
        for (int step = -WarmSteps; step < shortest[0].Length; step++)
        {
            for (int turn = 0; turn < plays.Length; turn++)
            {
                int build = (turn + step + WarmSteps + play) % plays.Length;
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                plays[build].Step();
                double milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (step >= 0)
                {
                    bytes[build] += GC.GetAllocatedBytesForCurrentThread() - allocated;
                    ref double least = ref shortest[build].Span[step];
                    least = Math.Min(least, milliseconds);
                }
                plays[build].Replenish();
            }
        }
        bool isSame = plays[0].Write().AsSpan().SequenceEqual(plays[^1].Write());
        Array.ForEach(plays, static one => one.Free());
        return isSame;
    }

    private static OpenPlay Load(string folder)
    {
        Build build = new(Path.GetFullPath(folder));
        MethodInfo open = build.LoadFromAssemblyName(typeof(ComparedPlay).Assembly.GetName()).GetType(typeof(ComparedPlay).FullName!)?.GetMethod(nameof(ComparedPlay.Open))
            ?? throw new ArgumentException($"The build in {folder} is older than this comparison.", nameof(folder));
        return open.CreateDelegate<OpenPlay>();
    }

    /// <summary>Loads all that a build brings from its own folder. Otherwise each build would run the modules of this program.</summary>
    private sealed class Build(string folder) : AssemblyLoadContext
    {
        protected override Assembly? Load(AssemblyName assemblyName) =>
            Path.Combine(folder, assemblyName.Name + ".dll") is string file && File.Exists(file) ? LoadFromAssemblyPath(file) : null;
    }
}
