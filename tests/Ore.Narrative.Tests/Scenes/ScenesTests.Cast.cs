// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Triggers;

namespace Ore.Narrative.Tests.Scenes;

/// <content>Who takes part in a scene, and for how long.</content>
public sealed partial class ScenesTests
{
    [TestMethod]
    public void SceneIsRefusedOrWaitsWhileSomebodyIsNotFree()
    {
        Start("""
            { "id": "first", "roles": { "captain": {} }, "steps": [{ "wait": 1 }] },
            { "id": "refused", "roles": { "captain": {} }, "steps": [{ "wait": 1 }] },
            { "id": "patient", "roles": { "captain": {} }, "waits": 2, "steps": [{ "wait": 0.5 }] },
            { "id": "hasty", "roles": { "captain": {} }, "waits": 0.3, "steps": [{ "wait": 1 }] },
            { "id": "strong", "roles": { "captain": {} }, "priority": 1, "steps": [{ "wait": 0.5 }] }
            """);
        Play("first");
        Run(2);
        Assert.Contains("'captain' is in another scene", _world.Check(new Attach(_world.Entity, new PlayScene(new("refused"))))!.Reason);
        Play("patient");
        Play("hasty");
        Run(20);
        AssertTold("first Finished", "patient Finished");
        Assert.Contains("'hasty' has given up", Assert.ContainsSingle(_warnings));

        Play("first");
        Run(2);
        Play("strong");
        Run(8);
        AssertTold("first BrokenOff", "strong Finished");

        _busy.Add("captain");
        Refusal why = _world.Check(new Attach(_world.Entity, new PlayScene(new("first"))))!;
        Assert.Contains("busy", why.Reason);
        Assert.AreEqual(new DefinitionId("test:busy"), why.Kind);
    }

    [TestMethod]
    public void ATriggerThatNobodySetsOffHasToNameTheActivatorThatASceneNeeds()
    {
        const string Scenes = """
            { "id": "needs", "waits": 5, "roles": { "activator": {} }, "steps": [{ "wait": 1 }] },
            { "id": "can", "roles": { "activator": { "optional": true } }, "steps": [{ "wait": 1 }] }
            """;
        WrongRecords.AssertEachIsAProblem("triggers/all.json", LoadWith,
        [
            new(""" "when": "ready", "do": [{ "command": "play", "scene": "can" }, { "command": "play", "scene": "needs" }] """, "The scene 'needs' needs an 'activator'", ".do[1]"),
            new(""" "on": [{ "empty": "left" }], "do": [{ "command": "play", "scene": "needs" }] """, "The scene 'needs' needs an 'activator'", ".do[0]"),
        ]);

        Assert.IsEmpty(LoadWith("""{ "id": "names", "when": "ready", "do": [{ "command": "play", "scene": "needs", "activator": "captain" }] }"""));

        IReadOnlyList<ContentProblem> LoadWith(string triggers)
        {
            _otherTriggers = triggers;
            return Declare(Scenes);
        }
    }

    [TestMethod]
    public void OnlyAnActivatorWhoWasGivenIsWaitedFor()
    {
        Start("""
            { "id": "by_trigger", "waits": 5, "roles": { "activator": {} }, "steps": [{ "wait": 1 }] },
            { "id": "first", "roles": { "activator": {} }, "steps": [{ "wait": 1 }] }
            """);
        _world.Request(_signals, new Signal(Find("lever"), default));
        Run(2);
        Assert.IsFalse(LevelScenes.IsOn(_world.View, new("by_trigger")));
        Assert.Contains("the scene 'by_trigger' needs an 'activator', and was given nobody", Assert.ContainsSingle(_warnings));

        Play("first");
        Pull();
        Run(2);
        _world.Remove(_hero);
        Run(2);
        Assert.IsTrue(LevelScenes.IsOn(_world.View, new("by_trigger")));
        _warnings.Clear();
        Run(60);
        Assert.IsFalse(LevelScenes.IsOn(_world.View, new("by_trigger")));
        Assert.Contains(static note => note.Contains("'by_trigger' has given up: 'activator' is not there", StringComparison.Ordinal), _notes);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void SkippingASceneThatStillWaitsForItsPeopleDoesWhatItDoesAfterwards()
    {
        Start("""
            { "id": "first", "roles": { "captain": {} }, "steps": [{ "wait": 1 }] },
            { "id": "patient", "roles": { "captain": {}, "guard": {} }, "waits": 5, "skippable": true, "steps": [{ "wait": 0.5 }],
              "afterwards": [{ "sets": [{ "fact": "ready", "to": true }] }, { "command": "put", "who": "guard", "at": "left" }] }
            """);
        Play("first");
        Play("patient");
        Run(2);

        _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("patient")));
        Run(3);

        AssertTold("patient Skipped");
        Assert.AreEqual((1, 1f), (_scenes.CountOf(_world.View, new("patient")), _world.View.GetFact(_names["ready"])));
        Assert.AreEqual(-5, _world.View.GetPlace(Find("guard")).Position.X, 0.5f);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WhoeverJoinsOrGetsUpIsUnderControlToo()
    {
        Start("""
            { "id": "a", "roles": { "activator": {} }, "takesControl": "activator",
              "steps": [{ "attach": { "rule": "safe" }, "to": "controlled" }, { "wait": 3 }] }
            """);
        _world.Request(_life.Kill, new Kill(_friend));
        Run(1);
        Play("a");
        Run(2);
        Assert.AreEqual(1, CountSafe());

        _world.Request(_life.Revive, new Revive(_friend, 1));
        _world.Attach(Find("guard"), new Member(GroupOfHero()));
        Run(3);
        Assert.AreEqual(3, CountSafe());
        Assert.IsNotNull(_world.Check(new Attach(_friend, new MoveTo(new Walk(new NavigationPlace(default), 1)))));
        _world.Request(_life.Kill, new Kill(_friend));
        Run(2);
        Assert.AreEqual(2, CountSafe());
        AssertTold();
    }

    [TestMethod]
    public void MemberOfTheGroupWithARoleIsFreeOnlyWhenBothAreGivenBack()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {}, "activator": {} }, "takesControl": "activator", "steps": [
              { "release": "guard" }, { "wait": 0.3 }, { "release": "activator" }, { "wait": 1 }] }
            """);
        EntityId guard = Find("guard");
        _world.Attach(guard, new Member(GroupOfHero()));
        _world.Attach(Find("captain"), new Member(GroupOfHero()));
        Attach turn = new(guard, new TurnTo(new Face(facing: 0)));
        Play("a");
        Run(3);
        Assert.IsNotNull(_world.Check(turn));
        Run(3);
        Assert.IsNull(_world.Check(turn));
        Assert.IsNotNull(_world.Check(turn with { Owner = Find("captain") }));
        AssertTold();
    }

    [TestMethod]
    public void SceneThatOnlyLooksGoesOnWithoutWhoeverSetItOff()
    {
        Start("""
            { "id": "a", "roles": { "activator": {} }, "takesCamera": "activator",
              "steps": [{ "look": [1, 2, 3], "from": "left", "seconds": 0.5 }, { "look": "right", "from": [4, 5, 6], "seconds": 0.5 }] }
            """);
        Play("a");
        Run(2);
        _world.Request(_life.Kill, new Kill(_hero));
        Run(1);
        Assert.IsTrue(_scenes.TryGetCamera(_world.View, _friend, out SceneCamera camera));
        Assert.AreEqual((new Vector3(1, 2, 3), Find("left"), null), (camera.View.At.Point, camera.View.From.Of, camera.View.From.Point));
        Run(5);
        Assert.IsTrue(_scenes.TryGetCamera(_world.View, _friend, out camera));
        Assert.AreEqual((Find("right"), null, new Vector3(4, 5, 6)), (camera.View.At.Of, camera.View.At.Point, camera.View.From.Point));
        Run(10);
        AssertTold("a Finished");
    }

    private const string EachToASpot = """
        { "id": "a", "perActivator": true, "roles": { "activator": {}, "spot": { "held": false } }, "steps": [{ "all": [
          { "steps": [{ "command": "walk", "who": "activator", "to": "spot", "speed": 5 }, { "moment": "arrived" }] },
          { "steps": [{ "untilMoment": "arrived" }, { "command": "count_walks" }] }
        ] }] },
        { "id": "plays_for_captain", "roles": { "activator": { "held": false } }, "steps": [{ "command": "play", "scene": "a", "activator": "captain" }] },
        { "id": "stops", "steps": [{ "command": "stop_scene", "scene": "a" }] },
        { "id": "stops_one", "roles": { "activator": { "held": false } }, "steps": [{ "command": "stop_scene", "scene": "a", "activator": "activator" }] }
        """;

    [TestMethod]
    public void CommandPlaysASceneForWhomItNamesAndNotForWhoeverGaveIt()
    {
        Start(EachToASpot);
        Play("plays_for_captain", _hero);
        Run(3);

        Assert.AreEqual(LevelScenes.IsOnAlready, _world.Check(new Attach(_world.Entity, new PlayScene(new("a")) { Activator = Find("captain") })));
        Assert.IsNull(_world.Check(new Attach(_world.Entity, new PlayScene(new("a")) { Activator = _hero })));
    }

    [TestMethod]
    public void SceneIsOnOnceForEachActivatorAndEachGoesOnAtItsOwnMoment()
    {
        Start(EachToASpot);
        EntityId captain = Find("captain");
        Play("a", _hero);
        Play("a", _friend);
        Play("a", captain);
        Run(2);
        Assert.AreEqual(3, CountWalks(_world.View));
        Assert.AreEqual(LevelScenes.IsOnAlready, _world.Check(new Attach(_world.Entity, new PlayScene(new("a")) { Activator = _friend })));

        RunUntil(() => _told.Count == 6);

        AssertTold("2 walks", "a Finished", "1 walks", "a Finished", "0 walks", "a Finished");
        Assert.AreEqual(3, _scenes.CountOf(_world.View, new("a")));
        Assert.AreEqual(5, _world.View.GetPlace(_friend).Position.X, 0.1f);
        Assert.AreEqual(-5, _world.View.GetPlace(_hero).Position.X, 0.1f);
        Assert.AreEqual(0, _world.View.GetPlace(captain).Position.X, 0.1f);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    [DataRow("stops", 0)]
    [DataRow("stops_one", 2)]
    public void StoppingASceneEndsAllItsPlaysOrThatOfOneActivator(string how, int left)
    {
        Start(EachToASpot);
        Play("a", _hero);
        Play("a", _friend);
        Play("a", Find("captain"));
        Run(2);

        Play(how, _friend);
        Run(1);

        Assert.AreEqual(left, CountWalks(_world.View));
        Assert.AreEqual(left > 0, LevelScenes.IsOn(_world.View, new("a")));
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void OnlyThePlaysThatHaveControlAreSkipped()
    {
        Start("""{ "id": "a", "perActivator": true, "roles": { "activator": {} }, "takesControl": "activator", "steps": [{ "wait": 0.3 }, { "release": "activator" }, { "wait": 1 }] }""");
        Play("a", _hero);
        Run(5);
        Play("a", Find("captain"));
        Run(1);

        _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a")));
        Run(1);

        AssertTold("a Skipped");
        Assert.IsTrue(LevelScenes.IsOn(_world.View, new("a")));
        Assert.IsNotNull(_world.Check(_scenes.Skip, new SkipScene(_world.Entity, new("a"))));
        Run(10);
        AssertTold("a Finished");
    }

    [TestMethod]
    public void EachOfTenDeathsCountsAlsoTwoInOneStepAndNoMoreThanTheTimes()
    {
        Start("""
            { "id": "a", "perActivator": true, "times": 10, "steps": [{ "sets": [{ "fact": "fallen", "add": 1 }] }, { "if": "fallen == 10", "then": [{ "command": "say", "text": "ten" }] }, { "wait": 0.2 }] }
            """);
        EntityId[] fallen = [.. Enumerable.Range(0, 11).Select(at => CreateAt(_world, 20 + at, GroupOfHero()))];
        Run(1);
        foreach (EntityId who in fallen)
        {
            _world.Request(_life.Harm, new Harm(who, 1000));
        }
        for (int index = 0; index < 8; index++)
        {
            Play("a", fallen[index]);
            Run(1);
        }
        Play("a", fallen[8]);
        Play("a", fallen[9]);
        Play("a", fallen[10]);
        Run(4);

        Assert.AreEqual(10, _scenes.CountOf(_world.View, new("a")));
        AssertTold([.. Enumerable.Repeat("a Finished", 6), "ten", .. Enumerable.Repeat("a Finished", 4)]);
    }

    [TestMethod]
    public void WhoeverIsLetGoCanBeSentSomewhereAndOthersMayStopThem()
    {
        Start("""
            { "id": "a", "roles": { "guard": {} }, "steps": [
              { "release": "guard" }, { "command": "walk", "who": "guard", "to": "right", "speed": 20 }, { "command": "say", "text": "there" },
              { "command": "walk", "who": "guard", "to": [5, 0, 25], "speed": 20, "ifFails": "put" },
              { "command": "walk", "who": "guard", "to": [10, 0, 0], "speed": 1 }] }
            """);
        Play("a");
        Run(6);
        AssertTold("there");
        Assert.AreEqual(0, _world.View.GetPlace(Find("guard")).Position.Z, 0.1f);
        Assert.Contains("no way leads there", Assert.ContainsSingle(_warnings));

        _world.Attach(Find("guard"), new MoveTo(new Walk(new NavigationPlace(new Vector3(0, 0, -8)), 1)));
        Run(2);
        AssertTold("a Finished");
        Assert.Contains("another order took its place", _warnings[1]);
    }

    [TestMethod]
    public void WhoeverIsLetGoObeysOthersUntilTheyAreHeldAgain()
    {
        Start("""
            { "id": "a", "roles": { "activator": {}, "captain": {}, "guard": {} }, "steps": [
              { "attach": { "rule": "safe" }, "to": "activator" }, { "attach": { "rule": "safe" }, "to": "guard" }, { "all": [
                { "steps": [{ "wait": 0.5 }, { "release": "captain" }, { "release": "activator" }, { "wait": 1 }, { "hold": "activator" }, { "command": "count_walks" }, { "wait": 1 }] },
                { "command": "walk", "who": "guard", "to": "right", "speed": 2 }
              ] }] },
            { "id": "b", "roles": { "captain": {} }, "waits": 5, "steps": [{ "command": "walk", "who": "captain", "to": "left", "speed": 20 }] }
            """);
        Attach stroll = new(_hero, new MoveTo(new Walk(new NavigationPlace(new Vector3(0, 0, -8)), 1)));
        Play("a");
        Play("b");
        Run(4);
        Assert.IsNotNull(_world.Check(stroll));
        Assert.AreEqual(2, CountSafe());

        Run(3);
        Assert.AreEqual(1, CountSafe());
        _world.Attach(stroll);
        Run(6);
        Assert.IsLessThan(2.8f, _world.View.GetPlace(_hero).Position.Z);
        AssertTold("b Finished");

        Run(8);
        Assert.IsNotNull(_world.Check(stroll));
        Run(20);
        AssertTold("1 walks", "a Finished");
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WhoeverHasTwoRolesIsHeldUntilBothLetThemGo()
    {
        Start("""
            { "id": "a", "roles": { "activator": {}, "captain": {} }, "steps": [
              { "release": "captain" }, { "wait": 0.3 }, { "hold": "captain" }, { "release": "activator" }, { "wait": 0.3 }, { "release": "captain" }, { "wait": 0.5 }] }
            """);
        EntityId captain = Find("captain");
        _world.Attach(_world.Entity, new PlayScene(new("a")) { Activator = captain });
        for (int step = 0; step < 6; step++)
        {
            Run(1);
            Assert.IsFalse(_world.View.GetClaims(captain, _scenes.Holds).IsEmpty);
        }

        Run(3);
        Assert.IsTrue(_world.View.GetClaims(captain, _scenes.Holds).IsEmpty);
        Run(5);
        AssertTold("a Finished");
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    [DataRow("\"activator\": {}, \"captain\": {}")]
    [DataRow("\"captain\": {}, \"activator\": {}")]
    public void WhoeverHasTwoRolesIsShownAgainOnceTheOneThatWasHiddenIsLetGo(string roles)
    {
        Start($$"""
            { "id": "a", "roles": { {{roles}} }, "steps": [{ "command": "hide", "who": "captain" }, { "wait": 0.3 }, { "release": "captain" }, { "wait": 1 }] }
            """);
        EntityId captain = Find("captain");
        _world.Attach(_world.Entity, new PlayScene(new("a")) { Activator = captain });
        Run(2);
        Assert.IsTrue(_world.View.IsHidden(captain));

        Run(4);
        Assert.IsFalse(_world.View.IsHidden(captain));
        Assert.IsEmpty(_told);
    }

    [TestMethod]
    public void SceneDoesWithoutWhoeverIsLetGoOrNotHeldYet()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": { "held": false } }, "waits": 2, "steps": [
              { "release": "captain" }, { "wait": 1 }, { "hold": "guard" }, { "attach": { "rule": "safe" }, "to": "guard" },
              { "command": "walk", "who": "guard", "to": "right", "speed": 20 }, { "wait": 0.5 }] }
            """);
        _world.Request(_life.Kill, new Kill(Find("guard")));
        Run(1);
        Play("a");
        Run(3);
        _world.Request(_life.Kill, new Kill(Find("captain")));
        Run(12);
        AssertTold();
        _world.Request(_life.Revive, new Revive(Find("guard"), 1));
        Run(5);
        Assert.AreEqual(5, X("guard"), 0.1f);
        Assert.AreEqual(1, CountSafe());
        Assert.IsFalse(_world.View.GetClaims(Find("guard"), _scenes.Holds).IsEmpty);
        Run(10);
        AssertTold("a Finished");
        Assert.IsEmpty(_warnings);

        _world.Request(_life.Revive, new Revive(Find("captain"), 1));
        Run(1);
        _busy.Add("guard");
        Play("a");
        Run(45);
        AssertTold("a Finished");
        Assert.Contains("steps[2]: 'guard' is not free: busy", Assert.ContainsSingle(_warnings));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void OnlyTheBrainThatASceneGivesUsesAbilitiesWhileItHolds(bool isOfScene)
    {
        const string Brain = """{ "attach": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities" }] }, "to": "captain" },""";
        Start($$"""
            { "id": "a", "roles": { "captain": {} }, "steps": [
              { "attach": { "rule": "ai:sight", "range": 30 }, "to": "captain" }, { "attach": { "rule": "abilities:known", "abilities": ["zap"] }, "to": "captain" },
              {{(isOfScene ? Brain : "")}} { "wait": 3 }] }
            """);
        Play("a");
        Run(2);
        if (!isOfScene)
        {
            _world.Attach(Find("captain"), new Brain([new UseAbilities()]));
        }
        Run(20);

        Assert.AreEqual(isOfScene, CountSafe() > 0);
        Assert.IsFalse(_world.View.GetClaims(Find("captain"), _scenes.Holds).IsEmpty);
    }

    [TestMethod]
    public void ABrainOfASceneActsInPlaceOfTheirOwnWhichComesBackWithANewOrder()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [
              { "attach": { "rule": "abilities:known", "abilities": ["zap"] }, "to": "captain" },
              { "attach": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities", "marks": ["quick"] }], "priority": 1 }, "to": "captain" }, { "wait": 2 }] }
            """);
        EntityId captain = Find("captain");
        _world.Attach(captain, new Sight(30));
        _world.Attach(captain, new KnownAbilities([new(_abilities.Find(new("chant"))!)]));
        _world.Attach(captain, new Brain([new UseAbilities()]));
        Run(20);
        EntityId before = FindChant(captain);
        Assert.AreNotEqual(default, before);

        Play("a");
        Run(20);
        Assert.IsGreaterThan(0, CountSafe());
        Assert.AreEqual(default, FindChant(captain));
        Run(20);

        Assert.AreNotEqual(default, FindChant(captain));
        Assert.AreNotEqual(before, FindChant(captain));
    }

    private EntityId FindChant(EntityId who)
    {
        List<EntityId> rules = [];
        _world.View.FindRules(who, rules);
        return rules.Find(rule => _world.View.GetParameters(rule) is UseAbility { Ability.Id.Value: "chant" });
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void OnlyWhatTheSceneGivesReactsWhileItHolds(bool isOfScene)
    {
        const string Known = """{ "attach": { "rule": "abilities:known", "abilities": ["answer"] }, "to": "captain" },""";
        Start($$"""{ "id": "a", "roles": { "captain": {} }, "steps": [{{(isOfScene ? Known : "")}} { "wait": 3 }] }""");
        EntityId captain = Find("captain");
        Play("a");
        Run(2);
        if (!isOfScene)
        {
            _world.Attach(captain, new KnownAbilities([new(_abilities.Find(new("answer"))!)]));
        }
        Run(1);
        _world.Request(_life.Harm, new Harm(captain, 1));
        Run(5);

        Assert.AreEqual(isOfScene ? 1 : 0, CountSafe());
    }

    [TestMethod]
    public void OptionalOneWhoIsMissingGetsNothing()
    {
        Start("""{ "id": "a", "roles": { "captain": { "optional": true } }, "steps": [{ "attach": { "rule": "safe" }, "to": "captain" }, { "command": "hide", "who": "captain" }, { "wait": 0.5 }] }""");
        _busy.Add("captain");
        Play("a");
        Run(2);

        Assert.AreEqual(0, CountSafe());
        Assert.IsFalse(_world.View.IsHidden(Find("captain")));
    }

    [TestMethod]
    public void SceneWhosePeopleCannotBeFoundGivesUp()
    {
        Start("""{ "id": "a", "roles": { "captain": {} }, "waits": 5, "steps": [{ "wait": 0.5 }] }""");
        _busy.Add("captain");
        Play("a");
        Run(2);
        _refuseThrows = true;
        for (int steps = 0; steps < 3; steps++)
        {
            _world.Step();
            _world.Events.Deliver();
        }

        Assert.IsFalse(LevelScenes.IsOn(_world.View, new("a")));
        AssertTold();
    }

    [TestMethod]
    public void WhoeverIsToBeHeldAndCannotBeFoundFailsTheStep()
    {
        Start("""{ "id": "a", "roles": { "captain": {}, "guard": { "held": false } }, "steps": [{ "wait": 0.2 }, { "hold": "guard", "within": 5 }] }""");
        Play("a");
        Run(1);
        _busy.Add("guard");
        _refuseThrows = true;
        Assert.AreEqual(1, StepWithErrors(10));
        AssertTold("a Finished");
    }

    [TestMethod]
    public void SkippingASceneWhosePeopleCannotBeFoundDoesWhatItDoesAfterwards()
    {
        Start("""{ "id": "a", "roles": { "captain": {} }, "waits": 5, "skippable": true, "steps": [{ "wait": 0.5 }], "afterwards": [{ "command": "say", "text": "after" }] }""");
        _busy.Add("captain");
        Play("a");
        Run(1);
        _refuseThrows = true;
        _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a")));
        Assert.AreEqual(1, StepWithErrors(3));
        AssertTold("after", "a Skipped");
    }
}
