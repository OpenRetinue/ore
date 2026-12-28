// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Dialogue;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Presentation.Scenes;
using Ore.Presentation.Talking;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Presentation.Tests.Scenes;

/// <summary>A game with one captain, one hero and two scenes: a meeting with a walk and a talk, and one that never ends.</summary>
internal sealed class MeetingGame : IDisposable
{
    private const int TicksPerSecond = 10;

    // A walk and a talk with a question, and the party is let go before the end.
    private const string Meeting = """
        [{ "id": "meeting", "roles": { "captain": {}, "activator": {} }, "takesControl": "activator", "steps": [
             { "command": "walk", "who": "captain", "to": [5, 0, 0], "speed": 2 },
             { "command": "talk", "speaker": "captain", "listener": "activator", "text": "meeting" },
             { "sets": [{ "fact": "met", "to": true }] },
             { "release": "activator" },
             { "command": "walk", "who": "captain", "to": [2, 0, 4], "speed": 2 },
             { "sets": [{ "fact": "left", "to": true }] }] },
         { "id": "endless", "roles": { "activator": {} }, "takesControl": "activator", "steps": [{ "wait": 1000 }] },
         { "id": "parade", "roles": { "captain": {}, "activator": {} }, "steps": [{ "timeline": "salute", "cast": { "walker": "captain", "jumper": "activator" } }] }]
        """;

    private static readonly NavigationMesh Ground = NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices = [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1u, 1u],
        },
        new NavigationMeshSettings());

    public MeetingGame(bool talksStopTheWorld = false)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = """[{ "id": "met", "type": "flag" }, { "id": "left", "type": "flag" }]""",
            ["entities/all.json"] = """[{ "id": "man", "body": { "radius": 0.3, "height": 1.8 } }]""",
            ["levels/cave.json"] = """[{ "id": "captain", "what": "man", "at": [2, 0, 0] }]""",
            ["scenes/all.json"] = Meeting,
            ["timelines/all.json"] = """
                [{ "id": "salute", "seconds": 3, "entries": [
                    { "effectTime": 2, "command": "walk", "who": "walker", "to": [5, 0, 0] },
                    { "effectTime": 2, "command": "jump", "who": "jumper", "to": [1, 0, 0], "seconds": 0.5, "height": 1 }] }]
                """,
        });
        RuleSchemaBuilder rules = setup.Rules;
        Life life = rules.AddLife(new Full());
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
                NearGoalSeconds = 1,
            },
            AgentTypes = [new NavigationAgentType { Radius = 0.3f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        setup.AddOrderCommands(orders);
        rules.AddGroups(new GroupOptions());
        rules.AddVolumes(new VolumeOptions());
        Conversations talks = setup.AddConversations(new ConversationOptions { Script = new Speech(talksStopTheWorld), Orders = orders, FindNode = (_, _, _) => "meeting" });
        Levels levels = setup.AddLevels(setup.AddEntities(new EntityOptions { GetStates = _ => [life.WithFull()] }));
        Scenes = setup.AddScenes(new SceneOptions { Levels = levels });
        Facts = setup.Facts;
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        World = new World(schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(Ground), avoidance: new DotRecastAvoidance(1f / TicksPerSecond)) { ThrowsOnRuleError = true };
        Hero = World.Create(new NewEntity { Body = new CylinderShape(0.3f, 1.8f), Place = new NavigationPlace(Vector3.Zero), States = [life.WithFull()] });
        levels.Create(World, "cave");
        View = new ScenesView(Scenes, static (_, _) => null);
        Talks = new ConversationPresenter(talks, static (_, _) => true);
        Talks.Attach(World);
        Step();
    }

    public World World { get; }

    public FactNames Facts { get; }

    public LevelScenes Scenes { get; }

    public ScenesView View { get; }

    public ConversationPresenter Talks { get; }

    public EntityId Hero { get; }

    public void Dispose() => Talks.Dispose();

    public void Step(bool isPaused = false)
    {
        if (isPaused)
        {
            World.StepPaused();
        }
        else
        {
            World.Step();
        }
        World.Events.Deliver();
        Talks.Update();
    }

    public string Describe()
    {
        Assert.IsTrue(World.View.TryFind(new("captain"), out EntityId captain));
        Vector3 at = World.View.GetPlace(captain).Position;
        return FormattableString.Invariant(
            $"captain at {at.X:0.0} {at.Z:0.0}, met {World.View.GetFact(Facts["met"])}, left {World.View.GetFact(Facts["left"])}, played {Scenes.CountOf(World.View, new("meeting"))}, talk {Talks.Player is not null}, held {View.HasNoControl(World.View, [Hero])}");
    }

    private sealed class Full : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    // Two lines, a question and a line.
    private sealed class Speech(bool stopsTheWorld) : IScript
    {
        public ConversationSettings? Find(string node) => new() { StopsWorld = stopsTheWorld };

        public ScriptStep Run(ScriptPlace place, IScriptWorld world) => new(
            place,
            place.Log.Count switch
            {
                2 => new ChoicePause(null, [new ScriptAnswer(new ScriptLine("yes", null, "Yes", []), true, null), new ScriptAnswer(new ScriptLine("no", null, "No", []), true, null)]),
                4 => new EndPause(),
                int line => new LinePause(new ScriptLine($"line{line}", "speaker", "Hear me.", [])),
            });
    }
}
