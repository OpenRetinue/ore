// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Presentation.Scenes;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;

namespace Ore.Narrative.Tests.Scenes;

/// <content>Timelines in scenes.</content>
public sealed partial class ScenesTests
{
    // What each step tells, with its number from the first.
    private List<string> Follow(string scene, int steps)
    {
        Play(scene);
        Run(1);
        List<string> told = [];
        for (int step = 0; step <= steps; step++)
        {
            told.AddRange(_told.Select(text => $"{step} {text}"));
            _told.Clear();
            Run(1);
        }
        return told;
    }

    [TestMethod]
    public void ATimelineBehindAFirstPlays()
    {
        Start("""
            { "id": "a", "steps": [
              { "first": [{ "wait": 0.1 }, { "wait": 5 }] },
              { "timeline": { "seconds": 0.3, "entries": [{ "time": 0.1, "command": "say", "text": "shown" }] } }] }
            """);
        Play("a");
        Run(8);
        AssertTold("shown", "a Finished");
    }

    [TestMethod]
    public void EachEntryOfATimelineBeginsAtItsTime()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": { "optional": true } }, "steps": [
              { "timeline": { "seconds": 1.2, "entries": [
                { "time": "hit + 0.3", "command": "say", "text": "after" },
                { "time": 0, "command": "say", "text": "first" },
                { "time": 0, "command": "walk", "who": "captain", "to": "left", "speed": 1, "untilMoment": "hit" },
                { "time": 0.5, "moment": "hit", "steps": [{ "command": "count_walks" }, { "wait": 0.2 }, { "command": "say", "text": "waited" }] },
                { "time": 1, "command": "walk", "who": "captain", "to": "left", "speed": 1 }
              ] } },
              { "command": "count_walks" }
            ] }
            """);

        Assert.AreSequenceEqual(["0 first", "5 0 walks", "7 waited", "8 after", "12 0 walks", "12 a Finished"], Follow("a", 14));
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void ATimelineIsPlayedByAnyCastAndInAnother()
    {
        _timelines = """
            { "id": "salute", "seconds": 0.4, "entries": [
              { "time": 0.2, "moment": "hand_up", "command": "say", "text": "salutes" },
              { "time": 0, "command": "put", "who": "soldier", "at": { "before": "flag", "meters": 0 } }] },
            { "id": "parade", "seconds": 1, "entries": [
              { "time": 0, "timeline": "salute", "cast": { "soldier": "one" }, "moment": "first" },
              { "time": "first.hand_up + 0.1", "timeline": "salute", "cast": { "soldier": "guard", "flag": "one" }, "moment": "second" },
              { "time": "second.hand_up + 0.1", "command": "say", "text": "drum" }] }
            """;
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [{ "timeline": { "seconds": 1, "entries": [{ "time": 0, "timeline": "parade", "cast": { "one": "captain", "flag": "left" } }] } }] }
            """);

        Assert.AreSequenceEqual(["2 salutes", "5 salutes", "6 drum", "10 a Finished"], Follow("a", 11));
        Assert.AreEqual(-5, X("captain"), 0.1f);
        Assert.AreEqual(-5, X("guard"), 1);
    }

    [TestMethod]
    [DataRow(""" { "time": -1, "command": "say", "text": "x" } """, "It would begin at second -1")]
    [DataRow(""" { "time": 2, "command": "say", "text": "x" } """, "It would begin at second 2")]
    [DataRow(""" { "time": "b", "moment": "a", "command": "say", "text": "x" }, { "time": "a", "moment": "b", "command": "say", "text": "x" } """, "Its time needs itself")]
    [DataRow(""" { "time": "c", "command": "say", "text": "x" } """, "'c'")]
    [DataRow(""" { "command": "say", "text": "x" } """, "An entry needs 'time' or 'effectTime'")]
    [DataRow(""" { "time": 0, "moment": "a", "wait": 1 }, { "time": 1, "moment": "a", "wait": 1 } """, "There are two moments 'a'")]
    [DataRow(""" { "time": 0, "untilMoment": "c" } """, "The timeline has no moment 'c'")]
    [DataRow(""" { "time": 0, "steps": [{ "moment": "c" }] } """, "belongs to an entry")]
    [DataRow(""" { "effectTime": 3, "command": "walk", "who": "hero", "to": "left" } """, "It would count at second 3")]
    [DataRow(""" { "effectTime": 1, "look": "hero", "flight": { "seconds": 1.5 } } """, "It would begin at second -0.5")]
    [DataRow(""" { "effectTime": 1, "command": "put", "who": "hero", "at": "left" } """, "'put' counts as it begins")]
    [DataRow(""" { "effectTime": 1, "command": "use", "who": "hero", "ability": "chant", "target": "guard" } """, "'use' takes at least 60 s")]
    [DataRow(""" { "effectTime": 1, "command": "jump", "who": "hero", "to": "left", "seconds": 0.5, "height": 1, "windUpSeconds": 0.7 } """, "'jump' takes at least 1.2 s")]
    [DataRow(""" { "effectTime": 0.6, "command": "walk", "who": "hero", "to": "left" }, { "effectTime": 1.6, "command": "jump", "who": "hero", "to": "right", "seconds": 0.5, "height": 1, "windUpSeconds": 0.7 } """, "still moved by the entry 1")]
    [DataRow(""" { "effectTime": 1, "command": "walk", "who": "hero", "to": "left", "speed": 2 } """, "follows from 'effectTime'")]
    [DataRow(""" { "effectTime": 1, "command": "walk", "who": "hero", "to": "left" }, { "time": 0.5, "command": "walk", "who": "hero", "to": "right", "speed": 2 } """, "still moved by the entry 1")]
    [DataRow(""" { "time": 0, "command": "put", "who": "hero", "at": { "of": "lever", "when": "a" } }, { "time": 1, "moment": "a", "wait": 0.1 } """, "comes only after the entry")]
    [DataRow(""" { "time": 1, "moment": "a", "command": "put", "who": "hero", "at": { "of": "nobody", "when": "a" } } """, "'nobody' is not one of the roles")]
    [DataRow(""" { "time": 0, "command": "put", "who": "hero", "at": { "of": "lever", "bone": "hand" } } """, "'before' with 'meters'")]
    [DataRow(""" { "time": 0, "look": { "of": "hero" } } """, "'of' with 'bone'")]
    [DataRow(""" { "time": 0, "timeline": "t" } """, "is within itself")]
    [DataRow(""" { "time": 0, "timeline": { "seconds": 1, "entries": [{ "time": 0, "timeline": "t" }] } } """, "The timeline 't' is within itself")]
    [DataRow(""" { "time": 0, "steps": [{ "timeline": "t" }] } """, "The timeline 't' is within itself")]
    [DataRow(""" { "time": 0, "timeline": "u" }] }, { "id": "u", "seconds": 1, "entries": [{ "time": 0, "timeline": "t" } """, "The timeline 't' is within itself")]
    [DataRow(""" { "time": 0, "command": "walk", "who": "hero", "to": "left", "speed": 1 }, { "time": 0, "command": "walk", "who": "lever", "to": "left", "speed": 1 } """, "'lever' is given an order, and is not one of the roles. The scene 'a' plays it.")]
    [DataRow(""" { "time": 0, "command": "say", "text": "hero" } """, "Nothing in the timeline is about 'hero'", "scenes")]
    public void WhatIsWrongInATimelineIsToldWhereItIsWritten(string entries, string expected, string file = "timelines")
    {
        _timelines = $$"""{ "id": "t", "seconds": 2, "entries": [{{entries}}] }""";

        IReadOnlyList<ContentProblem> problems = Declare("""{ "id": "a", "roles": { "captain": {} }, "steps": [{ "timeline": "t", "cast": { "hero": "captain" } }] }""");

        ContentProblem problem = problems.First(one => one.Message.Contains(expected, StringComparison.Ordinal));
        Assert.StartsWith(file, problem.Path);
    }

    [TestMethod]
    [DataRow("0.5")]
    [DataRow("\"activator.mood / 4\"")]
    public void AJumpLandsAtItsEffectTimeAndStandsBeforeIt(string seconds)
    {
        Start($$"""
            { "id": "a", "roles": { "captain": {}, "activator": {} }, "steps": [{ "timeline": { "seconds": 3, "entries": [
              { "effectTime": 2, "command": "jump", "who": "captain", "to": "right", "seconds": {{seconds}}, "height": 1, "windUpSeconds": 0.6, "recoverySeconds": 0.4 }
            ] } }] }
            """);
        _world.SetFact(new SetFact(_names["mood"], 2, _hero));
        Play("a");
        List<JumpStage?> stages = [];
        for (int step = 0; step < 30; step++)
        {
            Run(1);
            stages.Add(_world.View.TryGetJumpProgress(Find("captain"), out JumpProgress jump) ? jump.Stage : null);
        }

        Assert.AreEqual(20, stages.IndexOf(JumpStage.Recovery), 1);
        Assert.AreEqual(15, stages.IndexOf(JumpStage.InTheAir), 1);
        Assert.AreEqual(9, stages.IndexOf(JumpStage.WindUp), 1);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void AnEntryCountsAtItsEffectTime()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [{ "timeline": { "seconds": 3, "entries": [
              { "effectTime": 1, "command": "walk", "who": "captain", "to": "left" },
              { "effectTime": 1.8, "moment": "struck", "command": "use", "who": "captain", "ability": "bolt", "target": "guard" },
              { "time": "struck + 0.2", "effectTime": 3, "command": "walk", "who": "captain", "to": "right" }
            ] } }] }
            """);
        Play("a");
        Run(10);
        Assert.AreEqual(-5.5f, X("captain"), 0.3f);
        Run(8);
        Assert.AreEqual(0, CountSafe());
        Run(1);
        Assert.AreEqual(1, CountSafe());
        RunUntil(() => _told.Contains("a Finished"));

        Assert.AreEqual(5, X("captain"), 0.3f);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void AnEntryNamesWhereSomebodyWasAndTheCameraABone()
    {
        _timelines = """
            { "id": "t", "seconds": 2, "entries": [
              { "effectTime": 1, "moment": "there", "command": "walk", "who": "hero", "to": "left" },
              { "time": 1.1, "command": "put", "who": "hero", "at": [3, 0, 0] },
              { "time": 1.3, "command": "put", "who": "other", "at": { "of": "hero", "when": "there" } },
              { "time": 0, "look": { "of": "hero", "bone": "hand" }, "from": { "between": ["other", "right"] } },
              { "time": 1.4, "look": { "of": "hero", "when": "there" }, "from": "right" }] }
            """;
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {}, "activator": {} }, "takesCamera": "activator", "steps": [{ "timeline": "t", "cast": { "hero": "captain", "other": "guard" } }] }
            """);
        ScenesView view = new(
            _scenes, static (world, thing) => world.TryGetPlace(thing, out NavigationPlace place) ? place.Position + new Vector3(0, 1.5f, 0) : null,
            static (world, thing, bone) => bone == "hand" ? world.GetPlace(thing).Position + new Vector3(0, 0.7f, 0) : null);
        List<SceneShot> shots = [];
        Play("a");
        Run(8);
        view.FindShots(_world.View, _hero, shots);
        ShotPoint shown = Assert.ContainsSingle(shots).Point;
        Assert.AreEqual(0, Vector3.Distance(new(X("captain"), 0.7f, 0), shown.At), 0.1f);
        Assert.AreEqual(0, Vector3.Distance(new(7.5f, 1.5f, 0), shown.From!.Value), 0.1f);
        Run(9);
        view.FindShots(_world.View, _hero, shots);

        Assert.AreEqual(3, X("captain"), 0.1f);
        Assert.AreEqual(-5, X("guard"), 0.6f);
        Assert.AreEqual(1.5f, Assert.ContainsSingle(shots).Point.At.Y, 0.1f);
        Assert.AreEqual(-5, shots[0].Point.At.X, 0.6f);
    }

    // The guard goes to the captain, who is put first, and stands beside them. Whoever was let go stays.
    [TestMethod]
    [DataRow("", 5f)]
    [DataRow(""", "afterwards": [{ "command": "put", "who": "captain", "at": [-2, 0, 0], "after": "skipped" }]""", -2f)]
    public void AfterASkipEachStandsWhereTheTimelineLeads(string afterwards, float expected)
    {
        Start($$"""
            { "id": "a", "skippable": true, "roles": { "captain": {}, "guard": {}, "activator": {} }, "steps": [
              { "timeline": { "seconds": 9, "entries": [
                { "effectTime": 8, "command": "walk", "who": "guard", "to": "captain" },
                { "effectTime": 7, "command": "walk", "who": "captain", "to": "right" },
                { "time": 8, "command": "walk", "who": "captain", "to": "far", "speed": 9, "when": "ready" },
                { "time": 0, "release": "activator" },
                { "time": 6, "command": "walk", "who": "activator", "to": "left", "speed": 9 }
              ] } }]{{afterwards}} }
            """);
        float hero = _world.View.GetPlace(_hero).Position.X;
        Play("a");
        Run(5);
        _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a"), _hero));
        Run(2);

        Assert.AreEqual(expected, X("captain"), 0.1f);
        Assert.AreEqual(5, X("guard"), 3);
        Assert.AreEqual(hero, _world.View.GetPlace(_hero).Position.X, 0.1f);
        Assert.IsEmpty(_warnings);
    }

    // Nobody goes to the bard, who would be in the way of the captain.
    [TestMethod]
    [DataRow("""{ "time": 1, "command": "walk", "who": "guard", "to": "thief" }""")]
    [DataRow("""{ "time": 1, "command": "walk", "who": ["guard", "thief"], "to": "left" }""")]
    public void AfterASkipWhoGoesToOrWithAnActorOfTheSceneStandsThereAndTheActorIsGone(string walk)
    {
        Start($$"""
            { "id": "a", "skippable": true, "roles": { "captain": {}, "guard": {}, "thief": { "what": "man", "at": [20, 0, 0] }, "bard": { "what": "man", "at": [22, 0, 0] } }, "steps": [
              { "timeline": { "seconds": 9, "entries": [
                { "time": 0, "command": "walk", "who": "thief", "to": "left" },
                { "time": 0, "command": "walk", "who": "bard", "to": "right" },
                {{walk}},
                { "time": 2, "command": "walk", "who": "captain", "to": "right" }
              ] } }],
              "afterwards": [{ "command": "say", "text": "still there", "when": "distance(captain, thief) >= 0" }] }
            """);
        Play("a");
        RunUntil(() => CountWalks(_world.View) > 0);
        _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a"), _hero));
        Run(2);

        Assert.AreEqual(-5, X("guard"), 3);
        Assert.AreEqual(5, X("captain"), 0.1f);
        Assert.AreEqual((default, default), (Find("thief"), Find("bard")));
        AssertTold("a Skipped");
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void AfterASkipACommandOfTheGameIsSettledThatMovesSomebody()
    {
        Start("""
            { "id": "a", "skippable": true, "roles": { "captain": {} }, "steps": [{ "timeline": { "seconds": 9, "entries": [{ "time": 1, "command": "glide", "who": "captain", "goal": "right" }] } }] }
            """);
        Play("a");
        Run(5);
        _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a"), _hero));
        Run(2);

        Assert.AreEqual(5, X("captain"), 0.1f);
    }

    [TestMethod]
    public void WhatCountsTooLateIsInTheLog()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [{ "timeline": { "seconds": 3, "entries": [
              { "time": 0, "command": "use", "who": "captain", "ability": "bolt", "target": "guard" },
              { "effectTime": 0.4, "command": "use", "who": "captain", "ability": "bolt", "target": "guard" },
              { "effectTime": 1, "command": "walk", "who": "guard", "to": "right" },
              { "time": 0.5, "command": "push", "who": "guard", "from": [0, 0, 0], "metres": 6 }
            ] } }] }
            """);
        Play("a");
        RunUntil(() => _told.Contains("a Finished"));

        Assert.HasCount(2, _warnings);
        Assert.EndsWith("'use' (captain, guard): it counts 0.2 s after its 'effectTime', since it takes 0.6 s until then.", _warnings[0]);
        Assert.Contains("'walk' (guard, right): they are ", _warnings[1]);
    }

    [TestMethod]
    public void APutOfTheSceneItselfEndsAWalkWithoutAWarning()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [{ "timeline": { "seconds": 1, "entries": [
              { "time": 0.1, "command": "walk", "who": ["captain", "guard"], "to": "left", "speed": 1, "ifFails": "end" },
              { "time": 0.5, "command": "put", "who": "captain", "at": "right" }] } }] }
            """);
        Play("a");
        Run(8);
        Assert.IsEmpty(_warnings);
        _world.PutBodies([new BodyPlacement(Find("guard"), new NavigationPlace(new Vector3(20, 0, 0)), 0)]);
        Run(2);

        Assert.Contains("'walk' (guard, left): they were put somewhere else", _warnings[0]);
        AssertTold("a BrokenOff");
    }

    // In the last two the order comes from the same entry, and from beside the timeline.
    [TestMethod]
    [DataRow("""{ "time": 0.1, "command": "walk", "who": "guard", "to": "left", "speed": 1, "ifFails": "end" }, { "time": 0.5, "command": "walk", "who": "guard", "to": "right", "speed": 2 }""", """{ "wait": 1 }""", true)]
    [DataRow("""{ "time": 0.1, "command": "walk", "who": "guard", "to": "left", "speed": 1 }, { "time": 0.5, "timeline": { "seconds": 1, "entries": [{ "time": 0, "command": "walk", "who": ["captain", "guard"], "to": "right", "speed": 2 }] } }""", """{ "wait": 1 }""", true)]
    [DataRow("""{ "time": 0, "all": [{ "command": "walk", "who": "guard", "to": "left", "speed": 1 }, { "steps": [{ "wait": 0.5 }, { "command": "walk", "who": "guard", "to": "right", "speed": 2 }] }] }""", """{ "wait": 1 }""", false)]
    [DataRow("""{ "time": 0.1, "command": "walk", "who": "guard", "to": "left", "speed": 1 }""", """{ "steps": [{ "wait": 0.5 }, { "command": "walk", "who": "guard", "to": "right", "speed": 2 }] }""", false)]
    public void ALaterEntryTakesThePlaceOfAnEarlierOneWithoutAWarning(string entries, string beside, bool isMeant)
    {
        Start($$"""{ "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [{ "all": [{ "timeline": { "seconds": 2, "entries": [{{entries}}] } }, {{beside}}] }] }""");
        Play("a");
        Run(10);

        Assert.AreEqual(isMeant ? 0 : 1, _warnings.Count, string.Join('\n', _warnings));
        Assert.IsTrue(isMeant || _warnings[0].Contains("another order took its place", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TheLogNamesTheFileAndTheLineOfAnEntry()
    {
        _timelines = """
            { "id": "t", "seconds": 1, "entries": [
              { "time": 0, "command": "say", "text": "x" },
              { "time": 0, "command": "ring", "bell": "lever" }] }
            """;
        _ringIsShut = true;
        Start("""{ "id": "a", "steps": [{ "timeline": "t" }] }""");
        Play("a");
        Run(2);

        Assert.Contains("timelines/all.json(3), 'ring'", Assert.ContainsSingle(_warnings));
    }
}
