// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Definitions;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Tests.Scenes;

public sealed partial class ScenesTests
{
    private const string Yard = """[{ "id": "yard", "min": [40, 0, -10], "max": [100, 6, 10] }]""";

    private const string Ambush = """
        { "id": "a", "skippable": true, "roles": { "thief": { "what": "man", "at": [80, 0, 0] }, "mage": { "what": "hero", "at": [82, 0, 0], "facing": 90, "held": false } }, "steps": [
            { "command": "walk", "who": ["thief", "mage"], "to": [70, 0, 0], "speed": 5 }, { "wait": 1 }],
          "afterwards": [{ "command": "say", "text": "over" }] }
        """;

    private void TakeRegions()
    {
        _regions?.Dispose();
        _regions = _map is null ? null : new WorldRegions(_world, _map, _levels, new RegionOptions
        {
            Awake = ReachShape.Round(20),
            Regions = new(ReachShape.Round(25), ReachShape.Round(30), KeptSeconds: 1, RecheckDistance: 0.5f),
        });
        _regions?.AddSource(_hero);
    }

    // As a host does, which brings each region at once.
    private void StepRegions()
    {
        if (_regions is null)
        {
            return;
        }
        // What is wanted is not in the save, and this is a new world in each step.
        _regions.Update();
        foreach (string region in _regions.WantedRegions.Concat(_regions.RegionsToBring).Where(region => !_regions.IsLoaded(region)).ToList())
        {
            _regions.MarkLoaded(region);
        }
        while (_regions.TryLetGo(static _ => false, out _))
        {
        }
        _regions.Update();
    }

    private bool IsThere(string region) => _regions!.IsLoaded(region) || _regions.RegionsToBring.Contains(region);

    private int _entered;

    private int CountEntities()
    {
        List<EntityId> found = [];
        _world.View.FindNear(default, 1000, found);
        return found.Count;
    }

    // The hero stands far from them, so nothing would be awake where they are.
    [TestMethod]
    [DataRow("finish", "a Finished", "over")]
    [DataRow("skip", "a Skipped", "over")]
    [DataRow("stop", "a BrokenOff", "over")]
    public void ASceneMakesItsActorsFarFromThePartyAndLeavesNothingOfThem(string how, params string[] told)
    {
        _yard = Yard;
        _entities = """{ "id": "hero", "body": { "radius": 0.3, "height": 1.8 }, "rules": { "party": { "rule": "groups:belongs", "to": "party", "what": "party" } } }, { "id": "party", "isGroup": true },""";
        _moreAbilities = """{ "id": "call", "targets": "self", "leaves": { "create": "man", "until": [] } },""";
        Start(Ambush);
        Run(3);
        int before = CountEntities();
        Assert.IsFalse(IsThere("yard"));
        Play("a");
        RunUntil(() => Find("thief") != default);
        Assert.IsTrue(_world.View.IsAway(Find("thief")) || X("thief") > 79);
        RunUntil(() => CountWalks(_world.View) == 2);
        Assert.AreEqual((false, false), (_world.View.IsAway(Find("thief")), _world.View.IsAway(Find("mage"))));
        Assert.IsFalse(_world.View.TryGetGroup(Find("mage"), out _));
        Assert.IsNull(_abilities.Use(_world, Find("mage"), _abilities.Find(new("call"))!, new(Find("mage"))));
        Run(3);
        Assert.IsLessThan(80, X("thief"));
        Assert.AreEqual(before + 3, CountEntities());
        if (how == "skip")
        {
            _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a")));
        }
        else if (how == "stop")
        {
            _world.Request(_scenes.Stop, new StopScene(_world.Entity, new("a")));
        }
        RunUntil(() => _told.Count == 2);

        Assert.AreSequenceEqual(told.Order(), _told.Order());
        AssertNothingIsLeftOfAStage(before);
        Run(20);
        Assert.IsFalse(IsThere("yard"));
        Play("a");
        RunUntil(() => Find("thief") != default);
    }

    private void AssertNothingIsLeftOfAStage(int bodies)
    {
        Assert.AreEqual((default, default, bodies), (Find("thief"), Find("mage"), CountEntities()));
        List<EntityId> left = [];
        _world.View.FindRules(_world.Entity, left);
        Assert.IsEmpty(left);
    }

    [TestMethod]
    [DataRow("guard is not free", Yard, "80, 0, 0")]
    [DataRow("place is nowhere", Yard, "300, 0, 0")]
    [DataRow("stop", Yard, "80, 0, 0")]
    public void ASceneThatDoesNotGetReadyLeavesNothingBehind(string how, string yard, string at)
    {
        _yard = yard;
        Start($$"""{ "id": "a", "emptyStage": {}, "roles": { "guard": {}, "thief": { "what": "man", "at": [{{at}}] }, "mage": { "what": "man", "at": [80, 0, 3] } }, "steps": [{ "wait": 1 }], "afterwards": [{ "command": "say", "text": "over" }] }""");
        Run(3);
        int before = CountEntities();
        Play("a");
        Run(1);
        Assert.IsTrue(LevelScenes.IsOn(_world.View, new("a")));
        List<RunningScene> running = [];
        _scenes.FindRunning(_world.View, running);
        Assert.AreEqual("scenes:not-ready", running[0].WaitsFor?.Kind.Value);
        if (how == "stop")
        {
            _world.Request(_scenes.Stop, new StopScene(_world.Entity, new("a")));
        }
        else if (how == "guard is not free")
        {
            _busy.Add("guard");
        }
        for (int step = 0; LevelScenes.IsOn(_world.View, new("a")); step++)
        {
            Assert.IsLessThan(12 * TicksPerSecond, step);
            Run(1);
        }
        Run(1);

        AssertNothingIsLeftOfAStage(before);
        AssertTold();
        Run(20);
        Assert.IsFalse(IsThere("yard"));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ASceneInARegionApartFromThatOfThePartyIsRefusedAtOnce(bool isApart)
    {
        _yard = isApart ? Yard.Replace("\"id\"", "\"apart\": [\"hall\"], \"id\"", StringComparison.Ordinal) : Yard;
        Start(Ambush.Replace("\"hero\"", "\"man\"", StringComparison.Ordinal).Replace("\"skippable\"", "\"waits\": 60, \"skippable\"", StringComparison.Ordinal));
        Run(3);

        Assert.AreEqual(isApart ? "scenes:stage-apart" : null, _world.View.Check(new Attach(_world.Entity, new PlayScene(new("a"))))?.Kind.Value);
    }

    // A fight that is stopped goes on where it was, and nobody has moved, not even who slept before.
    [TestMethod]
    [DataRow("")]
    [DataRow(""" "at": [0, 0, 0], "within": 500, "things": true """)]
    public void EverybodyWithoutAPartIsAwayDuringASceneAndBackAsTheyWere(string stage)
    {
        _entities = """{ "id": "ball", "projectile": { "speed": 5, "seconds": 9, "radius": 0.2 } },""";
        _moreAbilities = """
            { "id": "call", "targets": "self", "leaves": { "create": "man", "until": "user" } },
            { "id": "hurl", "targets": "enemy", "range": { "most": 30 }, "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "attach": { "rule": "safe" }, "to": "target" }] },
            { "id": "doom", "targets": "enemy", "range": { "most": 30 }, "do": [{ "delayed": { "after": 3, "do": [{ "attach": { "rule": "safe" }, "to": "target" }] } }] },
            """;
        Start($$"""
            { "id": "a", "emptyStage": { {{stage}} }, "takesCamera": "activator", "takesControl": "activator", "roles": { "activator": {}, "thief": { "what": "man", "at": [0, 0, -3] } },
              "steps": [{ "look": "thief", "from": "left", "seconds": 0.1 }, { "wait": 5 }] }
            """);
        EntityId room = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Sphere(3), new Vector3(0, 0, 3)) });
        EntityId sleeper = _world.Create(new NewEntity { Name = new("sleeper"), Body = new(0.3f, 1.8f), Place = new(new Vector3(3, 0, 0)), States = [_life.WithFull()] });
        Run(1);
        _world.Leave(sleeper, staysInVolumes: true);
        foreach (string ability in new[] { "call", "hurl", "doom" })
        {
            Assert.IsNull(_abilities.Use(_world, Find("captain"), _abilities.Find(new(ability))!, new(ability == "call" ? Find("captain") : Find("guard"))));
            Run(2);
        }
        List<EntityId> there = [];
        _world.View.FindNear(default, 1000, there);
        List<EntityId> inside = [];
        _world.View.FindInside(room, inside);
        Assert.HasCount(2, inside);
        _entered = 0;
        string before = Describe(there);
        Assert.HasCount(5, there);
        Assert.IsTrue(_world.View.TryGetGroup(_hero, out EntityId group) && _world.View.GetLeader(group) == _hero);

        Play("a");
        RunUntil(() => Find("thief") != default && !_world.View.IsAway(Find("thief")));
        List<EntityId> now = [];
        for (int step = 0; step < 40; step++)
        {
            _world.View.FindNear(default, 1000, now);
            Assert.AreSequenceEqual([Find("thief")], now);
            Assert.AreEqual((stage.Contains("things", StringComparison.Ordinal), false), (_world.View.IsAway(room), _world.View.IsAway(Find("left"))));
            Assert.AreEqual((0, _hero), (CountShots(), _world.View.GetLeader(group)));
            Run(1);
        }
        Assert.AreEqual(before, Describe(there));
        Assert.IsTrue(_scenes.TryGetCamera(_world.View, _hero, out _));
        Assert.AreEqual("scenes:has-party", WorldRecord.Check(_world, [_hero, _friend])?.Kind.Value);
        Assert.AreEqual(0, CountSafe());

        _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a")));
        Run(1);
        AssertTold("a Skipped");
        AssertNothingIsLeftOfAStage(5);
        Assert.AreEqual((before, 1, _hero), (Describe(there), CountShots(), _world.View.GetLeader(group)));
        Assert.AreEqual((true, false, 0), (_world.View.IsAway(sleeper), _world.View.IsAway(room), _entered));
        RunUntil(() => CountSafe() == 2);
        Assert.IsEmpty(_warnings);

        string Describe(List<EntityId> all) => string.Join('\n', all.Select(who => $"{who} {_world.View.GetPlace(who)} {_world.View.GetFacing(who)}"));
    }

    private int CountShots()
    {
        List<EntityId> shots = [];
        _world.View.FindProjectiles(default, 1000, shots);
        return shots.Count;
    }

    // No step has more to do than it can, and the player sees nobody vanish who is near.
    [TestMethod]
    public void OfALargeCrowdTheFarthestLeaveFirstAndAFewComeBackInEachStep()
    {
        Start("""{ "id": "a", "emptyStage": {}, "takesCamera": "activator", "roles": { "activator": {} }, "steps": [{ "wait": 0.3 }], "afterwards": [{ "command": "face", "who": "captain", "at": "left" }] }""");
        List<EntityId> crowd = [];
        for (int number = 0; number < 126; number++)
        {
            crowd.Add(_world.Create(new NewEntity { Body = new(0.3f, 1.8f), Place = new(new Vector3(12 + (number * 0.6f), 0, 0)), States = [_life.WithFull()] }));
        }
        Run(1);
        Play("a");
        Run(1);
        Assert.AreEqual((100, false, true), (CountEntities(), _world.View.IsAway(_hero), _world.View.IsAway(crowd[^1])));
        Run(1);
        Assert.AreEqual(0, CountEntities());

        RunUntil(() => _told.Count == 1);
        Assert.AreEqual((11, false, false, false), (CountEntities(), _world.View.IsAway(_hero), _world.View.IsAway(_friend), _world.View.IsAway(Find("captain"))));
        Run(1);
        Assert.AreEqual((19, false), (CountEntities(), _world.View.IsAway(Find("guard"))));
        Run(14);
        Assert.AreEqual(130, CountEntities());
    }

    // Those whom the scene has sent off are in the save, and its actors are not. One whom it has removed is not made again.
    [TestMethod]
    public void ASceneWithActorsGoesOnAfterASaveAtAWaypoint()
    {
        Start("""
            { "id": "a", "emptyStage": { "at": [-10, 0, 0], "within": 3 }, "roles": { "thief": { "what": "man", "at": [-10, 0, 0] }, "mage": { "what": "man", "at": [-10, 0, 2] } },
              "steps": [{ "command": "remove", "who": "mage" }, { "audio": { "name": "hum", "sound": "low", "at": [4, 1, 0] } }, { "command": "walk", "who": "thief", "to": "left", "speed": 2 }] }
            """);
        Play("a", default);
        Run(8);
        List<SceneAudio> sounds = [];
        _scenes.FindAudio(_world.View, sounds);
        long hums = _world.Tick - Assert.ContainsSingle(sounds).Began;
        float reached = X("thief");
        Assert.AreEqual((true, false, false), (_world.View.IsAway(Find("captain")), _world.View.IsAway(Find("guard")), _world.View.IsAway(_hero)));
        Assert.IsNull(WorldRecord.Check(_world, [_hero, _friend]));

        byte[] save = WorldRecord.Take(_world, []).ToJson();
        Take(WorldRecord.FromJson(save).CreateWorld(_schema, navigator: FlatGround.CreateNavigator(), logger: new Warnings(_warnings)));
        _levels.Create(_world, "cave");
        Run(1);
        Assert.AreEqual((default, false), (Find("thief"), _world.View.IsAway(Find("captain"))));
        RunUntil(() => _world.View.Exists(Find("thief")) && !_world.View.IsAway(Find("thief")));
        Assert.AreEqual((default, reached), (Find("mage"), X("thief")));
        _scenes.FindAudio(_world.View, sounds);
        Assert.AreEqual(hums, _world.Tick - Assert.ContainsSingle(sounds).Began);
        RunUntil(() => _told.Count == 1);

        AssertTold("a Finished");
        Assert.AreEqual((default, -10), (Find("thief"), X("captain")));
        Assert.IsEmpty(_warnings);
    }

    // The hero sets out while their friend is away for the scene, which their leaving breaks off, or which goes on without them.
    [TestMethod]
    [DataRow("activator", "", "a BrokenOff")]
    [DataRow("thief", """ "what": "man", "at": [84, 0, 3] """, "a Finished")]
    public void WhoIsAwayForASceneTravelsAlong(string onStage, string role, string told)
    {
        _yard = Yard;
        Start($$"""{ "id": "a", "emptyStage": {}, "roles": { "{{onStage}}": { {{role}} } }, "steps": [{ "attach": { "rule": "safe" }, "to": "{{onStage}}" }, { "wait": 3 }] }""");
        Run(3);
        Play("a");
        RunUntil(() => _world.View.IsAway(_friend));
        using Journeys journeys = new(_world, _regions!, _arrivals!, new JourneyOptions());
        Assert.IsTrue(journeys.TryBegin(_hero, new JourneyPlace(new Vector3(80, 0, 0), "yard"), out Refusal? why), why?.Reason);
        // Without a save in each step, which a journey refuses.
        for (int step = 0; journeys.IsTravelling || _told.Count == 0; step++)
        {
            Assert.IsLessThan(10 * TicksPerSecond, step);
            StepRegions();
            journeys.Update();
            _world.Step();
            _world.Events.Deliver();
            Assert.IsEmpty(_world.Errors, string.Join('\n', _world.Errors));
        }

        AssertTold(told);
        Assert.AreEqual((false, false), (_world.View.IsAway(_hero), _world.View.IsAway(_friend)));
        Assert.AreEqual(80, _world.View.GetPlace(_hero).Position.X, 2);
        Assert.AreEqual(80, _world.View.GetPlace(_friend).Position.X, 2);
    }

    // The thief stands near the way to a cellar that is never there together with the hall in which the party was.
    [TestMethod]
    public void ThePartyThatIsAwayForASceneKeepsItsGround()
    {
        _yard = """[{ "id": "yard", "min": [40, 0, -10], "max": [100, 6, 10], "links": [{ "to": "cellar", "at": [100, 0, 0] }] }]""";
        _cellar = """[{ "id": "cellar", "min": [100, 0, -10], "max": [140, 6, 10], "apart": ["hall"] }]""";
        Start("""{ "id": "a", "emptyStage": {}, "roles": { "thief": { "what": "man", "at": [90, 0, 0] } }, "steps": [{ "wait": 3 }] }""");
        Run(3);
        Play("a");
        for (int step = 0; _told.Count == 0; step++)
        {
            Assert.IsLessThan(10 * TicksPerSecond, step);
            Run(1);
            Assert.AreEqual((true, false), (IsThere("hall"), IsThere("cellar")), $"{step}");
        }

        AssertTold("a Finished");
        Assert.IsFalse(_world.View.IsAway(_hero));
    }

    private void AddCrowd(int count)
    {
        for (int number = 0; number < count; number++)
        {
            _world.Create(new NewEntity { Body = new(0.3f, 1.8f), Place = new(new Vector3(3, 0, number - 6)), States = [_life.WithFull()] });
        }
        Run(1);
    }

    // The guard is farther than the crowd, so they would come back later.
    [TestMethod]
    public void WhoIsNeededByTheSceneThatFollowsIsBackForIt()
    {
        Start("""
            { "id": "a", "emptyStage": {}, "steps": [{ "wait": 0.3 }], "afterwards": [{ "command": "play", "scene": "b" }] },
            { "id": "b", "roles": { "guard": {} }, "steps": [{ "wait": 0.1 }] }
            """);
        AddCrowd(12);
        Play("a");
        RunUntil(() => _told.Count == 2);

        AssertTold("a Finished", "b Finished");
        Assert.IsEmpty(_warnings);
    }

    // The thief of the first is the last that it makes, two steps after the other scene has asked.
    [TestMethod]
    [DataRow("", "a Finished")]
    [DataRow(""" "waits": 20, """, "a Finished", "b Finished")]
    public void OfTwoScenesWithTheSameActorTheSecondIsRefusedOrWaits(string waits, params string[] told)
    {
        string others = string.Concat(Enumerable.Range(1, 8).Select(static number => $$""" "other{{number}}": { "what": "man", "at": [{{number}}, 0, 6] }, """));
        Start($$"""
            { "id": "a", "roles": { {{others}} "thief": { "what": "man", "at": [0, 0, 8] } }, "steps": [{ "wait": 0.5 }] },
            { "id": "b", {{waits}} "roles": { "thief": { "what": "man", "at": [20, 0, 8] } }, "steps": [{ "wait": 0.5 }] }
            """);
        Run(1);
        Play("a");
        Play("b");
        List<string> places = [];
        for (int step = 0; step < 4 * TicksPerSecond; step++)
        {
            Run(1);
            if (Find("thief") != default && !_world.View.IsAway(Find("thief")))
            {
                places.Add($"{X("thief"):0}");
            }
        }

        AssertTold(told);
        Assert.AreSequenceEqual(told.Length == 1 ? ["0"] : ["0", "20"], places.Distinct());
        Assert.AreEqual(default, Find("thief"));
    }

    // The second has begun before all are back whom the first has sent off.
    [TestMethod]
    [DataRow("breaks it off", "a BrokenOff")]
    [DataRow("follows", "a Finished")]
    public void WhomTheNextEmptyStageDoesWithoutStaysAwayForIt(string how, string told)
    {
        _entities = """{ "id": "ball", "projectile": { "speed": 5, "seconds": 9, "radius": 0.2 } },""";
        _moreAbilities = """{ "id": "hurl", "targets": "enemy", "range": { "most": 30 }, "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "attach": { "rule": "safe" }, "to": "target" }] },""";
        Start($$"""
            { "id": "a", "emptyStage": { "things": true }, "roles": { "activator": {} }, "steps": [{ "attach": { "rule": "safe" }, "to": "activator" }, { "wait": 0.5 }]{{(how == "follows" ? """, "afterwards": [{ "command": "play", "scene": "b" }]""" : "")}} },
            { "id": "b", "priority": 1, "emptyStage": { "things": true }, "roles": { "activator": {} }, "steps": [{ "attach": { "rule": "safe" }, "to": "activator" }, { "command": "say", "text": "on" }, { "wait": 2 }] }
            """);
        EntityId room = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Sphere(3), new Vector3(0, 0, 3)) });
        AddCrowd(30);
        Assert.IsNull(_abilities.Use(_world, Find("captain"), _abilities.Find(new("hurl"))!, new(Find("guard"))));
        Run(2);
        Assert.AreEqual((34, 1), (CountEntities(), CountShots()));
        Play("a");
        RunUntil(() => CountEntities() == 1);
        if (how != "follows")
        {
            Play("b");
        }
        RunUntil(() => _told.Contains("on") && _told.Contains(told));
        for (int step = 0; step < TicksPerSecond; step++)
        {
            Assert.AreEqual((1, 0, false, true), (CountEntities(), CountShots(), _world.View.IsAway(_hero), _world.View.IsAway(room)), $"{step}");
            Run(1);
        }
        RunUntil(() => _told.Contains("b Finished"));
        Run(5);

        Assert.AreEqual((34, 1, false), (CountEntities(), CountShots(), _world.View.IsAway(room)));
        AssertNothingIsLeftOfAStage(34);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WhomASceneNamesAfterwardsIsBackForItAlsoIfAnotherEmptyStageIsOpen()
    {
        Start("""
            { "id": "a", "emptyStage": {}, "roles": { "activator": {} }, "steps": [{ "attach": { "rule": "safe" }, "to": "activator" }, { "wait": 5 }], "afterwards": [{ "command": "face", "who": "guard", "at": "left" }] },
            { "id": "b", "priority": 1, "emptyStage": {}, "roles": { "activator": {} }, "steps": [{ "attach": { "rule": "safe" }, "to": "activator" }, { "wait": 1 }] }
            """);
        float before = _world.View.GetFacing(Find("guard"));
        Play("a");
        RunUntil(() => CountEntities() == 1);
        Play("b");
        RunUntil(() => _told.Contains("a BrokenOff"));
        Assert.IsTrue(_world.View.IsAway(_friend));
        Run(1);
        Assert.AreEqual((1, true), (CountEntities(), _world.View.IsAway(Find("guard"))));
        RunUntil(() => _told.Contains("b Finished"));

        Assert.AreNotEqual(before, _world.View.GetFacing(Find("guard")));
        Assert.IsFalse(_world.View.IsAway(Find("guard")));
        Assert.IsEmpty(_warnings);
    }
}
