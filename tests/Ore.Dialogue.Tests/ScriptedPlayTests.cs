// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Dialogue.Tests;

/// <summary>A small level that a <see cref="ScriptedPlayer"/> plays: a door, somebody who talks to whoever comes by, and a fight.</summary>
[TestClass]
public sealed class ScriptedPlayTests
{
    private static readonly NavigationAgentType WalkerType = new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 };

    private sealed class Hundred : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly TestScript _script = new();
    private Life _life = null!;
    private ActorOrders _orders = null!;
    private Usables _usables = null!;
    private Abilities _abilities = null!;
    private Conversations _talks = null!;
    private World _world = null!;
    private EntityId _hero;
    private EntityId _potion;

    // The talk stops the world in the middle of the walk, and the attack ends when the potion is due.
    [TestMethod]
    public void AScriptAnswersOnTheWayAndDrinksInAFight()
    {
        _script.Nodes["halt"] = teller =>
        {
            teller.Say("halt");
            teller.Ask(("closed", false), ("a friend", true));
            teller.Say("pass");
        };
        _script.Settings["halt"] = new() { StopsWorld = true };
        _script.Nodes["chat"] = teller => teller.Say("well done");
        Start();
        EntityId wolf = Find("wolf");
        AbilityDefinition slash = _abilities.Find(new("slash"))!;
        using PlayerOrders orders = new();
        orders.Begin(_world);
        ScriptedStep[] steps =
        [
            new("open the door", 100, (_, orders) => orders.Give(_usables.UseOrder, _hero, new UseThingOrder(Find("door"), 4))),
            new("past the guard", 200, (_, orders) => orders.Give(_orders.Walk, _hero, new WalkOrder(new NavigationPlace(new(0, 0, 6)), 4)))
            {
                IsReached = world => world.GetPlace(_hero).Position.Z > 5.5f,
            },
            new("fight", 400, (_, orders) => orders.Give(_abilities.UseOrder, _hero, new AbilityOrder(slash, new(wolf))))
            {
                IsReached = world => _life.GetCondition(world, wolf) == LifeCondition.Dead,
            },
            new("report", 200, (_, orders) => orders.Give(_talks.TalkOrder, _hero, new TalkOrder(Find("guard"), 4))),
        ];
        using ScriptedPlayer player = new(orders, steps, new() { GiveMeanwhile = AnswerOrDrink });

        bool isAttacked = false;
        for (int call = 0; !player.IsOver && call < 1000; call++)
        {
            if (player.Step?.Name == "fight" && !isAttacked)
            {
                isAttacked = true;
                Assert.IsNull(_abilities.Use(_world, wolf, _abilities.Find(new("bite"))!, new(_hero)));
            }
            if (TryGetTalk(_world.View, out ConversationView? view) && view!.Settings.StopsWorld)
            {
                _world.StepPaused();
            }
            else
            {
                _world.Step();
            }
            _world.Events.Deliver();
            player.Update();
        }

        using StringWriter text = new(CultureInfo.InvariantCulture);
        orders.WriteTo(text);
        string told = text.ToString();
        Assert.IsTrue(player.IsOver, told);
        Assert.HasCount(4, player.Results);
        Assert.IsTrue(player.Results.All(static result => result is { End: ScriptedStepEnd.Done, Reasons.Count: 0 }), string.Join('\n', player.Results) + '\n' + told);
        List<OrderEntry> lines = [];
        orders.CopyTo(lines);
        int Count(string kind, string what) => lines.Count(line => line.Kind.ToString() == kind && (what.Length == 0 || line.Note.What.ToString() == what));
        Assert.AreEqual(1, Count("ore:walk", ""), "the walk goes on after the talk");
        Assert.AreEqual(4, Count("dialogue:go-on", ""));
        int drinks = Count("abilities:use", "drink");
        Assert.IsGreaterThan(0, drinks, told);
        Assert.AreEqual(1 + drinks, Count("abilities:use", "slash"), "the attack is given anew after each potion");
    }

    private OrderReply AnswerOrDrink(World world, PlayerOrders orders)
    {
        if (TryGetTalk(world.View, out ConversationView? view))
        {
            return view!.Waits switch
            {
                LinePause => orders.Give(_talks.GoOnOrder, _hero, view.GoOn()),
                ChoicePause choice => orders.Give(_talks.GoOnOrder, _hero, view.Answer(choice.Answers.ToList().FindIndex(static answer => answer.IsOpen))),
                _ => default,
            };
        }
        return world.View.Get(_hero, _life) < 34 ? orders.Give(_abilities.UseOrder, _hero, new AbilityOrder(null, new(_hero)) { Item = _potion }) : default;
    }

    private bool TryGetTalk(WorldView world, out ConversationView? view)
    {
        view = null;
        return _talks.TryFind(world, _hero, out EntityId talk) && _talks.TryGetView(world, talk, out view);
    }

    private void Start()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """
                [{ "id": "man", "body": { "radius": 0.4, "height": 1.8 } }, { "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "holds": [{ "item": "potion" }] },
                 { "id": "potion", "isItem": true, "use": { "ability": "drink", "uses": 9 } }]
                """,
            ["levels/yard.json"] = """
                [{ "id": "door", "volume": { "shape": { "kind": "box", "size": [10, 2, 0.4], "facing": 0 } }, "at": [0, 1, -5],
                   "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 0.5 }, "blocks": { "rule": "things:blocks", "in": ["closed"], "sight": false },
                     "usable": { "rule": "things:usable" } } },
                 { "id": "plate", "volume": { "shape": { "kind": "box", "size": [10, 2, 1], "facing": 0 } }, "at": [0, 1, 0] },
                 { "id": "guard", "what": "man", "at": [3, 0, 1] }, { "id": "wolf", "what": "man", "at": [0, 0, 12] }]
                """,
            ["triggers/all.json"] = """
                [{ "id": "halts", "on": [{ "entered": "plate" }], "times": 1, "do": [{ "command": "talk", "speaker": "guard", "listener": "activator", "text": "halt" }] }]
                """,
            ["abilities/all.json"] = """
                [{ "id": "slash", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.3, "recovery": 0.3, "repeats": true, "do": [{ "strike": { "harm": [{ "least": 10 }] } }] },
                 { "id": "bite", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.3, "recovery": 0.3, "repeats": true, "do": [{ "strike": { "harm": [{ "least": 15 }] } }] },
                 { "id": "drink", "targets": "self", "windUp": 0.2, "do": [{ "gives": { "life": 60 }, "to": "user" }] }]
                """,
        });
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddItems(new ItemOptions());
        rules.AddGroups(new GroupOptions());
        _life = rules.AddLife(new Hundred());
        BodyMovement movement = rules.AddMovement(new MovementOptions
        {
            AgentTypes = [WalkerType],
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 4,
                BlockedSeconds = 10,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
        });
        _orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        setup.AddOrderCommands(_orders);
        Mechanisms mechanisms = setup.AddMechanisms();
        setup.AddClocks();
        _usables = setup.AddUsables(new UsableOptions { Mechanisms = mechanisms, Movement = movement, Orders = _orders });
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = _orders,
            Entities = entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = static (_, user, target) => user != target },
            Amounts = new Dictionary<string, Amount> { ["life"] = _life },
        });
        _talks = setup.AddConversations(new ConversationOptions { Script = _script, Orders = _orders, FindNode = static (_, _, _) => "chat" });
        Levels levels = setup.AddLevels(entities);
        LevelTriggers triggers = setup.AddTriggers(new TriggerOptions { Levels = levels });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        NavigationMesh floor = NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = [new(-5, 0, -15), new(-5, 0, 15), new(5, 0, 15), new(5, 0, -15)],
                Triangles = [0, 1, 2, 0, 2, 3],
                TriangleLayers = [1, 1],
            },
            new NavigationMeshSettings());
        _world = new World(schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(floor)) { ThrowsOnRuleError = true };
        triggers.Begin(_world);
        levels.Create(_world, "yard");
        _hero = _world.Create(entities.Make(new DefinitionId("hero"), new NavigationPlace(new(0, 0, -12))));
        _world.Step();
        List<EntityId> held = [];
        _world.View.FindHeld(_hero, held);
        _potion = Assert.ContainsSingle(held);
    }

    private EntityId Find(string name) => _world.View.TryFind(new(name), out EntityId found) ? found : throw new AssertFailedException($"There is no '{name}'.");
}
