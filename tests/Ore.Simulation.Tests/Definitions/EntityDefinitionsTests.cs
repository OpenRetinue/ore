// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Attributes;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Loot;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Definitions;

[TestClass]
public sealed partial class EntityDefinitionsTests
{
    private const string Content = """
        [
          { "id": "actor", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "walks": { "rule": "trait", "name": "walks", "strength": 1 } } },
          { "id": "undead", "inherits": "actor", "rules": { "cold": { "rule": "trait", "name": "cold", "strength": 3 } }, "facts": { "mood": "angry" } },
          { "id": "shooter", "rules": { "aims": { "rule": "trait", "name": "aims", "strength": 1 } }, "equipment": "human", "holds": [{ "item": "bow", "worn": true }, { "table": "pocket" }] },
          { "id": "archer", "inherits": ["undead", "shooter"], "price": 7, "rules": { "walks": { "strength": 2 }, "cold": null } },
          { "id": "bow", "isItem": true, "price": 20, "takes": { "hand": 1 } },
          { "id": "coin", "isItem": true, "stack": 3 },
          { "id": "door", "volume": { "shape": { "kind": "box", "size": [2, 2, 0.5], "facing": 0 }, "offset": [0, 1, 1] } },
          { "id": "arrow", "projectile": { "speed": 25, "seconds": 3, "gravity": 9.81, "mass": 0.05, "passesThrough": 2, "hitsAgainAfter": 1.5, "bounces": { "most": 2, "elasticity": 0.5 } } },
          { "id": "fire_arrow", "inherits": "arrow", "projectile": { "speed": 20 } }
        ]
        """;

    private sealed record Thing : EntityDefinition
    {
        public int Price { get; init; }
    }

    private sealed class MostItems(int most) : ItemRoom
    {
        private readonly int _most = most;

        protected internal override Refusal? Find(in RoomChange change, ItemPlacing placing) =>
            change.After.Length > _most ? new Refusal("it is full") : null;
    }

    private sealed record Trait(string Name, int Strength) : RuleParameters;

    private sealed class TraitRule : Rule<Trait>;

    private sealed record Orders(string Command, Dictionary<string, JsonElement> Arguments) : RuleParameters;

    // Gives a command, as a trigger would.
    private sealed class OrdersRule(GameCommands commands, FactNames names) : Rule<Orders>, IReactTo<Attached>, ICommandGiver
    {
        private readonly GameCommands _commands = commands;
        private readonly FactNames _names = names;

        public void React(RuleContext rule, in Attached happened)
        {
            Orders orders = Parameters(rule);
            Assert.IsTrue(_commands.TryRead(orders.Command, orders.Arguments, out PreparedCommand? command, out string? problem), problem);
            command.Start(rule, new FactScope(_names, rule.World), this);
        }

        public void Follow<TOutcome>(Request<TOutcome> request)
            where TOutcome : struct
        {
        }

        public void FollowRule(RuleContext rule, in Attach attach)
        {
        }
    }

    private sealed record Ask(DefinitionId Id, Condition When) : IDefinition;

    private string _asks = "[]";
    private string _amount = "rich ? 5 : 3";
    private DefinitionCatalog<Ask> _askCatalog = null!;
    private FactNames _names = null!;
    private float _spawnWithin = 5;
    private int _mostItems = 9;
    private bool _hasClocks = true;
    private EntityDefinitions _entities = null!;
    private Mechanisms _mechanisms = null!;
    private Usables _usables = null!;
    private Levels _levels = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;

    private string[] Load(string content) => [.. Build(content).Select(static problem => $"{problem.Line} {problem.JsonPath} {problem.Message}")];

    private IReadOnlyList<ContentProblem> Build(string content)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/a.json"] = """[{ "id": "mood", "type": "choice", "values": ["calm", "angry"], "of": "actor" }, { "id": "rich", "type": "flag" }]""",
            ["entities/a.json"] = content,
            ["equipment/a.json"] = """[{ "id": "human", "slots": { "main_hand": "hand", "off_hand": "hand" } }]""",
            ["asks/a.json"] = _asks,
            ["levels/valley.json"] = """[{ "id": "bridge", "volume": { "shape": { "kind": "sphere", "size": [6, 6, 6], "facing": 0 } }, "at": [20, 0, 0] }]""",
            ["loot/a.json"] = $$"""[{ "id": "pocket", "pools": [{ "entries": [{ "item": "coin", "amount": { "least": "{{_amount}}" } }] }] }]""",
        });
        _names = setup.Facts;
        _names.AddRole("target");
        _names.Add(new(new("rank"), FactType.Number, of: FactOwner.Actor) { KeptBy = "the guild" });
        _askCatalog = setup.Content.AddDefinitions<Ask>("asks");
        _names.AddFunction(GameFunction.Of<Thing>("price_of", FormulaType.Number, static (_, thing) => thing.Price));
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddGroups(new GroupOptions());
        MostItems room = new(_mostItems);
        rules.AddItems(new ItemOptions { RoomOf = (_, _) => room });
        rules.AddVolumes(new VolumeOptions());
        rules.AddProjectiles(new ProjectileOptions());
        BodyMovement movement = rules.AddMovement(new MovementOptions
        {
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
            AgentTypes = [],
        });
        rules.AddRule("trait", 1, new TraitRule());
        rules.AddRule("orders", 1, new OrdersRule(setup.Commands, _names));
        _mechanisms = setup.AddMechanisms();
        if (_hasClocks)
        {
            setup.AddClocks();
        }
        setup.Reasons = new HashSet<DefinitionId> { new("needs_money") };
        _usables = setup.AddUsables(new UsableOptions
        {
            Mechanisms = _mechanisms,
            Movement = movement,
            Orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }),
        });
        _entities = setup.AddEntities<Thing>(new EntityOptions
        {
            SpawnWithin = _spawnWithin,
        });
        setup.AddEquipment(_entities);
        _levels = setup.AddLevels(_entities);
        return setup.TryBuild(out _schema!, out IReadOnlyList<ContentProblem> problems) ? [] : problems;
    }

    private void Start(string content = Content)
    {
        string[] problems = Load(content);
        Assert.IsEmpty(problems, string.Join('\n', problems));
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
    }

    [TestMethod]
    [DataRow("statuses", """[{ "id": "x", "values": { "KEY": 1 } }]""", "$[0].values.")]
    [DataRow("entities", """[{ "id": "x", "isItem": true, "weapon": { "harm": [{ "least": 1 }], "numbers": { "KEY": 1 } } }]""", "$[0].weapon.numbers.")]
    [DataRow("modifiers", """[{ "id": "x", "slot": "prefix", "rolls": { "KEY": { "least": 1, "most": 2 } } }]""", "$[0].rolls.")]
    [DataRow("loot", """[{ "id": "x", "pools": [{ "entries": [{ "item": "ring", "level": 1, "rarity": { "KEY": 1 }, "modifiers": { "power": {} } }] }] }]""", "$[0].pools[0].entries[0].rarity")]
    public void AKeyThatCannotBeAnIdIsAProblemAtItsPlace(string folder, string content, string path)
    {
        foreach (string key in (string[])["", "a:b:c"])
        {
            GameSetup setup = new(new MemoryContentFiles
            {
                ["entities/ring.json"] = """[{ "id": "ring", "isItem": true }]""",
                ["attributes/all.json"] = """[{ "id": "strength", "is": "1 + 0 * value(power) + 0 * roll(power)" }]""",
                ["statuses/power.json"] = """[{ "id": "power", "values": { "power": 1 } }]""",
                ["modifiers/power.json"] = """[{ "id": "power", "slot": "prefix", "rolls": { "power": { "least": 1, "most": 2 } } }]""",
                [$"{folder}/all.json"] = content.Replace("KEY", key, StringComparison.Ordinal),
            });
            setup.Rules.AddItems(new ItemOptions());
            setup.AddEntities();
            setup.AddAttributes();
            setup.AddModifiers();
            setup.AddStatuses();

            Assert.IsFalse(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));
            Assert.StartsWith(path, Assert.ContainsSingle(problems, string.Join('\n', problems)).JsonPath);
        }
    }

    [TestMethod]
    public void DefinitionGivesItsPartsInOrderAndWhatItHolds()
    {
        Start();
        EntityId archer = _world.Create(_entities.Make(new DefinitionId("archer"), new NavigationPlace(new Vector3(3, 0, 0))) with { Name = new("robin") });
        _world.Step();

        WorldView view = _world.View;
        Assert.AreEqual("walks 2, aims 1", DescribeRules(archer));
        Assert.AreEqual(1, view.GetFact(_names["mood"], archer));
        Assert.AreEqual(3, view.GetPlace(archer).Position.X);
        Assert.IsTrue(view.TryFind(new("robin"), out _));
        Assert.IsTrue(_entities.TryGet(view, archer, out Thing? definition));
        Assert.AreEqual(7, definition.Price);
        List<EntityId> held = [];
        view.FindHeld(archer, held);
        Assert.HasCount(2, held);
        Assert.AreEqual(1UL, view.GetSlots(held.Single(item => _entities.TryGet(view, item, out Thing? one) && one.Price == 20)).Bits);
        Assert.AreEqual("1, 3", string.Join(", ", held.Select(view.GetCount)));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhatHasNoRoomFallsBesideTheHolder(bool isSpawned)
    {
        _mostItems = 1;
        Start();
        EntityId near = isSpawned ? Spawn("archer", 1) : _world.Create(_entities.Make(new DefinitionId("archer"), new NavigationPlace(new Vector3(20, 0, 0))));
        _world.Step();

        List<EntityId> found = [];
        _world.View.FindItemsNear(new Vector3(20, 0, 0), 2, found);
        EntityId coins = Assert.ContainsSingle(found, $"{near}");
        Assert.AreEqual(3, _world.View.GetCount(coins));
        Assert.IsTrue(_world.View.TryGetGround(coins, out NavigationPlace place));
        Assert.IsGreaterThan(0.4f, Vector3.Distance(new Vector3(20, 0, 0), place.Position));

        _world.ThrowsOnRuleError = false;
        _world.Create(_entities.Make(new DefinitionId("archer")));
        _world.Step();
        Assert.Contains("'coin'", Assert.ContainsSingle(_world.Errors).ToString());
    }

    [TestMethod]
    public void SetupReportsWhatTheRulesLackAndKnowsTheFolders()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/a.json"] = """
                [
                  { "id": "coin", "isItem": true },
                  { "id": "door", "volume": { "shape": { "kind": "box", "size": [2, 2, 0.5], "facing": 0 } } },
                  { "id": "target", "body": { "radius": 0.4, "height": 1.8 }, "holds": [{ "table": "pocket" }] }
                ]
                """,
            ["loot/a.json"] = """[{ "id": "pocket", "pools": [{ "entries": [{ "item": "coin" }] }] }]""",
        });
        setup.Rules.AddItems(new ItemOptions { RoomOf = (_, _) => new MostItems(9) });
        setup.AddEntities<Thing>();

        Assert.IsFalse(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));

        ContentProblem problem = Assert.ContainsSingle(problems, string.Join('\n', problems));
        Assert.AreEqual("3 $[1].volume", $"{problem.Line} {problem.JsonPath}");
        Assert.Contains("AddVolumes", problem.Message);
    }

    [TestMethod]
    public void LootTableReadsOnlyWhoeverHoldsIt()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/a.json"] = """[{ "id": "coin", "isItem": true }]""",
            ["loot/a.json"] = """[{ "id": "pocket", "pools": [{ "entries": [{ "item": "coin" }, { "item": "coin", "weight": "target.is_alive ? 1 : 2" }] }] }]""",
        });
        setup.Facts.AddRole("target");
        setup.Facts.AddName(new ActorName("is_alive", FormulaType.Flag, static (_, _) => 1));
        setup.Rules.AddItems(new ItemOptions { RoomOf = (_, _) => new MostItems(9) });
        setup.AddEntities<Thing>();

        Assert.IsFalse(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));

        Assert.AreEqual("$[0].pools[0].entries[1].weight", Assert.ContainsSingle(problems).JsonPath);
    }

    [TestMethod]
    public void VolumeStandsAtItsPlaceAndTurnsWithIt()
    {
        Start();
        EntityId door = _world.Create(_entities.Make(new DefinitionId("door"), new NavigationPlace(new Vector3(5, 0, 0)), MathF.PI / 2));
        _world.Step();

        Volume volume = _world.View.GetVolume(door);
        Assert.IsLessThan(1e-5f, Vector3.Distance(new Vector3(6, 1, 0), volume.Position));
        Assert.AreEqual(MathF.PI / 2, volume.Shape.Facing);
    }

    [TestMethod]
    public void ShotFliesAsItsDefinitionSaysAndCannotBePlaced()
    {
        Start();
        EntityDefinition arrow = _entities.Find(new("fire_arrow"))!;
        EntityId shot = _world.Create(_entities.MakeShot(arrow, new Vector3(0, 1, 0), new Vector3(20, 0, 0)));
        _world.Step();

        Projectile flight = _world.View.GetProjectile(shot);
        Assert.AreEqual((20, 9.81f, 0.05f), (arrow.Projectile!.Speed, flight.Gravity, flight.Mass));
        Assert.AreEqual(new ProjectileBounces(2) { Elasticity = 0.5f }, flight.Bounces);
        Assert.AreEqual(1.5f, flight.HitsAgainAfter);
        Assert.IsGreaterThan(0, flight.Position.X);
        Assert.IsTrue(_entities.TryGet(_world.View, shot, out Thing? _));
        Assert.ThrowsExactly<ArgumentException>(() => _entities.Make(arrow, new NavigationPlace()));
    }

    [TestMethod]
    public void SaveKeepsTheEntityAndReadsTheRestAnew()
    {
        Start();
        EntityId archer = _world.Create(_entities.Make(new DefinitionId("archer"), new NavigationPlace()));
        _world.Step();
        byte[] save = Save();

        Assert.IsEmpty(Load(Content.Replace("\"price\": 7", "\"price\": 9", StringComparison.Ordinal)
            .Replace("{ \"strength\": 2 }", "{ \"strength\": 5 }", StringComparison.Ordinal)));
        _world = World.Load(_schema, save);

        Assert.AreEqual("walks 2, aims 1", DescribeRules(archer));
        Assert.IsTrue(_entities.TryGet(_world.View, archer, out Thing? definition));
        Assert.AreEqual(9, definition.Price);
        List<EntityId> held = [];
        _world.View.FindHeld(archer, held);
        Assert.HasCount(2, held);
    }

    [TestMethod]
    public void ACountOfACommandCanBeAFormulaAndIsRounded()
    {
        Start();
        Spawn("archer", "\"1.2 + 1.4\"");

        List<EntityId> archers = [];
        _world.View.FindRules<Trait>(archers);
        Assert.HasCount(3, archers.Select(_world.View.GetParameters).OfType<Trait>().Where(static trait => trait.Name == "aims"));
    }

    [TestMethod]
    public void WhoeverHasNoRoomIsNotCreated()
    {
        _spawnWithin = 0.1f;
        Start();
        _world.ThrowsOnRuleError = false;
        Spawn("archer", 2);

        Assert.Contains("no room for 'archer'", Assert.ContainsSingle(_world.Errors).ToString());
        _world.Step();
        List<EntityId> archers = [];
        _world.View.FindRules<Trait>(archers);
        Assert.HasCount(1, archers.Select(_world.View.GetParameters).OfType<Trait>().Where(static trait => trait.Name == "aims"));
        Assert.AreEqual("", DescribeRules(_world.Entity));
    }

    [TestMethod]
    [DataRow("archer", 3)]
    [DataRow("coin", 7)]
    public void SeveralAreSpawnedBesideEachOther(string what, int count)
    {
        Start();
        EntityId bridge = Spawn(what, count);

        List<EntityId> found = [];
        Vector3 middle = _world.View.GetVolume(bridge).Position;
        if (what == "coin")
        {
            _world.View.FindItemsNear(middle, 5, found);
        }
        else
        {
            _world.View.FindNear(middle, 5, found);
        }
        Assert.HasCount(3, found);
        Vector3[] places = [.. found.Select(one => _world.View.TryGetGround(one, out NavigationPlace place) ? place.Position : _world.View.GetPlace(one).Position)];
        Assert.IsGreaterThan(0.35f, places.Min(one => places.Where(other => other != one).Min(other => Vector3.Distance(one, other))));
        Assert.AreEqual("", DescribeRules(_world.Entity));
    }

    [TestMethod]
    public void WhatIsWrongIsReportedWithItsPlace() =>
        WrongRecords.AssertEachIsAProblem("entities/a.json", records => Build($"[\n{records},{Content.TrimStart()[1..]}"),
        [
            new(""" "body": { "radius": 1, "height": 1 }, "isItem": true """, "'body' and 'isItem'", ".isItem"),
            new(""" "death": { "kind": "remove" } """, "has a body", ".death"),
            new(""" "body": { "radius": 1, "height": 1 }, "death": { "removeAfterSeconds": 2 } """, "removed", ".death.removeAfterSeconds"),
            new(""" "body": { "radius": 1, "height": 1 }, "death": { "kind": "remove", "removeAfterSeconds": 2, "removeSpreadSeconds": 3 } """, "removeAfterSeconds", ".death.removeSpreadSeconds"),
            new(""" "body": { "radius": 1, "height": 1 }, "death": { "settleSeconds": 1e18 } """, "86400"),
            new(""" "facts": { "mood": "sad" } """, "sad", ".facts.mood"),
            new(""" "facts": { "rich": true } """, "'rich'", ".facts.rich"),
            new(""" "facts": { "rank": 1 } """, "set only by the guild", ".facts.rank"),
            new(""" "holds": [{ "item": "archer" }] """, "no item", ".holds[0].item"),
            new(""" "equipment": "human", "holds": [{ "item": "bow", "slots": ["main_hand"] }, { "item": "bow", "slots": ["main_hand"] }] """, "Another item", ".holds[1].slots"),
            new(""" "holds": [{ "item": "bow", "worn": true }] """, "names no equipment", ".holds[0].worn"),
            new(""" "id": "new", "isItem": true, "holds": [{ "item": "bow" }, { "item": "new" }] """, "hold itself", ".holds[1].item"),
            new(""" "isGroup": true, "holds": [{ "item": "bow" }] """, "holds no items", ".holds"),
            new(""" "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "equipment": "human" """, "wear nothing", ".equipment"),
            new(""" "body": { "radius": 0, "height": 1.8 } """, "a radius above 0", ".body.radius"),
            new(""" "hitbox": { "radius": 1, "height": 1 } """, "a 'body'", ".hitbox"),
            new(""" "attachmentPoints": { "tip": { "up": 1 } } """, "a 'body'", ".attachmentPoints"),
            new(""" "isItem": true, "attachmentPoints": { "tip": { "up": 1 } }, "attachmentPoint": "top" """, "'top' is none", ".attachmentPoint"),
            new(""" "body": { "radius": 1, "height": 2 }, "hitbox": { "radius": 1, "height": 0.9 } """, "aims at the middle", ".hitbox.height"),
            new(""" "body": { "radius": 1, "height": 2 }, "hitbox": { "radius": 1, "height": 0, "offset": { "up": 3 } } """, "height above 0", ".hitbox.height"),
            new(""" "body": { "radius": 1, "height": 2 }, "hitbox": { "size": [1, 0, 2] } """, "Each side", ".hitbox.size"),
            new(""" "body": { "radius": 1, "height": 2 }, "hitbox": { "radius": 1, "size": [1, 1, 2] } """, "not both", ".hitbox.size"),
            new(""" "body": { "radius": 1, "height": 2 }, "boundingRadius": 0 """, "above 0", ".boundingRadius"),
            new(""" "projectile": { "speed": 9, "seconds": 6, "hitsAgainAfter": 1 } """, "needs 'passesThrough'", ".projectile.hitsAgainAfter"),
            new(""" "rules": { "x": { "rule": "ore:member", "group": 3 } } """, "set in play", ".rules.x.group"),
            new(""" "rules": { "x": { "rule": "things:usable", "reach": 0 } } """, "'reach'", ".rules.x"),
            new(""" "rules": { "x": { "rule": "things:usable", "needs": [{ "if": "rich", "reason": "needs_monye" }] } } """, "'needs_monye'", ".rules.x.needs[0]"),
            new(""" "isItem": true, "needs": [{ "if": "rich", "reason": "needs_monye" }] """, "'needs_monye'", ".needs[0]"),
            new(""" "rules": { "x": { "rule": "things:blocks", "in": [] } } """, "no position", ".rules.x"),
            new(""" "rules": { "x": { "rule": "things:cooldown", "what": "x", "seconds": 0 } } """, "more than 0 seconds", ".rules.x"),
        ]);

    [TestMethod]
    public void CooldownOfAUsableWithoutClocksIsAProblem()
    {
        _hasClocks = false;

        string problem = Assert.ContainsSingle(Load(Content.TrimEnd()[..^1] + """, { "id": "new", "rules": { "x": { "rule": "things:usable", "cooldown": 5 } } }]"""));

        Assert.Contains("AddClocks", problem);
    }

    [TestMethod]
    public void AmountThatCannotBeDrawnIsAProblem()
    {
        _amount = "1000001";

        string problem = Assert.ContainsSingle(Load(Content));

        Assert.Contains("$[0].pools[0].entries[0].amount.least", problem);
        Assert.Contains("not a number up to", problem);
    }

    [TestMethod]
    public void ConditionsAskForMarksOfSomebodyAndOfWhatTheyWear()
    {
        _asks = """[{ "id": "own", "when": "wears(long) and not has_mark(beast)" }, { "id": "target", "when": "target.has_mark(beast) and not target.wears(long)" }]""";
        Start("""
            [{ "id": "wolf", "marks": ["beast"], "body": { "radius": 0.4, "height": 1.8 } }, { "id": "warg", "inherits": "wolf" },
             { "id": "bow", "marks": ["long"], "isItem": true, "takes": { "hand": 1 } }, { "id": "coin", "isItem": true },
             { "id": "archer", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "bow", "worn": true }] }]
            """);
        EntityId warg = _world.Create(_entities.Make(new DefinitionId("warg"), new NavigationPlace(Vector3.Zero)));
        EntityId archer = _world.Create(_entities.Make(new DefinitionId("archer"), new NavigationPlace(new Vector3(3, 0, 0))));
        _world.Step();
        FactScope scope = new(_names, _world.View, (FactNames.Owner, archer), ("target", warg));
        Assert.IsTrue(_askCatalog[new("own")].When.Holds(scope));
        Assert.IsTrue(_askCatalog[new("target")].When.Holds(scope));
        Assert.Contains(FactNames.Owner, _names.RolesIn(_askCatalog[new("own")].When));

        List<EntityId> held = [];
        _world.View.FindHeld(archer, held);
        _world.MoveItems(new MoveItems([new ItemMove(held[0], archer, archer)]));
        _world.Step();
        Assert.IsFalse(_askCatalog[new("own")].When.Holds(scope));

        _asks = """[{ "id": "own", "when": "wears(longg)" }]""";
        Assert.Contains("'longg'", Assert.ContainsSingle(Load(Content)));
    }

    [TestMethod]
    public void AThingAsksWhetherItsUserHoldsAnItemAlsoInABag()
    {
        const string Door = """
            { "id": "door", "body": { "radius": 0.4, "height": 1.8 }, "rules": {
                "usable": { "rule": "things:usable", "needs": [{ "if": "user.holds(key) and user.holds(metal) and not user.wears(key)", "reason": "needs_money" }] } } },
             { "id": "key", "marks": ["metal"], "isItem": true }, { "id": "coin", "isItem": true }, { "id": "bag", "isItem": true, "holds": [{ "item": "key" }] },
             { "id": "guest", "body": { "radius": 0.4, "height": 1.8 }, "holds": [{ "item": "coin" }] },
             { "id": "host", "body": { "radius": 0.4, "height": 1.8 }, "holds": [{ "item": "bag" }] }
            """;
        Start($"[{Door}]");
        EntityId door = _world.Create(_entities.Make(new DefinitionId("door"), new NavigationPlace(Vector3.Zero)));
        EntityId guest = _world.Create(_entities.Make(new DefinitionId("guest"), new NavigationPlace(Vector3.UnitX)));
        EntityId host = _world.Create(_entities.Make(new DefinitionId("host"), new NavigationPlace(-Vector3.UnitX)));
        for (int step = 0; step < 4; step++)
        {
            _world.Step();
        }

        Assert.AreEqual(new DefinitionId("needs_money"), _world.Check(_usables.Use, new UseThing(guest, door, null))?.Kind);
        Assert.IsNull(_world.Check(_usables.Use, new UseThing(host, door, null)));

        Assert.Contains("there is only the 'user'", Assert.ContainsSingle(Load($"[{Door.Replace("not user.wears(key)", "target.holds(key)", StringComparison.Ordinal)}]")));
        Assert.Contains("No item is 'kay'", Assert.ContainsSingle(Load($"[{Door.Replace("user.holds(key)", "user.holds(kay)", StringComparison.Ordinal)}]")));
    }

    [TestMethod]
    public void ThingsThatSomebodyUsesAreMadeOfContent()
    {
        Start("""
            [
              {
                "id": "vault_door",
                "volume": { "shape": { "kind": "box", "size": [1.2, 2.2, 0.3], "facing": 0 }, "offset": [0, 1.1, 0] },
                "rules": {
                  "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 0.8 },
                  "usable": { "rule": "things:usable", "reach": 1, "needs": [{ "if": "rich or price_of(coin) > 5", "reason": "needs_money" }] },
                  "blocks": { "rule": "things:blocks", "in": ["closed"], "ground": false, "sight": false }
                }
              },
              {
                "id": "button",
                "body": { "radius": 0.2, "height": 1 },
                "rules": {
                  "mechanism": { "rule": "things:mechanism", "positions": ["up", "down"], "seconds": 0.2, "returnsAfter": 2 },
                  "usable": { "rule": "things:usable", "stands": [[0, 0, 0.8]], "cooldown": 5 }
                }
              },
              {
                "id": "chest",
                "body": { "radius": 0.5, "height": 0.8 },
                "rules": {
                  "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 1 },
                  "usable": { "rule": "things:usable", "reach": 0.8, "staysWithUser": true }
                },
                "holds": [{ "table": "pocket" }]
              },
              {
                "id": "bursting_chest",
                "inherits": "chest",
                "rules": { "usable": { "staysWithUser": false, "times": 1 }, "spills": { "rule": "things:spills", "in": "open" } }
              },
              {
                "id": "spikes",
                "volume": { "shape": { "kind": "box", "size": [2, 1, 2], "facing": 0 } },
                "rules": {
                  "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"], "seconds": 0.2 },
                  "cycle": { "rule": "things:cycle", "every": [3, 1] }
                }
              },
              { "id": "slow_spikes", "inherits": "spikes", "rules": { "cycle": { "every": 9 } } },
              { "id": "coin", "isItem": true, "stack": 3 }
            ]
            """);
        EntityId user = Make("button", 0);
        EntityId[] things = [Make("vault_door", 10), Make("button", 20), Make("bursting_chest", 30), Make("spikes", 40), Make("slow_spikes", 50)];
        _world.Step();
        Assert.AreEqual("needs_money", _world.Check(_usables.Use, new UseThing(user, things[0], "open"))?.Kind.Value);
        // The definition in a need is found after a load too.
        _world = World.Load(_schema, Save());
        _world.ThrowsOnRuleError = true;
        Assert.AreEqual("needs_money", _world.Check(_usables.Use, new UseThing(user, things[0], "open"))?.Kind.Value);
        foreach (EntityId thing in things[1..3])
        {
            _world.Request(_usables.Use, new UseThing(user, thing, _usables.GetNextPosition(_world.View, thing)));
        }
        for (int step = 0; step < 35; step++)
        {
            _world.Step();
        }

        Assert.AreEqual("closed, up, open, up, down", string.Join(", ", things.Select(thing =>
            _mechanisms.TryGet(_world.View, thing, out MechanismStatus status) ? status.Position : "none")));
        Assert.AreEqual("things:cooldown", _world.Check(_usables.Use, new UseThing(user, things[1], "down"))?.Kind.Value);
        List<EntityId> found = [];
        _world.View.FindItemsNear(new Vector3(30, 0, 0), 2, found);
        Assert.AreEqual(3, _world.View.GetCount(Assert.ContainsSingle(found)));

        EntityId Make(string id, float x) => _world.Create(_entities.Make(new DefinitionId(id), new NavigationPlace(new Vector3(x, 0, 0))));
    }

    private EntityId Spawn(string what, int count) => Spawn(what, $"{count}");

    private EntityId Spawn(string what, string count)
    {
        _levels.Create(_world, "valley");
        _world.Step();
        Assert.IsTrue(_world.View.TryFind(new("bridge"), out EntityId bridge));
        _world.Step();
        _world.Attach(_world.Entity, new Orders("spawn", JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
            $$"""{ "what": "{{what}}", "count": {{count}}, "at": "bridge" }""")!));
        _world.Step();
        return bridge;
    }

    private string DescribeRules(EntityId owner)
    {
        List<EntityId> rules = [];
        _world.View.FindRules(owner, rules);
        return string.Join(", ", rules.Select(rule => _world.View.GetParameters(rule)).Select(static rule => rule is Trait trait ? $"{trait.Name} {trait.Strength}" : rule.GetType().Name)
            .Where(static name => name != nameof(Orders)));
    }

    private byte[] Save()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        return snapshot.ToJson();
    }
}
