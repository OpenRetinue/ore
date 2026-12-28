// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime;
using System.Text.Json;
using Ore.Benchmarks.Scenes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Profiling;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Scenes.Tests;

[TestClass]
public sealed class BattleTests
{
    [TestMethod]
    [TestCategory("Slow")]
    public void BattleGoesOnWithTheSameNumberOnEachSide()
    {
        const int PerSide = 50;
        Battle battle = Battle.Create(PerSide);
        HashSet<string> used = [];
        int blows = 0;
        battle.World.Events.Listen<AbilityUsed>(happened => used.Add(happened.Event.Ability.Value));
        battle.World.Events.Listen<Attacked>(_ => blows++);

        for (int step = 0; step < 150; step++)
        {
            battle.World.StepWithoutErrors();
            battle.Replenish();
        }

        Assert.AreEqual(PerSide * 2, battle.People.Count);
        Assert.AreEqual(PerSide, battle.People.Count(battle.IsRed));
        Assert.AreEqual(PerSide * 2, battle.People.Count(who => battle.World.Exists(who) && battle.Life.GetCondition(battle.World.View, who) == LifeCondition.Up));
        Assert.IsGreaterThan(PerSide / 6, battle.Replaced, "Some must fall and be replaced during the steps.");
        Assert.IsGreaterThan(PerSide * 4, blows);
        Assert.IsGreaterThanOrEqualTo(4, used.Count, string.Join(", ", used));
    }

    // Far more than any scene allocates in these steps, for all seeds together.
    private const long BytesWithoutCollection = 400_000_000;

    // What a scene allocates differs by a fifth from seed to seed, so one of them says little about a change.
    private const int Seeds = 8;

    public static IEnumerable<string> SceneNames => SceneList.All.Select(static kind => kind.Name);

    // No collection may come in the measured steps, since it adds a few hundred bytes to the part that runs then. Alone, since what
    // another test allocates could end that. Each seed keeps to a thread of its own, for which the bytes are counted.
    [TestMethod]
    [DoNotParallelize]
    [DynamicData(nameof(SceneNames))]
    public void NoPartOfAStepAllocatesOnceWarm(string scene)
    {
        SceneKind kind = SceneList.All.Single(kind => kind.Name == scene);
        using CountdownEvent warm = new(Seeds);
        using ManualResetEventSlim start = new();
        Task<MeasuredScene>[] tasks = [.. Enumerable.Range(1, Seeds).Select(seed => Task.Factory.StartNew(() => Measure(seed), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))];
        warm.Wait();
        Allocations.Settle();
        bool wasWithoutCollection = GC.TryStartNoGCRegion(BytesWithoutCollection);
        start.Set();
        Task.WaitAll(tasks);
        wasWithoutCollection &= GCSettings.LatencyMode == GCLatencyMode.NoGCRegion;
        if (wasWithoutCollection)
        {
            GC.EndNoGCRegion();
        }
        Assert.IsTrue(wasWithoutCollection, "A collection came in the measured steps, so the bytes say nothing.");

        MeasuredScene[] runs = [.. tasks.Select(static task => task.Result)];
        TestContext.WriteLine("Rules that this scene never called: " + string.Join(", ", InAll(runs, static run => run.UnusedRules)));
        TestContext.WriteLine("Operations that this scene never landed: " + string.Join(", ", InAll(runs, static run => run.UnusedOperations)));
        foreach (var part in runs.SelectMany(static run => run.Parts).GroupBy(static part => (part.Group, part.Name)).Select(static part => (part.Key, Bytes: part.Sum(static one => one.SelfAllocatedBytes), Calls: part.Sum(static one => one.Calls))).Where(static part => part.Calls > 0).OrderByDescending(static part => part.Bytes).ThenByDescending(static part => part.Calls))
        {
            TestContext.WriteLine($"{part.Key.Group} {part.Key.Name}: {part.Bytes} bytes in {part.Calls} calls");
        }
        foreach (MeasuredScene run in runs)
        {
            TestContext.WriteLine($"{scene} with seed {run.Seed} allocates {run.Bytes / kind.MeasuredSteps} bytes a step, at most {run.LargestStep}");
        }
        long bytesPerStep = runs.Sum(static run => run.Bytes) / (Seeds * kind.MeasuredSteps);
        TestContext.WriteLine($"{scene} allocates {bytesPerStep} bytes a step, of a budget of {kind.StepBudget}");

        long callsPerStep = runs.Sum(static run => run.Calls) / (Seeds * kind.MeasuredSteps), mostCalls = runs.Max(static run => run.CallsInLargestStep);
        TestContext.WriteLine($"{scene} calls its parts {callsPerStep} times a step, of a budget of {kind.StepCalls}, and at most {mostCalls} times, of {kind.LargestStepCalls}");

        foreach (MeasuredScene run in runs)
        {
            Assert.IsNull(run.FirstErrors, $"With seed {run.Seed} {run.FirstErrors}");
        }
        string[] uncalled = [.. kind.Rules.Except(runs.SelectMany(static run => run.CalledRules))];
        Assert.IsEmpty(uncalled, $"{scene} is made for these rules, and no seed called them: " + string.Join(", ", uncalled));
        string[] unlanded = [.. kind.Operations.Except(runs.SelectMany(static run => run.LandedOperations))];
        Assert.IsEmpty(unlanded, $"{scene} is made for these operations, and no seed landed them: " + string.Join(", ", unlanded));
        string[] strays = [.. runs.SelectMany(static run => run.Strays.Select(stray => $"with seed {run.Seed} {stray}"))];
        Assert.IsEmpty(strays, "These parts allocated after warm-up:\n" + string.Join("\n", strays) + "\n" + RuntimeTrace.DescribeMemory());
        foreach (MeasuredScene run in runs)
        {
            run.Dispose();
            Assert.IsTrue(run.Parts.Any(static part => part is { Group: PartGroup.Operation, Calls: > 0 }), "The profiler recorded no operation.");
            Assert.IsLessThanOrEqualTo(kind.MeasuredSteps / 100, run.Updates.Count, $"With seed {run.Seed} the regions allocated too often in an update that made and removed nothing:\n" + string.Join("\n", run.Updates));
            Assert.IsLessThanOrEqualTo(kind.LargestStep, run.BytesInLargestStep, $"{scene} allocates too much in one step, with seed {run.Seed} {run.LargestStep}");
        }
        Assert.IsLessThanOrEqualTo(kind.StepBudget, bytesPerStep, $"{scene} allocates more a step than its budget.");
        Assert.IsLessThanOrEqualTo(kind.StepCalls, callsPerStep, $"{scene} does more a step than its budget.");
        Assert.IsLessThanOrEqualTo(kind.LargestStepCalls, mostCalls, $"{scene} does too much in one step.");

        MeasuredScene Measure(int seed)
        {
            MeasuredScene run;
            try
            {
                run = new MeasuredScene(kind, seed);
            }
            finally
            {
                warm.Signal();
            }
            start.Wait();
            run.Measure();
            return run;
        }
    }

    private static IEnumerable<string> InAll(MeasuredScene[] runs, Func<MeasuredScene, IEnumerable<string>> names) =>
        runs.Select(names).Aggregate(static (some, others) => some.Intersect(others));

    private const int LargeBattlePeople = 600;
    private const int LargeBattleSteps = 2000;

    // How many choices the brains weigh in the step with the most of them, and in all but one of a hundred steps, and about a tenth
    // more. The slowest steps are those, and the counts are the same on every machine. Lower a bound when a change lowers its count.
    private const long MostChoicesInAStep = 230;
    private const long ChoicesInAStepAt99Percent = 168;

    // Alone, since a collection that another test sets off would count here.
    [TestMethod]
#if DEBUG
    [Ignore("Only a release build plays this battle in about a minute.")]
#endif
    [TestCategory("Slow")]
    [DoNotParallelize]
    public void NoStepOfALargeBattleHitches()
    {
        using Battle battle = Battle.Create(LargeBattlePeople / 2);
        for (int step = 0; step < 1000; step++)
        {
            battle.World.StepWithoutErrors();
            battle.Replenish();
        }
        StepProfiler profiler = battle.World.Profiler;
        profiler.Enabled = true;
        long[] choices = new long[LargeBattleSteps];
        PartReading[] parts = new PartReading[profiler.Parts];
        long blocking = GC.GetGCMemoryInfo(GCKind.FullBlocking).Index;
        int full = GC.CollectionCount(2);
        for (int step = 0; step < LargeBattleSteps; step++)
        {
            profiler.Reset();
            battle.World.StepWithoutErrors();
            foreach (PartReading part in parts.AsSpan(0, profiler.Read(parts)))
            {
                choices[step] += part.Group == PartGroup.Brain ? part.Calls : 0;
            }
            battle.Replenish();
        }
        Array.Sort(choices);
        long most = choices[^1], at99Percent = choices[LargeBattleSteps * 99 / 100];
        TestContext.WriteLine($"Choices a step: median {choices[LargeBattleSteps / 2]}, 99% {at99Percent}, most {most}. Full collections: {GC.CollectionCount(2) - full}");

        Assert.IsGreaterThan(0, choices.Sum());
        Assert.IsLessThanOrEqualTo(ChoicesInAStepAt99Percent, at99Percent);
        Assert.IsLessThanOrEqualTo(MostChoicesInAStep, most);
        Assert.AreEqual(blocking, GC.GetGCMemoryInfo(GCKind.FullBlocking).Index, "A full collection stopped the game. One in the background may happen.");
    }

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("Slow")]
    public void WorkInTurnsChangesNothingWhereFewWantToDecideAtOnce()
    {
        Assert.AreSequenceEqual(Play(new TurnOptions { Least = int.MaxValue }), Play(new TurnOptions()));

        static byte[] Play(TurnOptions turns)
        {
            using Battle battle = Battle.Create(50, turns: turns);
            for (int step = 0; step < 300; step++)
            {
                battle.World.StepWithoutErrors();
                battle.Replenish();
            }
            StateSnapshot snapshot = battle.World.CreateSnapshot();
            battle.World.CopyTo(snapshot);
            using MemoryStream json = new();
            using (Utf8JsonWriter writer = new(json))
            {
                snapshot.Write(writer);
            }
            return json.ToArray();
        }
    }
}
