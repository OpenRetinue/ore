// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content.Tests;
using Ore.Dialogue;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Presentation.Bodies;
using Ore.Presentation.Debugging;
using Ore.Presentation.Talking;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Presentation.Tests.Talking;

[TestClass]
public sealed class ConversationPresenterTests
{
    private const int TicksPerSecond = 20;

    private static readonly StackId Line = new("orders") { IsLine = true };
    private static readonly NavigationMesh Ground = CreateGround();

    private readonly Conversations _conversations;
    private readonly RuleSchema _schema;
    private readonly FakeScript _script = new();
    private World _world;
    private EntityId _hero;
    private EntityId _smith;

    public ConversationPresenterTests()
    {
        GameSetup setup = new(new MemoryContentFiles());
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 3,
                BlockedSeconds = 6,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.6f,
                NearGoalSeconds = 1.5f,
            },
            AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = Line });
        _conversations = setup.AddConversations(new ConversationOptions
        {
            Script = _script,
            Orders = orders,
            FindNode = (_, _, _) => "start",
        });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out _));
        _schema = schema;
        _world = Load(null);
        _hero = Create(0, 0);
        _smith = Create(0, 1);
    }

    [TestMethod]
    public void ThePageFollowsTheTalkFromLineToQuestionAndOnToTheEnd()
    {
        using ConversationPresenter presenter = Present();
        Begin(presenter);

        Assert.AreEqual("Well met.", presenter.Page!.Text);
        Assert.AreEqual(_hero, presenter.Page.Speaker);
        Assert.AreEqual("l1", presenter.Page.Id);
        Assert.AreSequenceEqual(["sad"], presenter.Page.Tags);
        Assert.AreSequenceEqual([FakeScript.Met], presenter.Page.Marks);
        Assert.IsEmpty(presenter.Page.Answers);
        Assert.IsFalse(presenter.Answer(0));
        Assert.IsTrue(presenter.GoOn());
        Step(presenter);

        PresentedPage question = presenter.Page!;
        Assert.AreSequenceEqual(["Buy", "Steal"], question.Answers.Select(answer => answer.Text));
        Assert.AreEqual("no gold", question.Answers[1].WhyClosed);
        Assert.AreSequenceEqual([FakeScript.Met], question.Answers[0].Marks);
        Assert.IsFalse(presenter.GoOn());
        Assert.IsFalse(presenter.Answer(1));
        Assert.IsFalse(presenter.Answer(2));
        Assert.IsTrue(presenter.Answer(0));
        Step(presenter);

        Assert.IsNull(presenter.Page);
        Assert.IsNull(presenter.Player);
    }

    [TestMethod]
    public void AWindowGivesARequestAsAnOrderAndIsToldWhyThereIsNone()
    {
        using ConversationPresenter presenter = Present();
        using PlayerOrders orders = new();
        orders.Begin(_world);
        Assert.IsFalse(presenter.TryGetGoOn(out _, out Refusal? without));
        Begin(presenter);

        Assert.IsTrue(presenter.TryGetGoOn(out GoOn next, out _));
        Assert.IsNull(orders.Give(_conversations.GoOnOrder, next.Speaker, next).Refusal);
        // A second click before the page has changed.
        Assert.IsFalse(presenter.TryGetGoOn(out _, out Refusal? late));
        Assert.IsFalse(presenter.GoOn());
        Step(presenter);

        Assert.IsFalse(presenter.TryGetAnswer(1, out _, out Refusal? closed));
        Assert.AreSequenceEqual(["ore:gone", "dialogue:not-now", "dialogue:not-now"], new[] { without, late, closed }.Select(why => why.Kind.Value));
        Assert.IsTrue(presenter.TryGetAnswer(0, out GoOn chosen, out _));
        Assert.IsNull(orders.Give(_conversations.GoOnOrder, chosen.Speaker, chosen).Refusal);
        Step(presenter);

        Assert.IsNull(presenter.Player);
    }

    [TestMethod]
    public void ATalkWithSecondsForEachLineIsOnlySubtitles()
    {
        using ConversationPresenter presenter = Present();
        _script.Settings = new ConversationSettings { SecondsPerLine = 2 };
        Begin(presenter);

        Assert.IsNull(presenter.Page);
        Assert.AreEqual("Well met.", presenter.Subtitles[_hero]);
        Assert.IsFalse(presenter.WantsWorldStopped);
    }

    [TestMethod]
    public void WhoeverTalksIsLookedAtUntilTheOtherIsBusyOrFarOffOrTheTalkEnds()
    {
        using ConversationPresenter presenter = Present();
        bool isBusy = false;
        TalkGaze near = new(_conversations, (_, who) => isBusy && who == _smith);
        TalkGaze nearer = new(_conversations, reach: 0.5f);
        Assert.IsNull(near.Find(_world.View, _smith));
        Begin(presenter);

        Assert.AreEqual(new GazeTarget(new BodyTarget(_hero)), near.Find(_world.View, _smith));
        Assert.AreEqual(new GazeTarget(new BodyTarget(_smith)), near.Find(_world.View, _hero));
        Assert.IsNull(nearer.Find(_world.View, _smith));
        isBusy = true;
        Assert.IsNull(near.Find(_world.View, _smith));
        isBusy = false;
        Assert.IsTrue(presenter.BreakOff());
        Step(presenter);

        Assert.IsNull(near.Find(_world.View, _smith));
    }

    [TestMethod]
    public void ATalkThatStopsTheWorldIsToldSo()
    {
        using ConversationPresenter presenter = Present();
        _script.Settings = new ConversationSettings { StopsWorld = true };
        Begin(presenter);

        Assert.IsTrue(presenter.WantsWorldStopped);
        Assert.IsEmpty(presenter.Subtitles);
    }

    [TestMethod]
    public void WithTwoTalksOfThePlayerTheFirstStaysUntilItEnds()
    {
        using ConversationPresenter presenter = new(_conversations, (_, view) => view.Roles["speaker"] != _smith);
        presenter.Attach(_world);
        _world.Attach(_hero, new Conversation(_smith));
        Step(presenter);
        EntityId first = presenter.Player!.Talk;
        EntityId other = Create(3, 0);
        _world.Attach(other, new Conversation(Create(3, 1)));
        for (int tick = 0; tick < 4; tick++)
        {
            Step(presenter);
            Assert.AreEqual(first, presenter.Player!.Talk);
        }

        _world.End(first, EndReason.Cancelled);
        Step(presenter);

        Assert.IsNotNull(presenter.Player);
        Assert.AreNotEqual(first, presenter.Player.Talk);
    }

    [TestMethod]
    public void BreakingOffEndsTheTalkAndALoadedWorldShowsTheTalkAgain()
    {
        using ConversationPresenter presenter = Present();
        Begin(presenter);
        _world = Load(_world);
        _conversations.EndChanged(_world);
        presenter.Attach(_world);
        presenter.Update();

        Assert.AreEqual("Well met.", presenter.Page!.Text);
        Assert.IsTrue(presenter.BreakOff());
        Step(presenter);

        Assert.IsNull(presenter.Page);
        Assert.IsFalse(presenter.BreakOff());
    }

    [TestMethod]
    public void AnExceptionOfTheGameNeitherKeepsAPageAwayForGoodNorTakesOneAway()
    {
        int throws = 2;
        List<string> written = [];
        using ConversationPresenter presenter = new(
            _conversations, (_, view) => throws-- > 0 ? throw new InvalidOperationException("Expected in this test.") : view.Roles["speaker"] == _hero, new FaultLog(written.Add));
        presenter.Attach(_world);
        Begin(presenter);
        Assert.AreEqual("Well met.", presenter.Page!.Text);
        Assert.ContainsSingle(written);

        throws = 1000;
        Assert.IsTrue(presenter.GoOn());
        Step(presenter);

        Assert.HasCount(2, presenter.Page!.Answers);
        Assert.ContainsSingle(written);
    }

    private static NavigationMesh CreateGround()
    {
        Vector3[] vertices = [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)];
        return NavigationMesh.Build(
            new NavigationGeometry { Vertices = vertices, Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1u, 1u] }, new NavigationMeshSettings());
    }

    private ConversationPresenter Present()
    {
        ConversationPresenter presenter = new(_conversations, (_, view) => view.Roles["speaker"] == _hero);
        presenter.Attach(_world);
        return presenter;
    }

    private EntityId Create(float x, float z)
    {
        EntityId body = _world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(new(x, 0, z)) });
        _world.Land();
        return body;
    }

    private void Begin(ConversationPresenter presenter)
    {
        _world.Attach(_hero, new Conversation(_smith));
        for (int tick = 0; tick < 30 && presenter.Player is null && presenter.Subtitles.Count == 0; tick++)
        {
            Step(presenter);
        }
    }

    private void Step(ConversationPresenter presenter)
    {
        for (int tick = 0; tick < 3; tick++)
        {
            _world.Step();
            _world.Events.Deliver();
            presenter.Update();
        }
    }

    private World Load(World? from)
    {
        byte[] saved = [];
        if (from is not null)
        {
            StateSnapshot snapshot = from.CreateSnapshot();
            from.CopyTo(snapshot);
            using MemoryStream json = new();
            using (Utf8JsonWriter writer = new(json))
            {
                snapshot.Write(writer);
            }
            saved = json.ToArray();
        }
        return from is null
            ? new World(_schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(Ground), avoidance: new DotRecastAvoidance(1f / TicksPerSecond)) { ThrowsOnRuleError = true }
            : World.Load(_schema, saved, navigator: new DotRecastNavigator(Ground), avoidance: new DotRecastAvoidance(1f / TicksPerSecond));
    }

    private sealed class FakeScript : IScript
    {
        public static ScriptMark Met { get; } = new("color", 0, 3, new Dictionary<string, string>());

        public ConversationSettings Settings { get; set; } = new();

        public ConversationSettings? Find(string node) => Settings;

        public ScriptStep Run(ScriptPlace place, IScriptWorld world) => new(
            place,
            place.Log.Count switch
            {
                0 => new LinePause(new ScriptLine("l1", "speaker", "Well met.", ["sad"]) { Marks = [Met] }),
                1 => new ChoicePause(
                    null,
                    [
                        new ScriptAnswer(new ScriptLine("a1", null, "Buy", []) { Marks = [Met] }, true, null),
                        new ScriptAnswer(new ScriptLine("a2", null, "Steal", []), false, "no gold"),
                    ]),
                _ => new EndPause(),
            });
    }
}
