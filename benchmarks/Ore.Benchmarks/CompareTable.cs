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
    private const int Steps = 300;
    private const int Plays = 3;
    private const double MostSlower = 0.03;

    public static void Print(string before, string after, string scene, int people)
    {
        OpenPlay first = Load(before), again = Load(before), second = Load(after);
        OpenPlay[] builds = [first, again, second];
        double[][] shortest = [.. builds.Select(static _ => Enumerable.Repeat(double.MaxValue, Steps).ToArray())];
        bool isSame = true;
        for (int play = 0; play < Plays; play++)
        {
            isSame &= Play(builds, shortest, scene, people, play);
        }
        double[] means = [.. shortest.Select(static times => times.Average())];
        double error = Math.Abs((means[1] / means[0]) - 1);
        double change = (means[2] / Math.Min(means[0], means[1])) - 1;
        bool isSlower = isSame && change > MostSlower && change > 2 * error;
        string verdict = !isSame ? ". They play differently, so the times say little" : isSlower ? ", SLOWER" : "";
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{scene,-12} {people,5} people: {means[0],7:0.000} ms before, {means[2],7:0.000} ms after, {Math.Round((means[2] / ((means[0] + means[1]) / 2)) - 1, 3),7:+0.0%;-0.0%;0.0%}, error {error:0.0%}{verdict}"));
        Environment.ExitCode = isSlower ? 1 : Environment.ExitCode;
    }

    private static bool Play(OpenPlay[] builds, double[][] shortest, string scene, int people, int play)
    {
        (Action Step, Action Replenish, Func<byte[]> Write, Action Free)[] plays = [.. builds.Select(open => open(scene, people, 1))];
        for (int step = 0; step < WarmSteps + Steps; step++)
        {
            for (int turn = 0; turn < plays.Length; turn++)
            {
                int build = (turn + step + play) % plays.Length;
                long start = Stopwatch.GetTimestamp();
                plays[build].Step();
                double milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (step >= WarmSteps)
                {
                    shortest[build][step - WarmSteps] = Math.Min(shortest[build][step - WarmSteps], milliseconds);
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
