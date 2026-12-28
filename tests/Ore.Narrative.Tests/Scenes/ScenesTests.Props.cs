// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Physics.Bepu;
using Ore.Presentation.Bodies;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Saves;
using Ore.Simulation.Staging;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.Scenes;

/// <content>Things that a scene hands from one to another.</content>
public sealed partial class ScenesTests
{
    private StagedProps _props = null!;
    private BepuSolidGround? _ground;
    private EntityDefinitions _entityDefinitions = null!;
    private string _captain = "man";
    private string _swordFalls = "";

    // Where the only prop is now, as the simulation has it, and how large.
    private (Vector3 At, float Scale)? FindProp()
    {
        List<StagedPropInWorld> found = [];
        _props.Find(_world.View, found);
        if (found.Count == 0)
        {
            return null;
        }
        StagedPropInWorld prop = Assert.ContainsSingle(found);
        return (prop.GetPoint(prop.Start, prop.End, SecondsSince(prop.Since)), prop.GetScale(SecondsSince(prop.ScaleSince)));

        float SecondsSince(long tick) => (_world.Tick - tick) / (float)TicksPerSecond;
    }

    private static void AssertAt(Vector3 expected, (Vector3 At, float Scale)? prop, float within = 0.05f) =>
        Assert.IsLessThan(within, Vector3.Distance(expected, prop!.Value.At), $"{prop} and not {expected}");

    [TestMethod]
    public void AShotIsCaughtGoesAlongWithTheHandAndIsThrownBack()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": {}, "arrow": { "what": "dart" } }, "steps": [{ "timeline": { "seconds": 8, "entries": [
              { "time": 0, "command": "put", "who": "captain", "at": [9, 0, 3] },
              { "effectTime": 2, "moment": "caught", "command": "use", "who": "captain", "ability": "throw", "target": "activator",
                "outcome": "stays", "at": { "of": "activator", "bone": "hand_r" }, "as": "arrow" },
              { "time": "caught + 0.5", "command": "walk", "who": "activator", "to": "left", "speed": 2 },
              { "effectTime": "caught + 3", "command": "bring", "who": "arrow", "to": "captain", "seconds": 0.5, "outcome": "hit", "harm": 20 }
            ] } }] }
            """);
        Play("a");
        RunUntil(() => FindProp() is not null);
        Run(2);
        Assert.IsInRange(1, 8, FindProp()!.Value.At.X);
        Run(15);
        AssertAt(_world.View.GetPlace(_hero).Position + new Vector3(0, 1.35f, 0), FindProp());
        Assert.IsLessThan(-0.5f, FindProp()!.Value.At.X);
        Assert.IsEmpty(_blows);
        RunUntil(() => _blows.Count > 0);

        CollectionAssert.AreEquivalent((string[])["Hit ", "harmed 20"], _blows, string.Join(", ", _blows));
        Assert.AreEqual(8.7f, _struckAt.X, 0.05f);
        Assert.IsNull(FindProp());
        Assert.IsEmpty(_warnings);
    }

    // It flies from the hero, who stands at x 0, to the captain, and one that is dropped falls straight down.
    [TestMethod]
    [DataRow(""" "command": "bring", "who": "sword", "to": "captain", "seconds": 0.5, "outcome": "blocked" """, "Blocked ", 0f, 7.1f)]
    [DataRow(""" "command": "bring", "who": "sword", "to": "captain", "seconds": 0.5, "outcome": "missed" """, "Missed ", null, null)]
    [DataRow(""" "command": "bring", "who": "sword", "to": [4, 1, 3], "seconds": 0.5, "height": 1 """, null, 1f, 4f)]
    [DataRow(""" "command": "bring", "who": "sword", "to": { "between": [[1, 3, 3], "captain"] }, "seconds": 0.5 """, null, 1.95f, 5f)]
    [DataRow(""" "command": "bring", "who": "sword", "to": { "of": "captain", "right": -2, "up": 0.25 }, "seconds": 0.5 """, null, 1.2f, 11f)]
    [DataRow(""" "command": "drop", "who": "sword" """, null, 0f, 0f)]
    public void APropEndsWhereItIsBroughtOrFalls(string entry, string? told, float? height, float? x)
    {
        Start($$"""
            { "id": "a", "roles": { "captain": {}, "activator": {}, "sword": { "what": "lever", "on": "activator" } },
              "steps": [{ "command": "put", "who": "captain", "at": [9, 0, 3] }, { "wait": 0.5 }, { {{entry}} }, { "wait": 4 }] }
            """);
        Play("a");
        RunUntil(() => FindProp() is not null);
        AssertAt(new(0, 0.9f, 3), FindProp());
        Run(40);

        Assert.AreSequenceEqual(told is null ? [] : [told], _blows);
        if (height is { } up)
        {
            AssertAt(new(x!.Value, up, 3), FindProp(), within: 0.1f);
        }
        else
        {
            Assert.IsNull(FindProp());
        }
        Assert.IsEmpty(_warnings);
    }

    // A sword from the hand of the captain, or a bolt that they block. Run saves and loads the world after each step, and the other one plays on without that.
    [TestMethod]
    [DataRow("blade", """ "command": "drop", "who": "blade" """)]
    [DataRow("bolt", """ "command": "bring", "who": "bolt", "to": "captain", "seconds": 0.5, "outcome": "blocked" """)]
    public void APropWithABoxFallsAsABodyAndLiesFlatAlsoAfterALoad(string prop, string entry)
    {
        _captain = "knight";
        const string Falls = """ "falls": { "size": [0.1, 0.04, 1], "center": [0, 0, 0.4] } """;
        _entities = $$"""{ "id": "bolt", "projectile": { "speed": 10, "seconds": 3 }, {{Falls}} }, """;
        _swordFalls = $", {Falls}";
        _ground = new();
        _ground.Add(1, [new(-50, 0, -50), new(50, 0, -50), new(50, 0, 50), new(-50, 0, 50)], [0, 2, 1, 0, 3, 2], Vector3.Zero, Quaternion.Identity);
        string role = prop == "blade" ? """ "blade": { "standsFor": "main_hand", "of": "captain" } """ : """ "bolt": { "what": "bolt", "on": "activator" } """;
        Start($$"""{ "id": "a", "roles": { "captain": {}, "activator": {}, {{role}} }, "steps": [{ "wait": 0.5 }, { {{entry}} }, { "wait": 9 }] }""");
        Play("a");
        RunUntil(() => FindTumble(_world) is { Position.Y: < 0.8f });
        World other = Load(Save());
        Run(60);
        for (int step = 0; step < 60; step++)
        {
            other.Step();
        }

        PropTumble lies = FindTumble(_world)!.Value;
        Assert.AreEqual(lies, FindTumble(other));
        Assert.IsInRange(1, 8, _blows.Count(static told => told == "bounced"));
        Assert.AreEqual("rests", _blows[^1]);
        Assert.AreEqual(0.02f, lies.Position.Y, 0.01f);
        Assert.AreEqual(0, Vector3.Transform(Vector3.UnitZ, lies.Orientation).Y, 0.02f);
        Assert.IsEmpty(_warnings);
    }

    // From the captain at x 9 to the hero at x 0: as it hangs in the air, on its way, in the hand that has caught it, and off whoever blocks it. Whoever let it fly has gone elsewhere once it is there.
    [TestMethod]
    [DataRow(""" "command": "use", "who": "captain", "ability": "throw", "target": "activator", "outcome": "stays", "at": [4, 2, 3], "as": "bolt" """, 20)]
    [DataRow(""" "command": "bring", "who": "bolt", "to": [4, 2, 3], "seconds": 0.5 """, 20)]
    [DataRow(""" "command": "bring", "who": "bolt", "to": [-4, 2, 3], "seconds": 3 """, 3)]
    [DataRow(""" "command": "bring", "who": "bolt", "to": { "of": "activator", "bone": "hand_r" }, "seconds": 0.5 """, 20)]
    [DataRow(""" "command": "bring", "who": "bolt", "to": "activator", "seconds": 0.5, "outcome": "blocked" """, 20)]
    public void AShotThatIsDroppedBeginsToFallAsItPointed(string entry, int z)
    {
        _entities = """{ "id": "bolt", "projectile": { "speed": 10, "seconds": 3 }, "falls": { "size": [0.1, 0.04, 1] } }, """;
        _ground = new();
        _ground.Add(1, [new(-50, 0, -50), new(50, 0, -50), new(50, 0, 50), new(-50, 0, 50)], [0, 2, 1, 0, 3, 2], Vector3.Zero, Quaternion.Identity);
        Start($$"""
            { "id": "a", "roles": { "captain": {}, "activator": {}, "bolt": { "what": "bolt", "on": "captain" } }, "steps": [
              { "command": "put", "who": "captain", "at": [9, 0, 3] }, { "wait": 0.5 }, { {{entry}} }, { "wait": 1 },
              { "command": "put", "who": "captain", "at": [9, 0, {{z}}] }, { "wait": 1 }, { "command": "drop", "who": "bolt", "turnRate": 0 }, { "wait": 1 }] }
            """);
        Play("a");
        PropTumble? fall = null;
        RunUntil(() => (fall = FindTumble(_world)) is not null);

        Assert.IsGreaterThan(0.95f, -Vector3.Transform(Vector3.UnitZ, fall!.Value.OrientationBefore).X);
        Assert.IsEmpty(_warnings);
    }

    private PropTumble? FindTumble(World world)
    {
        List<StagedPropInWorld> found = [];
        _props.Find(world.View, found);
        return found.Find(static one => one.Tumble is not null).Tumble;
    }

    // The scene ends while the ball is on its way and grows.
    [TestMethod]
    [DataRow("skip")]
    [DataRow("stop")]
    [DataRow("finish")]
    public void NothingIsLeftOfAPropHoweverItsSceneEnds(string how)
    {
        Start($$"""
            { "id": "a", "skippable": true, "emptyStage": { "things": true }, "roles": { "captain": {}, "ball": { "what": "lever" } }, "steps": [
              { "command": "bring", "who": "ball", "to": { "between": ["captain", { "of": "captain", "bone": "hand_l" }] }, "scale": 0 },
              { "command": "bring", "who": "ball", "scale": 1, "seconds": 2 },
              { "wait": 1 },
              { "command": "bring", "who": "ball", "to": [-10, 5, 0], "seconds": 2 },
              { "wait": 1 }] }
            """);
        Play("a");
        RunUntil(() => FindProp() is { Scale: > 0.4f });
        AssertAt(new(-10, 1.125f, 0), FindProp());
        RunUntil(() => FindProp()!.Value.At.Y > 2);
        Assert.IsGreaterThan(0.5f, FindProp()!.Value.Scale);
        if (how == "skip")
        {
            _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a")));
        }
        else if (how == "stop")
        {
            _world.Request(_scenes.Stop, new StopScene(_world.Entity, new("a")));
        }
        RunUntil(() => _told.Count > 0);

        Assert.IsNull(FindProp());
        Assert.AreEqual(default, Find("ball"));
        List<EntityId> left = [];
        Run(3);
        _world.View.FindRules(_world.Entity, left);
        Assert.IsEmpty(left);
        Assert.IsEmpty(_warnings);
    }

    private bool IsArmed() => new WorldBodyReader(_life, _entityDefinitions).Read(_world.View, Find("captain")).Held!.Any(static held => held.Item.Value == "sword");

    // The captain stands at x -10 and the hero at x 0.
    [TestMethod]
    [DataRow("back")]
    [DataRow("load")]
    [DataRow("skip")]
    [DataRow("stop")]
    [DataRow("finish")]
    [DataRow("death")]
    public void AWeaponIsAwayFromWhoeverWearsItOnlyInThePicture(string how)
    {
        _captain = "knight";
        Start($$"""
            { "id": "a", "skippable": true, "roles": { "captain": {}, "activator": {}, "blade": { "standsFor": "main_hand", "of": "captain" } }, "steps": [
              { "wait": 0.5 },
              { "command": "bring", "who": "blade", "to": { "of": "activator", "bone": "hand_r" }, "seconds": 0.5 },
              { "wait": 1 },
              {{(how == "back" ? """{ "command": "bring", "who": "blade", "to": "captain", "seconds": 0.5 }, { "wait": 5 }""" : """{ "wait": 0.1 }""")}}] }
            """);
        Play("a");
        Run(2);
        Assert.IsTrue(IsArmed());
        Assert.IsNull(FindProp());
        RunUntil(() => FindProp() is not null);
        Run(1);
        Assert.IsFalse(IsArmed());
        AssertAt(new(-8, 1.35f, 0.6f), FindProp(), within: 0.1f);
        List<EntityId> worn = [];
        _world.View.FindWorn(Find("captain"), worn);
        Assert.HasCount(1, worn);
        Take(Load(Save()));
        Assert.IsFalse(IsArmed());
        Run(6);
        AssertAt(new(0, 1.35f, 3), FindProp());
        if (how == "load")
        {
            byte[] save = WorldRecord.Take(_world, []).ToJson();
            Take(WorldRecord.FromJson(save).CreateWorld(_schema, navigator: FlatGround.CreateNavigator(), logger: new Warnings(_warnings)));
            _levels.Create(_world, "cave");
            Run(1);
            Assert.IsTrue(IsArmed());
            return;
        }
        if (how == "skip")
        {
            _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a")));
        }
        else if (how == "stop")
        {
            _world.Request(_scenes.Stop, new StopScene(_world.Entity, new("a")));
        }
        else if (how == "death")
        {
            _world.Request(_life.Kill, new Kill(Find("captain")));
        }
        RunUntil(() => FindProp() is null);

        Assert.IsTrue(IsArmed());
        Assert.AreEqual(how != "back", _told.Count > 0);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void AnEmptySlotIsToldOnceAndTheSceneGoesOn()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": {}, "blade": { "standsFor": "main_hand", "of": "captain" } }, "steps": [
              { "command": "bring", "who": "blade", "to": "activator", "seconds": 0.5, "outcome": "blocked" }, { "wait": 1 }, { "command": "drop", "who": "blade" }] }
            """);
        Play("a");
        for (int step = 0; step < 40 && _told.Count == 0; step++)
        {
            Run(1);
            Assert.IsNull(FindProp());
        }

        Assert.AreSequenceEqual(["a Finished"], _told);
        Assert.AreSequenceEqual(["Blocked "], _blows);
        Assert.HasCount(1, _notes.Where(static note => note.Contains("nothing in the slot 'main_hand'", StringComparison.Ordinal)));
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void ASlotThatNoLayoutHasIsAProblemWhenAGameStarts()
    {
        ContentProblem problem = Assert.ContainsSingle(Declare("""
            { "id": "a", "roles": { "captain": {}, "blade": { "standsFor": "tail", "of": "captain" } }, "steps": [{ "command": "drop", "who": "blade" }] }
            """));

        Assert.Contains("No layout has a slot 'tail'", problem.ToString());
    }
}
