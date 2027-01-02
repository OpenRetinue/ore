// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Ore.Benchmarks.Scenes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.State;

namespace Ore.Benchmarks;

/// <summary>Plays scenes for a long time of their world and prints what goes on growing: the live memory after a full collection, the entities, the state by kind, and what hangs on each
/// field of the types of ORE, also summed by type for fields that rise too unevenly. Something has grown if the least of the last quarter is more than the most of the second. The first quarter is there to fill what is
/// filled once. Free lists and pools, such as <c>_free</c> and <c>ListPool</c>, keep what was given back, so they rise to the most that was ever in use at once. For them steady means
/// that they rise ever less in a longer play. A leak goes on in a straight line.</summary>
internal static class SoakTable
{
    private const int Quarters = 4;
    private const int SamplesInAQuarter = 4;
    private const int Samples = Quarters * SamplesInAQuarter;
    private const long LeastBytes = 1000;
    private const int MostRows = 25;
    private const int StepsInALoadedWorld = 1200;

    private const string Live = "Live KB";
    private const string Private = "Private MB of the process";
    private const string Reached = "KB reached from the scene";
    private const string Entities = "Entities";

    private static readonly SceneKind Throng = new("Throng", 24, static (people, seed) => Scenes.Throng.Create(people, seed), StepBudget: 0, StepCalls: 0, LargestStepCalls: 0);
    private static readonly SceneKind Town = new("Town", 24, static (people, seed) => Scenes.Town.Create(people, seed), StepBudget: 0, StepCalls: 0, LargestStepCalls: 0);

    private sealed class Counts
    {
        public int Used { get; set; }

        public int Died { get; set; }
    }

    public static void Print(string? name, int minutes)
    {
        SceneKind[] all = [.. SceneList.All, Throng, Town];
        SceneKind[] chosen = name is null ? all : [.. all.Where(kind => kind.Name.Equals(name, StringComparison.OrdinalIgnoreCase))];
        if (chosen.Length == 0)
        {
            throw new ArgumentException($"There is no scene '{name}', but {string.Join(", ", all.Select(static kind => kind.Name))}.", nameof(name));
        }
        foreach (SceneKind kind in chosen)
        {
            Play(kind, minutes);
        }
        if (chosen.Contains(Town))
        {
            PlayLoads();
        }
    }

    private static void Play(SceneKind kind, int minutes)
    {
        Dictionary<string, double[]> whole = [];
        Dictionary<string, double[]> states = [];
        Dictionary<string, double[]> types = [];
        Dictionary<string, double[]> bytes = [];
        Dictionary<string, double[]> entries = [];
        using IScene scene = kind.Create(kind.People, 1);
        int steps = Math.Max(1, minutes * 60 * scene.World.TicksPerSecond / Samples);
        RuleErrors failed = new();
        (long errors, uint made) = (0, 0);
        Counts counts = Listen(scene.World);
        long start = Stopwatch.GetTimestamp();
        for (int sample = 0; sample < Samples; sample++)
        {
            errors += Advance(scene, kind.Name, sample * steps, steps, failed);
            made = ReadState(scene.World, sample, whole, states);
            ReadMemory(scene, sample, whole, types, bytes, entries);
        }
        Write($"{kind.Name} with {kind.People} people, {minutes} minutes of its world in {Stopwatch.GetElapsedTime(start).TotalSeconds:0} s: {made} entities made, {counts.Used} abilities used, {counts.Died} deaths, {errors} errors");
        if (scene is Scenes.Town town)
        {
            Write($"  {town.Happened}");
        }
        Write($"  {"The mean of each quarter",-90} {"1",11} {"2",11} {"3",11} {"4",11}");
        foreach ((string what, double[] values) in whole)
        {
            WriteRow(what, values, HasGrown(values, 0) ? "  grew" : "");
        }
        WriteGrown("State by kind that grew, in rows", states, 1, static _ => "");
        WriteGrown("Types that grew, in bytes, and the fields that did the most", types, LeastBytes, type => DescribeFields(type, bytes));
        WriteGrown("Fields that grew, in bytes", bytes, LeastBytes, field => string.Create(CultureInfo.InvariantCulture, $"  entries {Mean(entries[field], 1):0} to {Mean(entries[field], Quarters - 1):0}"));
        failed.Print();
        Write($"");
    }

    /// <summary>Goes on again and again in a new world from a save, and prints whether the worlds before are gone.</summary>
    private static void PlayLoads()
    {
        using Scenes.Town town = Scenes.Town.Create(Town.People);
        List<WeakReference> left = [];
        Dictionary<string, double[]> whole = [];
        RuleErrors failed = new();
        for (int sample = 0; sample < Samples; sample++)
        {
            left.Add(Leave(town));
            Advance(town, "Town from saves", sample * StepsInALoadedWorld, StepsInALoadedWorld, failed);
            Note(whole, Live, sample, ReadLive());
        }
        Write($"Town in {Samples} worlds one after the other, each from a save of the one before: {left.Count(static world => world.IsAlive)} of those that were left are still in memory");
        Write($"  {town.Happened}");
        WriteRow(Live, whole[Live], HasGrown(whole[Live], 0) ? "  grew" : "");
        failed.Print();
    }

    // Apart, since the stack of the caller would keep the world.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Leave(Scenes.Town town)
    {
        WeakReference left = new(town.World);
        town.LoadAgain();
        return left;
    }

    /// <returns>How many errors there were.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static long Advance(IScene scene, string play, int before, int steps, RuleErrors failed)
    {
        long errors = 0;
        for (int step = 0; step < steps; step++)
        {
            scene.World.Step();
            errors += scene.World.Errors.Count;
            failed.Note(scene.World, play, before + step + 1);
            scene.Replenish();
            // Not every scene does it, and what is heard here would wait for ever.
            scene.World.Events.Deliver();
        }
        return errors;
    }

    // Apart, since what a listener shares with the table would be counted as held by the scene.
    private static Counts Listen(World world)
    {
        Counts counts = new();
        world.Events.Listen<AbilityUsed>(_ => counts.Used++);
        world.Events.Listen<Died>(_ => counts.Died++);
        return counts;
    }

    /// <returns>How many entities were ever made.</returns>
    private static uint ReadState(World world, int sample, Dictionary<string, double[]> whole, Dictionary<string, double[]> states)
    {
        world.StepPaused();
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        using JsonDocument saved = JsonDocument.Parse(json.GetBuffer().AsMemory(0, (int)json.Length));
        Note(whole, Entities, sample, saved.RootElement.GetProperty("entities").GetArrayLength());
        foreach (JsonProperty kind in saved.RootElement.GetProperty("states").EnumerateObject())
        {
            int rows = kind.Value.EnumerateObject().Where(static part => part.Value.ValueKind == JsonValueKind.Array).Sum(static part => part.Value.GetArrayLength());
            Note(states, kind.Name, sample, rows);
            if (kind.Name == "ore:rule")
            {
                foreach (IGrouping<string, JsonElement> rule in kind.Value.GetProperty("values").EnumerateArray().GroupBy(static row => row[1].GetProperty("rule").GetString()!))
                {
                    Note(states, "ore:rule of " + rule.Key, sample, rule.Count());
                }
            }
        }
        return saved.RootElement.GetProperty("lastSerial").GetUInt32();
    }

    private static void ReadMemory(IScene scene, int sample, Dictionary<string, double[]> whole, Dictionary<string, double[]> types, Dictionary<string, double[]> bytes, Dictionary<string, double[]> entries)
    {
        Note(whole, Live, sample, ReadLive());
        using (Process process = Process.GetCurrentProcess())
        {
            Note(whole, Private, sample, process.PrivateMemorySize64 / 1e6);
        }
        IReadOnlyDictionary<string, HeapWalk.Held> held = HeapWalk.Of(scene);
        Note(whole, Reached, sample, held.Values.Sum(static one => one.Bytes) / 1000.0);
        foreach ((string field, HeapWalk.Held one) in held)
        {
            Note(bytes, field, sample, one.Bytes);
            Note(entries, field, sample, one.Entries);
        }
        foreach (IGrouping<string, long> type in held.GroupBy(static one => one.Key.LastIndexOf('.') is var dot and > 0 ? one.Key[..dot] : one.Key, static one => one.Value.Bytes))
        {
            Note(types, type.Key, sample, type.Sum());
        }
    }

    private static double ReadLive()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return GC.GetTotalMemory(forceFullCollection: true) / 1000.0;
    }

    private static void Note(Dictionary<string, double[]> values, string what, int sample, double value)
    {
        if (!values.TryGetValue(what, out double[]? all))
        {
            values.Add(what, all = new double[Samples]);
        }
        all[sample] = value;
    }

    // Also those that rise too unevenly to be named by themselves.
    private static string DescribeFields(string type, Dictionary<string, double[]> bytes) =>
        "  " + string.Join(", ", bytes.Where(one => one.Key.StartsWith(type + ".", StringComparison.Ordinal)).OrderByDescending(static one => Growth(one.Value)).Take(3)
            .Select(one => string.Create(CultureInfo.InvariantCulture, $"{one.Key[(type.Length + 1)..]} {Growth(one.Value):+0;-0}")));

    private static void WriteGrown(string title, Dictionary<string, double[]> all, double least, Func<string, string> describe)
    {
        (string What, double[] Values)[] grown = [.. all.Where(one => HasGrown(one.Value, least)).OrderByDescending(static one => Growth(one.Value)).Select(static one => (one.Key, one.Value))];
        Write($"  {title}: {(grown.Length == 0 ? "none" : grown.Length.ToString(CultureInfo.InvariantCulture))}");
        foreach ((string what, double[] values) in grown.Take(MostRows))
        {
            WriteRow(what, values, describe(what));
        }
    }

    private static void WriteRow(string what, double[] values, string after)
    {
        StringBuilder line = new();
        line.Append(CultureInfo.InvariantCulture, $"  {what,-90}");
        for (int quarter = 0; quarter < Quarters; quarter++)
        {
            line.Append(CultureInfo.InvariantCulture, $" {Mean(values, quarter),11:0.0}");
        }
        Console.WriteLine(line.Append(after).ToString());
    }

    private static bool HasGrown(double[] values, double least)
    {
        double most = Quarter(values, 1).Max();
        double now = Quarter(values, Quarters - 1).Min();
        return now > most && now - most >= least;
    }

    private static double Growth(double[] values) => Mean(values, Quarters - 1) - Mean(values, 1);

    private static double Mean(double[] values, int quarter) => Quarter(values, quarter).Average();

    private static IEnumerable<double> Quarter(double[] values, int quarter) => values.Skip(quarter * SamplesInAQuarter).Take(SamplesInAQuarter);

    private static void Write(FormattableString line) => Console.WriteLine(line.ToString(CultureInfo.InvariantCulture));
}
