// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ore.Benchmarks;
using Ore.Benchmarks.Scenes;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Scenes.Tests;

[TestClass]
public sealed class SceneTests
{
    // The walk over the heap reaches tables of the whole process, which other scenes would fill meanwhile.
    [TestMethod]
    [DoNotParallelize]
    public void ComingBackToARegionLeavesNothingBehind()
    {
        const int Returns = 60;
        // For buffers that still double now and then. It is less than 350 bytes for each return.
        const long Slack = 16_000;
        using Regions scene = Regions.Create(60);
        WorldView view = scene.World.View;
        bool IsSomebodyAwakeInTheFirst() => scene.People.Any(who => !view.IsAway(who) && view.GetPlace(who).Position.X < 32);
        void Travel(float to)
        {
            scene.World.PutBodies([.. scene.People.Take(3).Select((who, index) => new BodyPlacement(who, new NavigationPlace(new Vector3(to + (index * 8), 0, 8))))]);
            for (int step = 0; step < 60; step++)
            {
                scene.World.StepWithoutErrors();
                scene.Replenish();
            }
        }

        IReadOnlyDictionary<string, HeapWalk.Held> early = new Dictionary<string, HeapWalk.Held>();
        for (int count = 1; count <= Returns; count++)
        {
            Travel(104);
            Assert.IsFalse(IsSomebodyAwakeInTheFirst());
            Travel(8);
            Assert.IsTrue(IsSomebodyAwakeInTheFirst());
            if (count == 10)
            {
                early = HeapWalk.Of(scene);
            }
        }
        (string Field, long Bytes)[] grown = [.. HeapWalk.Of(scene).Select(one => (one.Key, Bytes: one.Value.Bytes - early.GetValueOrDefault(one.Key).Bytes)).OrderByDescending(static one => one.Bytes)];

        Assert.IsLessThanOrEqualTo(Slack, grown.Sum(static one => one.Bytes), string.Join(", ", grown.Take(5).Select(static one => $"{one.Field} {one.Bytes}")));
    }

    [TestMethod]
    public void EachOutcomeOfTheArenaComesAbout()
    {
        using Arena arena = Arena.Create(60);
        for (int step = 0; step < 600; step++)
        {
            arena.World.StepWithoutErrors();
            arena.Replenish();
        }
        Assert.IsEmpty(arena.Outcomes.Where(static outcome => outcome.Value == 0).Select(static outcome => outcome.Key), string.Join(", ", arena.Outcomes));
        Assert.IsEmpty(arena.Wrong);
    }

    [TestMethod]
    public void TheDeckOfTheMoversIsWalkedOnWhileItMoves()
    {
        using Movers movers = Movers.Create(60);
        int walked = 0;
        for (int step = 0; step < 400; step++)
        {
            movers.World.StepWithoutErrors();
            walked += movers.WalkersOnTheWay;
            movers.Replenish();
        }
        Assert.IsGreaterThan(200, walked);
    }

    [TestMethod]
    public void TheRidersWalkAndFightWhileTheirPlatformsMove()
    {
        using Riders riders = Riders.Create(120);
        for (int step = 0; step < 400; step++)
        {
            riders.World.StepWithoutErrors();
            riders.Replenish();
        }
        Assert.IsEmpty(riders.Outcomes.Where(static outcome => outcome.Value == 0).Select(static outcome => outcome.Key), string.Join(", ", riders.Outcomes));
    }

    [TestMethod]
    public void EveryWayOfAShotComesAboutInTheSpells()
    {
        using Spells spells = Spells.Create(40);
        for (int step = 0; step < 1000; step++)
        {
            spells.World.StepWithoutErrors();
            spells.Replenish();
        }
        Assert.IsEmpty(spells.Outcomes.Where(static outcome => outcome.Value == 0).Select(static outcome => outcome.Key), string.Join(", ", spells.Outcomes));
    }

    [TestMethod]
    public void EachWayOfARagdollComesAboutAmongTheTumblers()
    {
        using Tumblers tumblers = Tumblers.Create(24);
        for (int step = 0; step < 400; step++)
        {
            tumblers.World.StepWithoutErrors();
            tumblers.Replenish();
        }
        Assert.IsEmpty(tumblers.Outcomes.Where(static outcome => outcome.Value == 0).Select(static outcome => outcome.Key), string.Join(", ", tumblers.Outcomes));
    }

    [TestMethod]
    public void SpellsThatWereSavedAndLoadedInFlightGoOnAsThoseThatWereNot()
    {
        using Spells played = Spells.Create(40);
        using Spells loaded = Spells.Create(40);
        void Play(int steps)
        {
            foreach (Spells one in new[] { played, loaded })
            {
                for (int step = 0; step < steps; step++)
                {
                    one.World.StepWithoutErrors();
                    one.Replenish();
                }
            }
        }

        Play(200);
        for (int save = 0; save < 10; save++)
        {
            played.World.StepPaused();
            played.World.Events.Deliver();
            loaded.SaveAndLoad();
            Assert.IsEmpty(loaded.World.LoadProblems);
            Play(37);
            Assert.AreEqual(WithoutRevisions(played.World), WithoutRevisions(loaded.World), $"after save {save + 1}");
        }
    }

    [TestMethod]
    public void TwoLargeCompaniesCanMeet()
    {
        using Company company = Company.Create(100);
        for (int step = 0; step < 12; step++)
        {
            company.World.StepWithoutErrors();
            company.Replenish();
        }
    }

    [TestMethod]
    [DataRow(250, true)]
    [DataRow(900, false)]
    public void ALairThatWasSavedAndLoadedGoesOnAsOneThatWasNot(int from, bool isWhileSomebodySleeps)
    {
        using Lair played = Lair.Create();
        using Lair loaded = Lair.Create();
        int at = from;
        Play(played, from);
        while (played.Sleeping > 0 != isWhileSomebodySleeps && at < from + 1000)
        {
            Play(played, 1);
            at++;
        }
        Play(loaded, at);
        for (int more = 0; more < 1000 && loaded.Sleeping > 0 != isWhileSomebodySleeps; more++)
        {
            Play(played, 1);
            Play(loaded, 1);
        }
        Assert.AreEqual(isWhileSomebodySleeps, loaded.Sleeping > 0);
        played.World.StepPaused();
        played.World.Events.Deliver();
        loaded.SaveAndLoad();
        Assert.IsEmpty(loaded.World.LoadProblems);
        Play(played, 400);
        Play(loaded, 400);

        CollectionAssert.AreEqual(StateOf(played.World), StateOf(loaded.World));
    }

    private static void Play(Lair lair, int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            lair.World.StepWithoutErrors();
            lair.Replenish();
        }
    }

    // Without the variants of the volley, in which nothing is refused for a reason that the volley does not have.
    public static IEnumerable<object[]> ScenesWithRefusals => SceneList.All.Where(static scene => scene.Name is not ("VolleyCover" or "VolleyGuards")).Select(static scene => new object[] { scene.Name });

    [TestMethod]
    [TestCategory("Slow")]
    [DynamicData(nameof(ScenesWithRefusals))]
    public void SceneGoesTheSameWhetherRefusalsSayWhyOrNot(string name)
    {
        CollectionAssert.AreEqual(StateAfter(name, alwaysSaysWhy: true), StateAfter(name, alwaysSaysWhy: false));
    }

    private static byte[] StateAfter(string name, bool alwaysSaysWhy)
    {
        SceneKind kind = SceneList.All.Single(scene => scene.Name == name);
        using IScene scene = kind.Create(kind.People, 1);
        World world = scene.World;
        world.AlwaysSaysWhy = alwaysSaysWhy;
        for (int step = 0; step < 300; step++)
        {
            world.StepWithoutErrors();
            scene.Replenish();
        }
        return StateOf(world);
    }

    // A load counts as a change of the ground where something blocks it, and each walk then checks its way once.
    private static string WithoutRevisions(World world) => Regex.Replace(Encoding.UTF8.GetString(StateOf(world)), "\"Revision\":[0-9]+", "");

    private static byte[] StateOf(World world)
    {
        world.StepPaused();
        Assert.IsEmpty(world.Errors);
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }
}
