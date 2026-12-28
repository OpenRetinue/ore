// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Scenes;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Dialogue.Tests;

[TestClass]
public sealed class TalkInSceneTests
{
    private sealed class Full : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private static readonly StackId Line = new("orders") { IsLine = true };

    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry { Vertices = [new(-10, 0, -10), new(-10, 0, 10), new(10, 0, 10), new(10, 0, -10)], Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] },
        new NavigationMeshSettings());

    private readonly TestScript _script = new();
    private readonly List<SceneEnd> _ends = [];
    private Conversations _talks = null!;
    private LevelScenes _scenes = null!;
    private Life _life = null!;
    private FactNames _facts = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private EntityId _hero;

    // The player's own talk begins the scene, which waits for its end and then has the two talk again.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SceneWaitsForATalkAndHasItsOwn(bool isSkipped)
    {
        _script.Nodes["chat"] = teller =>
        {
            teller.Do("play", "speech");
            teller.Say("wait");
        };
        _script.Nodes["speech"] = teller => teller.Say("listen");
        EntityId captain = Start("""
                [{ "id": "speech", "roles": { "captain": {}, "activator": {} }, "takesControl": "activator", "waits": 5,
                   "steps": [{ "command": "talk", "speaker": "captain", "listener": "activator", "text": "speech" }] }]
            """);

        _world.Attach(_hero, new Conversation(captain));
        Run(15);
        Assert.IsTrue(LevelScenes.IsOn(_world.View, new("speech")));
        Assert.AreEqual("dialogue:has-party", WorldRecord.Check(_world, [_hero])?.Kind.Value);
        GoOn("wait", _hero);
        Run(15);
        Assert.IsNotNull(_world.Check(new Attach(_hero, new TurnTo(new Face(facing: 0)))));
        if (isSkipped)
        {
            _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("speech")));
        }
        else
        {
            GoOn("listen", captain);
        }
        Run(1);

        Assert.AreEqual(isSkipped ? SceneEnd.Skipped : SceneEnd.Finished, Assert.ContainsSingle(_ends));
        Assert.IsFalse(_talks.TryFind(_world.View, _hero, out _));
        Assert.IsNull(WorldRecord.Check(_world, [_hero]));
        Assert.IsNull(_world.Check(new Attach(_hero, new TurnTo(new Face(facing: 0)))));
    }

    [TestMethod]
    public void NextSceneTalksToWhoeverHasJustTalked()
    {
        _script.Nodes["one"] = teller => teller.Say("first");
        _script.Nodes["two"] = teller => teller.Say("second");
        EntityId captain = Start("""
            [{ "id": "first", "roles": { "captain": { "held": false }, "activator": { "held": false } }, "steps": [
               { "command": "talk", "speaker": "captain", "listener": "activator", "text": "one" }, { "command": "play", "scene": "second" }] },
             { "id": "second", "roles": { "captain": {}, "activator": {} }, "steps": [
               { "command": "talk", "speaker": "captain", "listener": "activator", "text": "two" }] }]
            """);
        _world.Attach(_world.Entity, new PlayScene(new("first")) { Activator = _hero });
        Run(15);
        GoOn("first", captain);
        Run(15);
        GoOn("second", captain);
    }

    // Whoever was let go is held by the talk alone, and one who is down is there and takes no part.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SomebodyTalksToWhoeverTheSceneHasLetGo(bool isDown)
    {
        _script.Nodes["speech"] = teller => teller.Say("listen");
        EntityId captain = Start("""
            [{ "id": "speech", "roles": { "captain": {}, "activator": {} }, "takesControl": "activator", "steps": [
               { "wait": 0.2 }, { "release": "activator" }, { "wait": 0.5 }, { "command": "talk", "speaker": "captain", "listener": "activator", "text": "speech" }, { "wait": 0.2 }] }]
            """);
        _world.Attach(_world.Entity, new PlayScene(new("speech")) { Activator = _hero });
        Run(5);
        Attach turn = new(_hero, new TurnTo(new Face(facing: 0)));
        Assert.IsNull(_world.Check(turn));
        if (isDown)
        {
            _world.Request(_life.Kill, new Kill(_hero));
        }
        Run(5);
        Assert.AreEqual(!isDown, _talks.TryFind(_world.View, _hero, out _));
        Assert.IsNotNull(_world.Check(turn));
        if (!isDown)
        {
            GoOn("listen", captain);
        }
        Run(5);

        Assert.AreEqual(SceneEnd.Finished, Assert.ContainsSingle(_ends));
    }

    // The two orders are of one line. A full save in the middle has both.
    [TestMethod]
    [DataRow("captain", false)]
    [DataRow("captain", true)]
    [DataRow("activator", false)]
    [DataRow("activator", true)]
    public void SomebodyInATalkPlaysAClipAndTheTalkGoesOn(string who, bool isClipFirst)
    {
        _script.Nodes["speech"] = teller => teller.Say("listen");
        _script.Settings["speech"] = new() { SecondsPerLine = 10 };
        string talk = """{ "command": "talk", "speaker": "captain", "listener": "activator", "text": "speech", "ifFails": "end" }""";
        string clip = $$"""{ "command": "animate", "who": "{{who}}", "clip": "point", "seconds": 5, "ifFails": "end" }""";
        EntityId captain = Start($$"""
            [{ "id": "speech", "roles": { "captain": {}, "activator": {} }, "takesControl": "activator", "steps": [{ "all": [{{(isClipFirst ? clip : talk)}}, {{(isClipFirst ? talk : clip)}}] }] }]
            """);
        EntityId playing = who == "captain" ? captain : _hero;
        _world.Attach(_world.Entity, new PlayScene(new("speech")) { Activator = _hero });
        Run(20);
        Reload();
        Run(20);
        Assert.IsTrue(_world.View.TryGetClip(playing, out CurrentClip shown));
        Assert.AreEqual(4, shown.Elapsed, 0.3f);
        Assert.IsTrue(_talks.TryFind(_world.View, captain, out _));

        Run(15);
        Assert.IsFalse(_world.View.TryGetClip(playing, out _));
        Assert.IsTrue(_talks.TryFind(_world.View, captain, out _));
        Assert.IsEmpty(_ends);

        Run(55);
        Assert.AreEqual(SceneEnd.Finished, Assert.ContainsSingle(_ends));
    }

    // The two stand 2 m apart on the x axis and look at each other, and the scene turns one of them to positive z or sends them there, out of the reach of the talk.
    [TestMethod]
    [DataRow("captain", 0f, false)]
    [DataRow("captain", 1f, false)]
    [DataRow("activator", 0f, false)]
    [DataRow("activator", 1f, false)]
    [DataRow("captain", 0f, true)]
    [DataRow("captain", 1f, true)]
    [DataRow("activator", 0f, true)]
    [DataRow("activator", 1f, true)]
    public void ASceneMovesSomebodyInItsTalkAndTheTalkGoesOn(string who, float after, bool walks)
    {
        int x = who == "captain" ? 2 : 0;
        string order = walks ? $$"""{ "command": "walk", "who": "{{who}}", "to": [{{x}}, 0, 8], "speed": 4, "ifFails": "end" }""" : $$"""{ "command": "face", "who": "{{who}}", "at": [{{x}}, 0, 5], "ifFails": "end" }""";
        _script.Nodes["speech"] = teller => teller.Say("listen");
        EntityId captain = Start($$"""
            [{ "id": "speech", "roles": { "captain": {}, "activator": {} }, "takesControl": "activator", "steps": [
               { "all": [{ "command": "talk", "speaker": "captain", "listener": "activator", "text": "speech", "ifFails": "end" },
                         { "steps": [{ "wait": {{after}} }, {{order}}, { "sets": [{ "fact": "activator.heard", "add": 1 }] }] }] }] }]
            """.Replace("{ \"wait\": 0 }, ", "", StringComparison.Ordinal));
        EntityId turned = who == "captain" ? captain : _hero;
        _world.Attach(_world.Entity, new PlayScene(new("speech")) { Activator = _hero });
        Run((int)(after * 10) + 2);
        Reload();
        Run(5);
        Assert.IsTrue(_talks.TryFind(_world.View, captain, out EntityId talk) && _talks.TryGetView(_world.View, talk, out _), "the text does not wait for a turn that the scene has replaced");
        Run(25);

        Assert.AreEqual(0, _world.View.GetFacing(turned), 0.1f, "the talk does not turn them back");
        Assert.AreEqual(walks ? 8 : 0, _world.View.GetPlace(turned).Position.Z, 0.1f);
        EntityId other = who == "captain" ? _hero : captain;
        Vector3 way = _world.View.GetPlace(turned).Position - _world.View.GetPlace(other).Position;
        Assert.AreEqual(MathF.Atan2(way.X, way.Z), _world.View.GetFacing(other), 0.1f, "the other one still looks at them");
        Assert.AreEqual(1, Read("heard", _hero), "the step is done");
        Assert.IsEmpty(_ends);
        GoOn("listen", captain);
        Run(5);
        Assert.AreEqual(SceneEnd.Finished, Assert.ContainsSingle(_ends));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ATurnBesideATalkOutlivesTheTalkAndEndsWithTheScene(bool isSkipped)
    {
        _script.Nodes["speech"] = teller => teller.Say("listen");
        EntityId captain = Start("""
            [{ "id": "speech", "roles": { "captain": {}, "activator": {} }, "takesControl": "activator", "steps": [
               { "all": [{ "command": "talk", "speaker": "captain", "listener": "activator", "text": "speech" },
                         { "steps": [{ "wait": 1 }, { "command": "face", "who": "captain", "at": [5, 0, 0] }] }] }] }]
            """);
        _world.Attach(_world.Entity, new PlayScene(new("speech")) { Activator = _hero });
        List<EntityId> line = [];
        for (int step = 0; line.Count < 2 && step < 20; step++)
        {
            Run(1);
            _world.View.FindStack(captain, Line, line);
        }
        Assert.HasCount(2, line);
        if (isSkipped)
        {
            _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("speech")));
        }
        else
        {
            GoOn("listen", captain);
        }
        Run(2);
        _world.View.FindStack(captain, Line, line);
        Assert.HasCount(isSkipped ? 0 : 1, line);
        Run(20);

        Assert.AreEqual(isSkipped ? SceneEnd.Skipped : SceneEnd.Finished, Assert.ContainsSingle(_ends));
        Assert.AreEqual(!isSkipped, MathF.Abs(_world.View.GetFacing(captain) - (MathF.PI / 2)) < 0.1f, _world.View.GetFacing(captain).ToString(CultureInfo.InvariantCulture));
    }

    // A trigger that orders something else has changed its mind, as a brain has.
    [TestMethod]
    [DataRow("player")]
    [DataRow("another scene")]
    [DataRow("trigger")]
    public void OnlyTheSceneOfATalkTurnsSomebodyBesideIt(string giver)
    {
        _script.Nodes["speech"] = teller => teller.Say("listen");
        const string Turn = """{ "command": "face", "who": "captain", "at": [2, 0, 5] }""";
        const string Talk = """{ "command": "talk", "speaker": "captain", "listener": "activator", "text": "speech" }""";
        EntityId captain = Start($$"""
            [{ "id": "speech", "roles": { "captain": { "held": false }, "activator": {} }, "steps": [{{Talk}}] },
             { "id": "turn", "roles": { "captain": { "held": false } }, "steps": [{{Turn}}] }]
            """, $$"""[{ "id": "talks", "on": [{ "talkEnded": "captain" }], "times": 1, "do": [{{Talk}}, {{Turn}}] }]""");
        if (giver == "trigger")
        {
            EntityId first = _world.Attach(captain, new Conversation(_hero) { Node = "speech" });
            Run(10);
            _world.End(first);
            Run(20);
            Assert.IsFalse(_talks.TryFind(_world.View, captain, out _));
            Assert.AreEqual(0, _world.View.GetFacing(captain), 0.1f);
            return;
        }
        _world.Attach(_world.Entity, new PlayScene(new("speech")) { Activator = _hero });
        Run(10);
        Assert.IsTrue(_talks.TryFind(_world.View, captain, out EntityId talk));
        TurnTo turn = new(new Face(facing: 0));
        Assert.IsNotNull(_world.Check(new Attach(_hero, turn)));
        if (giver == "player")
        {
            _world.Attach(captain, turn);
        }
        else
        {
            _world.Attach(_world.Entity, new PlayScene(new("turn")));
        }
        Run(3);
        Assert.IsFalse(_world.View.Exists(talk));
    }

    [TestMethod]
    public void AClipThatIsPutBehindATalkWaitsForItsEnd()
    {
        _script.Nodes["speech"] = teller => teller.Say("listen");
        EntityId captain = Start("[]");
        _world.Attach(captain, new Conversation(_hero) { Node = "speech" });
        Run(5);
        _world.Attach(new Attach(captain, new Animate("point", 5)) { Placing = Placing.AtEnd });
        Run(5);
        Assert.IsFalse(_world.View.TryGetClip(captain, out _));
        GoOn("listen", captain);
        Run(5);
        Assert.IsTrue(_world.View.TryGetClip(captain, out _));
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AClipWithoutAnEndGoesOnInATalkOnlyIfItWasOrderedThere(bool isListener, bool isOrderedThere)
    {
        _script.Nodes["speech"] = teller => teller.Say("listen");
        EntityId captain = Start("[]");
        EntityId playing = isListener ? _hero : captain;
        Animate hammering = new("hammer", 2) { Loops = true };
        if (!isOrderedThere)
        {
            _world.Attach(playing, hammering);
            Run(5);
        }
        _world.Attach(captain, new Conversation(_hero) { Node = "speech" });
        Run(5);
        if (isOrderedThere)
        {
            _world.Attach(playing, hammering);
            Run(5);
        }
        Assert.AreEqual(isOrderedThere, _world.View.TryGetClip(playing, out _));

        GoOn("listen", captain);
        Run(5);
        Assert.AreEqual(isListener || isOrderedThere, _world.View.TryGetClip(playing, out _), "what a listener did goes on");
    }

    [TestMethod]
    [DataRow("the talk ends", false, "point")]
    [DataRow("another order", false, null)]
    [DataRow("another clip", true, "nod")]
    [DataRow("a stun", true, "point")]
    [DataRow("an order in front", true, "point")]
    public void WhatHappensToATalkAndTheClipOfItsSpeaker(string what, bool isTalkLeft, string? clipLeft)
    {
        _script.Nodes["speech"] = teller => teller.Say("listen");
        EntityId captain = Start("[]");
        EntityId talk = _world.Attach(captain, new Conversation(_hero) { Node = "speech" });
        EntityId clip = _world.Attach(captain, new Animate("point", 5));
        Run(20);
        Assert.IsTrue(_world.View.IsAwake(talk) && _world.View.IsAwake(clip));
        List<EntityId> line = [];
        _world.View.FindStack(captain, Line, line);
        Assert.AreSequenceEqual([talk, clip], line, "the talk is the present order");
        switch (what)
        {
            case "the talk ends":
                GoOn("listen", captain);
                break;
            case "another order":
                _world.Attach(captain, new TurnTo(new Face(facing: 1)));
                break;
            case "another clip":
                _world.Attach(captain, new Animate("nod", 5));
                break;
            case "a stun":
                _world.Attach(captain, new Hold { Condition = "stunned", Seconds = 1 });
                break;
            default:
                _world.Attach(new Attach(captain, new JumpTo(new Jump(new NavigationPlace(new Vector3(2, 0, 0)), 1, 0))) { Placing = Placing.InFront });
                break;
        }
        Run(5);
        if (what is "a stun" or "an order in front")
        {
            Assert.IsFalse(_world.View.IsAwake(talk) || _world.View.IsAwake(clip), "both wait");
        }
        Run(15);

        Assert.AreEqual(isTalkLeft, _world.View.Exists(talk) && _world.View.IsAwake(talk));
        Assert.AreEqual(clipLeft, _world.View.TryGetClip(captain, out CurrentClip shown) ? shown.Name : null);
        if (isTalkLeft)
        {
            GoOn("listen", captain);
        }
    }

    // The hero talks to the captain by themselves, or the captain to the hero in a scene, whose talk counts as any other.
    [TestMethod]
    [DataRow(false, "over")]
    [DataRow(true, "over")]
    [DataRow(false, "broken off")]
    [DataRow(false, "captain gone")]
    [DataRow(false, "not begun")]
    public void TriggerKnowsWhoseTalkHasEnded(bool isInScene, string how)
    {
        _script.Nodes["chat"] = _script.Nodes["speech"] = teller => teller.Say("listen");
        EntityId captain = Start("""
            [{ "id": "speech", "roles": { "captain": {}, "activator": {} }, "steps": [
               { "command": "talk", "speaker": "captain", "listener": "activator", "text": "speech" }, { "wait": 1 }] }]
            """, """
            [{ "id": "after", "on": [{ "talkEnded": "captain" }], "when": "speaker.spoke == 0", "delay": 0.3, "sets": [{ "fact": "speaker.spoke", "add": 1 }],
               "do": [{ "sets": [{ "fact": "listener.heard", "add": 1 }] }, { "sets": [{ "fact": "activator.was_with", "add": 1 }] }] },
             { "id": "leaves", "on": [{ "talkEnded": "captain" }], "do": [{ "command": "face", "who": "captain", "at": [2, 0, 3] }] }]
            """);
        EntityId talk = default;
        if (isInScene)
        {
            _world.Attach(_world.Entity, new PlayScene(new("speech")) { Activator = _hero });
        }
        else
        {
            _world.PutBodies([new BodyPlacement(_hero, new NavigationPlace(new Vector3(how == "not begun" ? -5 : 0, 0, 0)))]);
            talk = _world.Attach(_hero, new Conversation(captain) { WalkSpeed = 4 });
        }
        Run(5);
        Assert.AreEqual(how != "not begun", _talks.TryFind(_world.View, _hero, out _));
        switch (how)
        {
            case "over":
                GoOn("listen", captain);
                break;
            case "captain gone":
                _world.Remove(captain);
                break;
            default:
                _world.End(talk);
                break;
        }
        Run(2);
        Assert.AreEqual(0, Read("spoke", _hero) + Read("spoke", captain), "it waits before it acts");
        Run(5);

        (EntityId speaker, EntityId listener) = isInScene ? (captain, _hero) : (_hero, captain);
        int times = how == "not begun" ? 0 : 1;
        Assert.AreEqual(times, Read("spoke", speaker));
        Assert.AreEqual(how == "captain gone" ? 0 : times, Read("heard", listener));
        Assert.AreEqual(times, Read("was_with", _hero));
        Assert.AreEqual(0, Read("spoke", listener) + Read("heard", speaker) + Read("was_with", captain));
        if (!isInScene && how is ("over" or "broken off"))
        {
            Assert.AreEqual(0, _world.View.GetFacing(captain), 0.1f, "whoever has talked is free when the trigger acts");
        }
    }

    private float Read(string fact, EntityId who) => _world.View.Exists(who) ? _world.View.GetFact(_facts[fact], who) : 0;

    private EntityId Start(string scenes, string? triggers = null)
    {
        MemoryContentFiles files = new()
        {
            ["facts/all.json"] = """
                [{ "id": "spoke", "type": "number", "of": "actor" }, { "id": "heard", "type": "number", "of": "actor" }, { "id": "was_with", "type": "number", "of": "actor" }]
                """,
            ["entities/all.json"] = """[{ "id": "man", "body": { "radius": 0.3, "height": 1.8 } }]""",
            ["levels/cave.json"] = """[{ "id": "captain", "what": "man", "at": [2, 0, 0] }]""",
            ["scenes/all.json"] = scenes,
        };
        if (triggers is not null)
        {
            files["triggers/all.json"] = triggers;
        }
        GameSetup setup = new(files);
        _facts = setup.Facts;
        RuleSchemaBuilder rules = setup.Rules;
        _life = rules.AddLife(new Full());
        rules.AddMovement(new MovementOptions
        {
            AgentTypes = [new NavigationAgentType { Radius = 0.3f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
            TurnRateOf = static (_, _) => 6,
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 3,
                BlockedSeconds = 6,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.6f,
                NearGoalSeconds = 1,
            }
        });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = Line });
        setup.AddHolds(rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true }));
        setup.AddOrderCommands(orders);
        rules.AddGroups(new GroupOptions());
        rules.AddVolumes(new VolumeOptions());
        _talks = setup.AddConversations(new ConversationOptions { Script = _script, Orders = orders, FindNode = (_, _, _) => "chat" });
        Levels levels = setup.AddLevels(setup.AddEntities(new EntityOptions { GetStates = _ => [_life.WithFull()] }));
        _scenes = setup.AddScenes(new SceneOptions
        {
            Levels = levels,
            Refuse = (world, who) => _talks.TryFind(world, who, out _) ? new Refusal("they talk") : null,
        });
        LevelTriggers? added = triggers is null ? null : setup.AddTriggers(new TriggerOptions { Levels = levels });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
        _world = new(schema, 10, seed: 1, navigator: new DotRecastNavigator(Floor)) { ThrowsOnRuleError = true };
        _hero = _world.Create(new NewEntity { Body = new CylinderShape(0.3f, 1.8f), Place = new NavigationPlace(Vector3.Zero), States = [_life.WithFull()] });
        levels.Create(_world, "cave");
        added?.Begin(_world);
        _world.Events.Listen<SceneEnded>(told => _ends.Add(told.Event.How));
        Run(1);
        Assert.IsTrue(_world.View.TryFind(new("captain"), out EntityId captain));
        return captain;
    }

    private void Reload()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray(), navigator: new DotRecastNavigator(Floor));
        _world.ThrowsOnRuleError = true;
        _world.Events.Listen<SceneEnded>(told => _ends.Add(told.Event.How));
    }

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }

    private void GoOn(string text, EntityId speaker)
    {
        Assert.IsTrue(_talks.TryFind(_world.View, speaker, out EntityId talk));
        Assert.IsTrue(_talks.TryGetView(_world.View, talk, out ConversationView? view));
        Assert.AreEqual(text, ((LinePause)view!.Waits).Line.Text);
        _world.Request(_talks.GoOn, view.GoOn());
    }
}
