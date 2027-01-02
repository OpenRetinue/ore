// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content.Tests;
using Ore.Narrative.Scenes;
using Ore.Presentation.Scenes;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.Scenes;

/// <content>Scenes that are played elsewhere than they were written.</content>
public sealed partial class ScenesTests
{
    private const float QuarterTurn = MathF.PI / 2;

    // Everything that can be a point: people, a prop, the empty stage, steps, the camera, a named shot, the sun, and what comes afterwards.
    private const string Moving = """
        { "id": "a", "origin": { "at": [-40, 0, 0], "facing": 0.3 }, "takesCamera": "activator", "emptyStage": { "at": [-40, 0, 0], "within": 9 },
          "roles": { "activator": {}, "captain": { "optional": true, "held": false }, "thief": { "what": "man", "at": [-40, 0, 2], "facing": 1 }, "mage": { "what": "man", "at": [-37, 0, -4] }, "ball": { "what": "lever", "at": [-41, 1, 1] } },
          "steps": [
            { "light": { "to": "dusk", "seconds": 0 } },
            { "look": [-38, 1, 0], "from": [-44, 3, 1], "seconds": 0.2 },
            { "all": [{ "command": "walk", "who": "thief", "to": [-36, 0, 3], "speed": 5 }, { "command": "walk", "who": "mage", "to": [-42, 0, -4], "speed": 5 }] },
            { "command": "bring", "who": "ball", "to": [-42, 1, 3], "seconds": 0.2 },
            { "command": "put", "who": "mage", "at": [-43, 0, 0] },
            { "command": "face", "who": "thief", "at": [-40, 0, -3] },
            { "wait": 0.2 }],
          "afterwards": [{ "command": "put", "who": "captain", "at": [-39, 0, 4] }] }
        """;

    // Each step is saved and loaded.
    [TestMethod]
    [DataRow(20f, 0f, 1f, 0.3f)]
    [DataRow(12f, 0f, -1f, 0.3f + QuarterTurn)]
    [DataRow(12f, 0f, 1f, -2f)]
    public void ASceneIsTheSameWhereverItsOriginLies(float x, float y, float z, float facing)
    {
        PlaceOrigin there = new(new(x, y, z), facing);
        PlaceOrigin moved = new PlaceOrigin(new(-40, 0, 0), 0.3f).MovedTo(there);

        List<Vector3> written = Follow(null, out bool isGuardAway);
        Assert.IsFalse(isGuardAway);
        List<Vector3> found = Follow(there, out isGuardAway);

        Assert.AreEqual(Vector3.Distance(there.At, new(10, 0, 0)) <= 9, isGuardAway);
        Assert.IsGreaterThan(20, written.Count);
        Assert.HasCount(written.Count, found);
        for (int index = 0; index < written.Count; index++)
        {
            Assert.IsLessThan(0.02f, Vector3.Distance(moved.FindPoint(written[index]), found[index]), $"{index}: {written[index]}, {found[index]}");
        }

        List<Vector3> Follow(PlaceOrigin? origin, out bool isGuardAway)
        {
            Start(Moving);
            ScenesView view = new(_scenes, static (_, _) => null);
            List<Vector3> places = [];
            List<SceneShot> shots = [];
            List<SceneLight> lights = [];
            isGuardAway = false;
            Assert.IsNull(_world.Check(new Attach(_world.Entity, new PlayScene(new("a")) { Activator = _hero, Origin = origin })));
            _world.Attach(_world.Entity, new PlayScene(new("a")) { Activator = _hero, Origin = origin });
            RunUntil(() => LevelScenes.IsOn(_world.View, new("a")) && _world.View.Exists(Find("mage")) && !_world.View.IsAway(Find("mage")));
            Vector3 before = _world.View.GetPlace(Find("captain")).Position;
            while (_world.View.Exists(Find("thief")))
            {
                isGuardAway |= _world.View.IsAway(Find("guard"));
                foreach (string who in new[] { "thief", "mage" })
                {
                    Vector3 at = _world.View.GetPlace(Find(who)).Position;
                    (float sin, float cos) = MathF.SinCos(_world.View.GetFacing(Find(who)));
                    places.AddRange([at, at + new Vector3(sin, 0, cos)]);
                }
                view.FindShots(_world.View, _hero, shots);
                places.AddRange(shots.SelectMany(static shot => new[] { shot.Point.At, shot.Point.From!.Value }));
                _scenes.FindLights(_world.View, _hero, lights);
                places.AddRange(lights.Select(light => (origin is null ? new Vector3(-40, 0, 0) : there.At) + light.SunFrom!.Value));
                Run(1);
            }
            Run(2);
            Assert.AreNotEqual(before, _world.View.GetPlace(Find("captain")).Position);
            places.Add(_world.View.GetPlace(Find("captain")).Position);
            Assert.IsEmpty(_warnings, string.Join('\n', _warnings));
            return places;
        }
    }

    // The outer scene is turned by a quarter, so x becomes -z and z becomes x.
    [TestMethod]
    [DataRow(""" "origin": [-38, 0, 3] """, "[23, 0, -3]", 0.5f + QuarterTurn, "[26, 0, -3]")]
    [DataRow(""" "origin": [-38, 0, 3], "facing": 2.0707963 """, "[22, 0, -2]", 0.5f + (2 * QuarterTurn), "[22, 0, -5]")]
    [DataRow(""" "origin": "boss" """, "[22, 0, -1]", QuarterTurn + 0.5f, "[25, 0, -1]")]
    [DataRow("", "[1, 0, 0]", 0.5f, "[1, 0, 3]")]
    public void ASceneInATurnedSceneTurnsWithIt(string origin, string at, float facing, string to)
    {
        string plays = origin.Length > 0 ? $", {origin}" : "";
        List<(Vector3, float)> moved = Follow($$"""
            { "id": "outer", "origin": { "at": [-40, 0, 0] }, "roles": { "boss": { "what": "man", "at": [-40, 0, 2], "facing": 0.5 } }, "steps": [{ "command": "play", "scene": "inner"{{plays}} }, { "wait": 1.5 }] },
            { "id": "inner", "origin": { "at": [0, 0, 0], "facing": 0.5 }, "roles": { "thief": { "what": "man", "at": [1, 0, 0], "facing": 0.5 } }, "steps": [{ "command": "walk", "who": "thief", "to": [1, 0, 3], "speed": 5 }] }
            """, new(new(20, 0, 0), QuarterTurn));
        List<(Vector3, float)> written = Follow(string.Create(System.Globalization.CultureInfo.InvariantCulture, $$"""
            { "id": "outer", "roles": { "boss": { "what": "man", "at": [22, 0, 0], "facing": {{0.5f + QuarterTurn}} } }, "steps": [{ "command": "play", "scene": "inner" }, { "wait": 1.5 }] },
            { "id": "inner", "roles": { "thief": { "what": "man", "at": {{at}}, "facing": {{facing}} } }, "steps": [{ "command": "walk", "who": "thief", "to": {{to}}, "speed": 5 }] }
            """), null);

        Assert.HasCount(written.Count, moved);
        Assert.IsGreaterThan(5, written.Count);
        foreach (((Vector3 place, float turned), (Vector3 expected, float itsFacing)) in moved.Zip(written))
        {
            Assert.IsLessThan(0.01f, Vector3.Distance(expected, place), $"{expected}, {place}");
            Assert.AreEqual(MathF.Cos(itsFacing), MathF.Cos(turned), 0.01f);
            Assert.AreEqual(MathF.Sin(itsFacing), MathF.Sin(turned), 0.01f);
        }

        List<(Vector3, float)> Follow(string scenes, PlaceOrigin? outer)
        {
            Start(scenes);
            _world.Attach(_world.Entity, new PlayScene(new("outer")) { Origin = outer });
            List<(Vector3, float)> places = [];
            for (int step = 0; step < 14; step++)
            {
                Run(1);
                if (_world.View.Exists(Find("thief")))
                {
                    places.Add((_world.View.GetPlace(Find("thief")).Position, _world.View.GetFacing(Find("thief"))));
                }
            }
            Assert.IsEmpty(_warnings, string.Join('\n', _warnings));
            return places;
        }
    }

    // The ground of the test ends at z = 10, and lies at the height 0.
    [TestMethod]
    [DataRow("captain", "[0, 0, 9]", "'captain' at [4, 0, 12], where 'walk' in steps[1] takes them")]
    [DataRow("captain", "[0, 1.5, 0]", "'captain' at [4, 1.5, 3], where 'walk' in steps[1] takes them")]
    [DataRow("captain", "[0, 0.9, 0]", null)]
    [DataRow("thief", "[0, 0, 9.5]", "'thief' at [1, 0, 10.5], where they begin")]
    [DataRow("thief", "[0, 0, 8]", "'thief' at [4, 0, 11], where 'walk' in steps[1] takes them")]
    [DataRow("thief", "[0, -0.9, 0]", null)]
    [DataRow("thief", "[9000, 0, 0]", "'thief' at [9001, 0, 1], where they begin")]
    public void ASceneIsNotPlayedWhereItsPeopleHaveNoGround(string who, string origin, string? expected)
    {
        string role = who == "thief" ? """ "what": "man", "at": [1, 0, 1] """ : "";
        Start($$"""
            { "id": "outer", "steps": [{ "command": "play", "scene": "a", "origin": {{origin}} }, { "wait": 1 }] },
            { "id": "a", "origin": {}, "roles": { "{{who}}": { {{role}} } }, "steps": [{ "wait": 0.1 }, { "command": "walk", "who": "{{who}}", "to": [4, 0, 3], "speed": 9 }, { "wait": 1 }] }
            """);
        Play("outer", default);
        Run(3);
        if (expected is null)
        {
            RunUntil(() => _world.View.Exists(Find(who)) && Vector3.Distance(new(4, 0, 3), _world.View.GetPlace(Find(who)).Position) < 0.1f);
            Assert.IsEmpty(_warnings);
            return;
        }

        Assert.Contains($"in the scene 'a' there is no ground for {expected}", Assert.ContainsSingle(_warnings));
        Assert.AreEqual((false, who == "captain"), (LevelScenes.IsOn(_world.View, new("a")), _world.View.Exists(Find(who))));
    }

    // The point lies at the edge, where nobody can stand.
    [TestMethod]
    public void AMovedPointIsNotCheckedBeforeItsGroundIsLoaded()
    {
        _yard = Yard;
        Start("""
            { "id": "a", "origin": {}, "roles": { "captain": {} }, "steps": [{ "command": "walk", "who": "captain", "to": [80, 0, 0], "speed": 9 }] },
            { "id": "b", "origin": {}, "roles": { "thief": { "what": "man", "at": [80, 0, 0] } }, "steps": [{ "wait": 1 }] }
            """);
        Attach there = new(_world.Entity, new PlayScene(new("a")) { Origin = new(new(0, 0, 9.95f)) });

        Assert.IsNull(_world.Check(there));
        _regions!.MarkLoaded("yard");
        Assert.AreEqual("scenes:no-ground", _world.Check(there)?.Kind.Value);
        Assert.AreEqual("scenes:no-ground", _world.Check(new Attach(_world.Entity, new PlayScene(new("b")) { Origin = new(new(220, 0, 0)) }))?.Kind.Value, "it lies in no region, so nobody waits for one");
    }

    // Its actors and its prop are made where they were.
    [TestMethod]
    public void ASceneThatWasMovedGoesOnThereAfterASaveAtAWaypoint()
    {
        PlaceOrigin there = new(new(20, 0, 1), QuarterTurn);
        Vector3 put = new PlaceOrigin(new(-40, 0, 0), 0.3f).MovedTo(there).FindPoint(new(-43, 0, 0));
        Start(Moving);
        _world.Attach(_world.Entity, new PlayScene(new("a")) { Activator = Find("guard"), Origin = there });
        RunUntil(() => _world.View.Exists(Find("mage")) && Vector3.Distance(put, _world.View.GetPlace(Find("mage")).Position) < 0.1f);
        Run(2);
        (Vector3 mage, Vector3 thief, Vector3 ball) = FindThem();

        byte[] save = WorldRecord.Take(_world, []).ToJson();
        Take(WorldRecord.FromJson(save).CreateWorld(_schema, navigator: FlatGround.CreateNavigator(), logger: new Warnings(_warnings)));
        _levels.Create(_world, "cave");
        RunUntil(() => FindProp() is not null);

        (Vector3 mageNow, Vector3 thiefNow, Vector3 ballNow) = FindThem();
        Assert.IsLessThan(0.05f, Vector3.Distance(mage, mageNow) + Vector3.Distance(thief, thiefNow) + Vector3.Distance(ball, ballNow));
        RunUntil(() => _told.Contains("a Finished"));
        Assert.IsEmpty(_warnings);

        (Vector3 Mage, Vector3 Thief, Vector3 Ball) FindThem() => (_world.View.GetPlace(Find("mage")).Position, _world.View.GetPlace(Find("thief")).Position, FindProp()!.Value.At);
    }

    [TestMethod]
    public void AnOriginCanBeGivenToASceneThatIsKnownOnlyLater()
    {
        Start("""{ "id": "a", "steps": [{ "wait": 1 }] }""");

        Assert.IsNull(_commands.Check("play", [null, null, "captain"]));
        Assert.IsNotNull(_commands.Check("play", ["a", null, "captain"]));
    }

    [TestMethod]
    public void ASceneWithoutAnOriginIsNotMoved()
    {
        Start("""{ "id": "a", "steps": [{ "wait": 1 }] }""");

        Assert.AreEqual("scenes:no-origin", _world.Check(new Attach(_world.Entity, new PlayScene(new("a")) { Origin = new() }))?.Kind.Value);
    }
}
