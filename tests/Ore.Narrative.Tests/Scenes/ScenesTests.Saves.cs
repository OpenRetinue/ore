// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Scenes;
using Ore.Simulation;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Narrative.Tests.Scenes;

/// <content>Scenes in a save.</content>
public sealed partial class ScenesTests
{
    // The fact that it reads at its beginning is in the save, and would lead it past its end.
    [TestMethod]
    public void ASceneOfASaveGoesOnWhereItWas()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [
                { "if": "ready", "then": [{ "command": "say", "text": "back" }], "else": [
                    { "command": "say", "text": "goes" }, { "sets": [{ "fact": "ready", "to": true }] },
                    { "command": "walk", "who": "captain", "to": "left", "speed": 1 }, { "wait": 0.5 },
                    { "command": "hide", "who": "lever" }, { "command": "say", "text": "done" }, { "wait": 1 }] }],
              "afterwards": [{ "command": "say", "text": "after" }] }
            """);
        Play("a", default);
        Run(20);
        float reached = X("captain");
        Assert.IsGreaterThan(-9.5f, reached);

        GoOnFromAWaypoint();
        AssertTold("goes");
        Run(8);
        Assert.AreEqual(reached, X("captain"), 0.5f);
        RunUntil(() => _told.Count == 3);

        AssertTold("done", "after", "a Finished");
        Assert.AreEqual(-5, X("captain"), 1);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WhatWasDoneOfAnAllIsNotDoneAgain()
    {
        Start("""
            { "id": "a", "steps": [{ "all": [{ "command": "say", "text": "one" }, { "steps": [{ "wait": 0.5 }, { "command": "say", "text": "two" }] }] }, { "command": "say", "text": "then" }] }
            """);
        Play("a", default);
        Run(3);
        GoOnFromAWaypoint();
        RunUntil(() => _told.Count == 4);

        AssertTold("one", "two", "then", "a Finished");
    }

    [TestMethod]
    public void ATimelineOfASaveGoesOnAtItsSecond()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [{ "timeline": { "seconds": 3, "entries": [
                { "time": 0, "command": "say", "text": "early" },
                { "time": 0, "effectTime": 2, "command": "walk", "who": "captain", "to": "left" },
                { "time": 2.5, "command": "say", "text": "late" }] } }] }
            """);
        Play("a", default);
        Run(11);
        GoOnFromAWaypoint();
        // It tries after half a second.
        Run(5 + 11);
        Assert.AreEqual(-5, X("captain"), 0.3f);
        AssertTold("early");
        Run(6);
        AssertTold("late");
        RunUntil(() => _told.Count == 1);
        AssertTold("a Finished");
        Assert.IsEmpty(_warnings);
    }

    // What the round has attached ends with it, and is not given twice. Whoever was shown again or let go stays so.
    [TestMethod]
    public void WhatASceneOfASaveHoldsUpHoldsAgain()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [
                { "attach": { "rule": "safe" }, "to": "captain" }, { "attach": { "rule": "safe" }, "to": "guard" }, { "release": "guard" },
                { "command": "hide", "who": ["captain", "lever"] }, { "command": "show", "who": "captain" },
                { "repeat": [{ "attach": { "rule": "safe" }, "to": "captain" }, { "command": "say", "text": "round" }, { "wait": 2 }], "while": "not late" }, { "wait": 1 }] }
            """);
        Play("a", default);
        Run(3);
        Assert.AreEqual((2, true, false), (CountSafe(), _world.View.IsHidden(Find("lever")), _world.View.IsHidden(Find("captain"))));
        AssertTold("round");

        GoOnFromAWaypoint();
        Run(1);
        Assert.AreEqual((0, false), (CountSafe(), _world.View.IsHidden(Find("lever"))));
        Run(8);
        Assert.AreEqual((2, true, false), (CountSafe(), _world.View.IsHidden(Find("lever")), _world.View.IsHidden(Find("captain"))));
        Assert.IsTrue(_world.View.GetClaims(Find("guard"), _scenes.Holds).IsEmpty);
        AssertTold();
        RunUntil(() => _told.Count == 1);
        Assert.AreEqual(2, CountSafe());
    }

    // Nobody waits for whoever the scene itself has sent away.
    [TestMethod]
    public void ASceneOfASaveGoesOnWithoutWhoeverItHasRemoved()
    {
        _yard = Yard;
        Start("""{ "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [{ "command": "remove", "who": "guard" }, { "wait": 0.5 }, { "command": "say", "text": "done" }] }""");
        Run(3);
        Play("a", default);
        RunUntil(() => Find("guard") == default);
        Run(1);
        GoOnFromAWaypoint(makesLevel: false);
        RunUntil(() => _told.Count == 2);

        AssertTold("done", "a Finished");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASceneWhoseStepsHaveChangedOrThatResetsBeginsAgain(bool resets)
    {
        string Scene(string first, bool resets) => $$"""
            { "id": "a", "afterLoad": "{{(resets ? "beginsAgain" : "goesOn")}}", "roles": { "captain": {} }, "steps": [{ "command": "say", "text": "goes" }, {{first}}{ "wait": 0.5 }, { "command": "say", "text": "done" }] }
            """;
        Start(Scene("", resets));
        Play("a", default);
        Run(3);
        if (!resets)
        {
            Assert.IsEmpty(Declare(Scene("""{ "command": "say", "text": "new" }, """, resets: false)));
        }
        GoOnFromAWaypoint();
        RunUntil(() => _told.Contains("a Finished"));

        AssertTold(resets ? ["goes", "goes", "done", "a Finished"] : ["goes", "goes", "new", "done", "a Finished"]);
    }

    // With a change, the content says so only at the load.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ASceneThatEndsIsPlayedAgainOnlyByItsTrigger(bool isChanged)
    {
        static string Scene(string afterLoad) => $$"""
            { "id": "a", "times": 1, "afterLoad": "{{afterLoad}}", "roles": { "captain": {} }, "steps": [{ "command": "say", "text": "goes" }, { "attach": { "rule": "safe" }, "to": "captain" }, { "command": "hide", "who": "lever" }, { "wait": 1 }],
              "afterwards": [{ "command": "say", "text": "after" }] }
            """;
        _otherTriggers = """{ "id": "ambush", "on": [{ "signal": "lever" }], "times": 1, "resetsOnLoad": true, "do": [{ "command": "play", "scene": "a" }] }""";
        Start(Scene(isChanged ? "goesOn" : "ends"));
        Pull();
        Run(4);
        AssertTold("goes");
        Assert.AreEqual((1, true), (CountSafe(), _world.View.IsHidden(Find("lever"))));
        if (isChanged)
        {
            Assert.IsEmpty(Declare(Scene("ends")));
        }

        GoOnFromAWaypoint();
        Run(20);
        AssertTold();
        Assert.AreEqual((0, false, true), (CountSafe(), _world.View.IsHidden(Find("lever")), _world.View.GetClaims(Find("captain"), _scenes.Holds).IsEmpty));
        Assert.IsEmpty(_warnings);
        Pull();
        Run(20);
        AssertTold("goes", "after", "a Finished");
    }

    // It is told once, and no later save has it.
    [TestMethod]
    public void ASceneThatResetsIsDroppedOnceSomebodyItNeedsIsGone()
    {
        _yard = Yard;
        Start("""{ "id": "a", "afterLoad": "beginsAgain", "roles": { "captain": {}, "guard": {} }, "steps": [{ "command": "remove", "who": "guard" }, { "wait": 5 }] }""");
        Run(3);
        Play("a", default);
        RunUntil(() => Find("guard") == default);
        Run(1);
        GoOnFromAWaypoint(makesLevel: false);
        _notes.Clear();
        Run(20);

        Assert.EndsWith("The scene 'a' of a save does not go on, since 'guard' is dead or gone.", Assert.ContainsSingle(_notes.Where(static note => note.Contains("of a save"))));
        List<EntityId> waiting = [];
        _world.View.FindRules(_world.Entity, waiting);
        Assert.IsFalse(waiting.Exists(rule => _world.View.GetParameters(rule).GetType().Name == "PlayAgain"));
    }

    // It goes on also from a save that was taken while it waited for its people.
    [TestMethod]
    public void ASceneOfASaveWaitsForItsPeopleAndKeepsItsPlace()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": { "held": false } }, "steps": [
                { "command": "say", "text": "goes" }, { "wait": 0.5 }, { "command": "say", "text": "done" }] }
            """);
        Play("a", Find("guard"));
        Run(2);
        AssertTold("goes");
        Assert.IsNull(WorldRecord.Check(_world, [_hero, _friend]));

        GoOnFromAWaypoint(makesLevel: false);
        Run(20);
        GoOnFromAWaypoint();
        Run(30);

        AssertTold("done", "a Finished");
        Assert.IsEmpty(_warnings);
        Assert.AreEqual(1, _scenes.CountOf(_world.View, new("a")));
    }

    [TestMethod]
    public void ASceneOfASaveThatWaitsForItsPeopleIsOnAndCanBeStopped()
    {
        Start("""
            { "id": "a", "skippable": true, "roles": { "captain": {} }, "steps": [{ "command": "say", "text": "goes" }, { "wait": 5 }],
              "afterwards": [{ "command": "say", "text": "after", "after": "brokenOff" }] }
            """);
        Play("a", default);
        Run(2);
        AssertTold("goes");
        GoOnFromAWaypoint(makesLevel: false);
        Run(20);

        Assert.IsTrue(LevelScenes.IsOn(_world.View, new("a")));
        Assert.AreEqual(LevelScenes.IsOnAlready, _world.Check(new Attach(_world.Entity, new PlayScene(new("a")))));
        Assert.IsNotNull(_world.Check(_scenes.Skip, new SkipScene(_world.Entity, new("a"))));
        List<RunningScene> running = [];
        _scenes.FindRunning(_world.View, running);
        Assert.AreEqual("'captain' is not there", Assert.ContainsSingle(running).WaitsFor?.Reason);
        _world.Request(_scenes.Stop, new StopScene(_world.Entity, new("a")));
        Run(2);

        AssertTold("after", "a BrokenOff");
        Assert.IsFalse(LevelScenes.IsOn(_world.View, new("a")));
    }

    // Its recovery is not waited for either.
    [TestMethod]
    [DataRow("""{ "command": "use", "who": "guard", "ability": "rite", "target": "captain" }""")]
    [DataRow("""{ "command": "use", "who": "guard", "ability": "slash", "target": "captain", "outcome": "hit", "harm": 30 }""")]
    [DataRow("""{ "timeline": { "seconds": 4, "entries": [{ "effectTime": 1, "command": "use", "who": "guard", "ability": "rite", "target": "captain" }] } }""")]
    public void AnAbilityThatHasHadItsEffectIsNotUsedAgain(string step)
    {
        _moreAbilities = """{ "id": "rite", "targets": "enemy", "range": { "most": 30 }, "windUp": 0.3, "recovery": 2, "do": [{ "command": "say", "text": "struck" }] },""";
        Start($$"""{ "id": "a", "roles": { "guard": {}, "captain": {} }, "steps": [{ "command": "put", "who": "guard", "at": [-9, 0, 0] }, {{step}}, { "command": "say", "text": "then" }] }""");
        Play("a", default);
        RunUntil(() => CountEffects() > 0);
        GoOnFromAWaypoint();
        RunUntil(() => _told.Contains("a Finished"));

        Assert.Contains("then", _told);
        Assert.AreEqual(1, CountEffects());

        int CountEffects() => _blows.Count(static one => one is "struck" or "harmed 30");
    }

    [TestMethod]
    public void AFirstOfASaveIsOverOnceOneOfItsLinesIsDoneAtOnce()
    {
        Start("""{ "id": "a", "steps": [{ "first": [{ "until": "ready", "noLimit": true }, { "steps": [{ "wait": 3 }, { "command": "say", "text": "second" }] }] }, { "command": "say", "text": "then" }] }""");
        Play("a", default);
        Run(3);
        GoOnFromAWaypoint();
        _world.SetFact(new SetFact(_names["ready"], 1));
        Run(12);

        AssertTold("then", "a Finished");
    }

    // With the captain there it waits ten seconds at most, and without anybody for as long as it takes.
    [TestMethod]
    [DataRow("", 130, true)]
    [DataRow(""", "captain": {}""", 60, true)]
    [DataRow(""", "captain": {}""", 130, false)]
    public void ASceneOfASaveWaitsForSomebodyOptionalWhoHadAPart(string other, int later, bool isWaitedFor)
    {
        Start($$"""{ "id": "a", "roles": { "guard": { "optional": true }{{other}} }, "steps": [{ "wait": 1 }, { "command": "walk", "who": "guard", "to": "right", "speed": 5 }] }""");
        Play("a", default);
        Run(3);
        GoOnFromAWaypoint();
        Run(1);
        _world.Leave(Find("guard"));
        Run(later);
        Assert.AreEqual(!isWaitedFor, _told.Contains("a Finished"));
        _world.Return(Find("guard"));
        RunUntil(() => _told.Contains("a Finished"));

        Assert.AreEqual(isWaitedFor ? 5 : 10, X("guard"), 0.3f);
    }

    // The region of the actor is not loaded for three seconds.
    [TestMethod]
    [DataRow("")]
    [DataRow(""" "afterLoad": "beginsAgain", """)]
    public void ASceneOfASaveWaitsForTheGroundOfItsStage(string field)
    {
        _yard = Yard;
        Start($$"""{ "id": "a", {{field}} "waits": 1, "roles": { "thief": { "what": "man", "at": [80, 0, 0] } }, "steps": [{ "wait": 2 }, { "command": "say", "text": "done" }] }""");
        Run(3);
        Play("a", default);
        RunUntil(() => _world.Exists(Find("thief")) && !_world.View.IsAway(Find("thief")));
        GoOnFromAWaypoint(makesLevel: false);
        for (int step = 0; step < 30; step++)
        {
            _world.Step();
            _world.Events.Deliver();
        }
        RunUntil(() => _told.Count == 2);

        AssertTold("done", "a Finished");
    }

    [TestMethod]
    public void WhoeverHadARoleThatTheGameNamesKeepsItAfterALoad()
    {
        Start("""{ "id": "a", "roles": { "nearest": {} }, "steps": [{ "command": "walk", "who": "nearest", "to": "left", "speed": 1 }] }""");
        Play("a", default);
        Run(20);
        float reached = X("captain");
        _nearest = "guard";
        GoOnFromAWaypoint();
        Run(8);

        Assert.AreEqual(reached, X("captain"), 0.5f);
        Assert.AreEqual(10, X("guard"));
    }

    [TestMethod]
    public void AnActivatorWhoIsOffTheStageIsStillThereAfterwards()
    {
        Start("""
            { "id": "a", "emptyStage": {}, "roles": { "activator": {}, "thief": { "what": "man", "at": [-10, 0, 4] } }, "steps": [{ "wait": 1 }],
              "afterwards": [{ "sets": [{ "fact": "activator.mood", "add": 1 }] }, { "command": "say", "text": "after", "when": "activator.mood > 0" }] }
            """);
        Play("a", Find("guard"));
        RunUntil(() => _world.View.IsAway(Find("guard")));
        Run(3);
        GoOnFromAWaypoint();
        RunUntil(() => _told.Count == 2);

        AssertTold("after", "a Finished");
    }

    [TestMethod]
    public void WhatHasEndedOrWasLostBeforeTheSaveDoesNotComeBack()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "takesControl": "captain", "takesCamera": "captain", "steps": [{ "attach": { "rule": "safe" }, "to": "controlled" }, { "look": "left", "seconds": 20 }] },
            { "id": "b", "priority": 1, "roles": { "captain": { "held": false } }, "takesCamera": "captain", "steps": [{ "look": "right", "seconds": 0.5 }] }
            """);
        Play("a", default);
        Run(3);
        List<EntityId> given = [];
        _world.View.FindRules<Safe>(given);
        _world.End(Assert.ContainsSingle(given));
        Play("b", default);
        RunUntil(() => _told.Contains("b Finished"));
        Run(1);
        Assert.IsFalse(_scenes.TryGetCamera(_world.View, Find("captain"), out _));
        GoOnFromAWaypoint();
        Run(8);

        Assert.IsTrue(LevelScenes.IsOn(_world.View, new("a")));
        Assert.AreEqual((0, false), (CountSafe(), _scenes.TryGetCamera(_world.View, Find("captain"), out _)));
    }

    private void GoOnFromAWaypoint(bool makesLevel = true)
    {
        byte[] save = WorldRecord.Take(_world, [_hero, _friend]).ToJson();
        World world = WorldRecord.FromJson(save).CreateWorld(_schema, navigator: FlatGround.CreateNavigator(), logger: new Warnings(_warnings, _notes));
        EntityId group = world.Create(new NewEntity { IsGroup = true });
        _hero = CreateAt(world, 0, group);
        if (makesLevel)
        {
            _levels.Create(world, "cave");
            _triggers.Begin(world);
        }
        Take(world);
    }

    [TestMethod]
    [DataRow(true, "waits for 'stranger', and nobody has this name", 10)]
    [DataRow(false, "has waited 60 s for its people", 610)]
    public void ASceneOfASaveWhosePeopleDoNotComeIsReportedOnce(bool isUnknown, string expected, int steps)
    {
        Start("""{ "id": "a", "roles": { "captain": {}, "activator": { "held": false } }, "steps": [{ "wait": 5 }] }""");
        Play("a", isUnknown ? _world.Create(new NewEntity { Name = new("stranger") }) : Find("guard"));
        Run(2);
        byte[] save = WorldRecord.Take(_world, []).ToJson();
        _world = WorldRecord.FromJson(save).CreateWorld(_schema, navigator: FlatGround.CreateNavigator(), logger: new Warnings(_warnings));

        for (int step = 0; step < steps; step++)
        {
            _world.Step();
        }
        Assert.EndsWith($": The scene 'a' of a save {expected}.", Assert.ContainsSingle(_warnings));
        for (int step = 0; step < 1300; step++)
        {
            _world.Step();
        }
        Assert.ContainsSingle(_warnings);
    }

    // Once they are let go, nobody could find the hero again for it, who has no name.
    [TestMethod]
    public void NoSaveIsTakenWhileAnybodyOfThePartyIsInAScene()
    {
        Start("""{ "id": "a", "roles": { "activator": {} }, "steps": [{ "wait": 0.6 }, { "release": "activator" }, { "wait": 0.6 }] }""");
        Play("a");
        for (int steps = 0; steps < 2; steps++)
        {
            Run(4);
            Refusal why = WorldRecord.Check(_world, [_friend, _hero])!;
            Assert.AreEqual(("scenes:has-party", "somebody of the party is in the scene 'a'"), (why.Kind.Value, why.Reason));
        }

        RunUntil(() => !LevelScenes.IsOn(_world.View, new("a")));
        Assert.IsNull(WorldRecord.Check(_world, [_friend, _hero]));
    }
}
