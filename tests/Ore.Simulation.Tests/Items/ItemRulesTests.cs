// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using CsCheck;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Tests.Items;

/// <summary>Which rules of an item count: those of its modifiers, those under a condition, and those that act while nobody wears it.</summary>
[TestClass]
public sealed class ItemRulesTests
{
    private const string Entities = """
        [{ "id": "hero", "amounts": ["life"], "learns": true, "equipment": "human", "body": { "radius": 0.4, "height": 1.8 },
           "rules": { "calm": { "rule": "attributes:change", "of": "max_life", "add": 11, "while": "strength < 20" }, "old": { "rule": "attributes:change", "of": "armour", "add": 100, "while": "days >= 2" } } },
         { "id": "bag", "isItem": true },
         { "id": "piece", "isItem": true, "itemSet": "wolf" },
         { "id": "bracer", "inherits": "piece", "takes": { "arm": 1 }, "rules": { "own": { "rule": "attributes:change", "of": "strength", "add": 1 } } },
         { "id": "coat", "inherits": "piece", "takes": { "chest": 1 }, "needs": [{ "if": "strength >= 14", "reason": "weak" }],
           "rules": { "own": { "rule": "attributes:change", "of": "max_life", "add": 500 }, "late": { "rule": "attributes:change", "of": "armour", "add": 1000, "while": "days >= 1" } } },
         { "id": "axe", "inherits": "piece", "takes": { "hand": 1 }, "equipment": "socketed", "rules": { "own": { "rule": "attributes:change", "of": "armour", "add": 3 } } },
         { "id": "bow", "isItem": true, "takes": { "hand": 1 }, "equipment": "socketed", "needs": [{ "if": "days < 3", "reason": "late" }],
           "rules": { "own": { "rule": "attributes:change", "of": "armour", "add": 1, "while": "owner.fame >= 1" } } },
         { "id": "gem", "isItem": true, "takes": { "gem": 1 }, "needs": [{ "if": "owner.fame < 3", "reason": "famous" }],
           "rules": { "own": { "rule": "attributes:change", "of": "strength", "add": 2, "while": "days < 2" } } },
         { "id": "charm", "isItem": true, "takes": { "finger": 1 }, "needs": [{ "if": "strength >= 15", "reason": "weak" }] },
         { "id": "ring", "isItem": true, "takes": { "finger": 1 }, "rules": { "own": { "rule": "attributes:change", "of": "vigour", "add": 1 } } },
         { "id": "torch", "inherits": "piece", "takes": { "hand": 1 }, "rules": { "flame": { "rule": "things:cue", "what": "torch", "within": 30, "while": "days < 1" } } }]
        """;

    private const string Modifiers = """
        [{ "id": "sturdy", "slot": "prefix", "gives": { "armour": { "rule": "attributes:change", "of": "armour", "add": 20 } } },
         { "id": "humming", "slot": "suffix", "gives": { "hum": { "rule": "test:hum" } } },
         { "id": "mighty", "slot": "prefix", "gives": { "strength": { "rule": "attributes:change", "of": "strength", "add": 5 } } },
         { "id": "wary", "slot": "prefix", "gives": { "armour": { "rule": "attributes:change", "of": "armour", "add": 40, "while": "strength >= 15" }, "hum": { "rule": "test:hum" } } },
         { "id": "learned", "slot": "suffix", "gives": { "vigour": { "rule": "attributes:change", "of": "vigour", "add": 1, "while": "owner.fame >= 2" } } }]
        """;

    private const string Sets = """
        [{ "id": "wolf", "steps": [
            { "pieces": 2, "gives": { "armour": { "rule": "attributes:change", "of": "armour", "add": 10 }, "strength": { "rule": "attributes:change", "of": "strength", "add": 5 } } },
            { "pieces": { "least": 2 }, "gives": { "life": { "rule": "attributes:change", "of": "max_life", "add": 20 }, "hum": { "rule": "test:hum" },
              "strong": { "rule": "attributes:change", "of": "max_life", "add": 100, "while": "strength >= 15" } } }] }]
        """;

    private static readonly string[] ModifierNames = ["sturdy", "humming", "mighty", "wary", "learned"];
    private static readonly string[] ItemNames = ["bag", "bracer", "coat", "axe", "bow", "gem", "charm", "ring", "torch"];

    private sealed record Hum : RuleParameters;

    private sealed class HumRule : Rule<Hum>, IReactTo<Attached>
    {
        public void React(RuleContext rule, in Attached happened)
        {
        }
    }

    private sealed record Compares : RuleParameters;

    // Somebody who looks at what they get and thinks about wearing it.
    private sealed class ComparesRule(ItemRulesTests test) : Rule<Compares>, IReactTo<ItemsChanged>
    {
        private readonly ItemRulesTests _test = test;

        public void React(RuleContext rule, in ItemsChanged happened)
        {
            List<EntityId> held = [];
            rule.World.FindHeld(rule.Owner, held);
            foreach (EntityId item in held)
            {
                List<ItemMove> moves = [];
                if (rule.World.GetSlots(item).IsEmpty && _test._equipment.Plan(rule.World, rule.Owner, item, moves) is null)
                {
                    EntityId who = rule.Owner;
                    _test._thoughts.Add(rule.World.AsIf(new AsIf { Moves = moves }, world => _test.Get(world, who, "armour")));
                }
            }
        }
    }

    private readonly List<double> _thoughts = [];
    private EntityDefinitions _entities = null!;
    private Equipment _equipment = null!;
    private GameAttributes _attributes = null!;
    private Life _life = null!;
    private ItemModifiers _modifiers = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private FactDefinition _days = null!;
    private FactDefinition _fame = null!;

    [TestInitialize]
    public void Load()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """
                [{ "id": "max_life", "is": 100 }, { "id": "strength", "is": 9 }, { "id": "armour", "is": 0 },
                 { "id": "vigour", "is": 0, "gives": [{ "rule": "attributes:change", "of": "strength", "add": "3 * vigour" }, { "rule": "attributes:change", "of": "max_life", "add": 7, "while": "days >= 1" }] }]
                """,
            ["equipment/all.json"] = """
                [{ "id": "human", "slots": { "main_hand": "hand", "other_hand": "hand", "left_arm": "arm", "right_arm": "arm", "on_chest": "chest", "ring_finger": "finger" }, "sets": [["main_hand"], ["other_hand"]] },
                 { "id": "socketed", "slots": { "socket": "gem" } }]
                """,
            ["entities/all.json"] = Entities,
            ["item_sets/all.json"] = Sets,
            ["modifiers/all.json"] = Modifiers,
        });
        _days = setup.Facts.Add(new FactDefinition(new("days"), FactType.Number));
        _fame = setup.Facts.Add(new FactDefinition(new("fame"), FactType.Number, of: FactOwner.Actor));
        _attributes = setup.AddAttributes();
        _life = setup.Rules.AddLife(_attributes.AsValue<FullLife>("max_life", static question => question.Of));
        setup.Rules.AddItems(new ItemOptions());
        setup.Rules.AddRule("test:hum", 1, new HumRule());
        setup.Rules.AddRule("test:compares", 1, new ComparesRule(this));
        setup.AddPlacedCues();
        _entities = setup.AddEntities();
        _equipment = setup.AddEquipment(_entities);
        _modifiers = setup.AddModifiers();
        setup.AddItemSets();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true, ChecksKeptValues = true };
    }

    private double Get(WorldView world, EntityId who, string attribute) => _attributes.Get(world, who, _attributes[new(attribute)]);

    private static MadeItem Made(params string[] modifiers) =>
        new(1, Rarity: null, [.. modifiers.Select(static name => new PickedModifier(new(name), new Dictionary<string, float>()))]);

    private EntityId CreateHero()
    {
        EntityId hero = _world.Create(_entities.Make(new DefinitionId("hero"), new NavigationPlace(default)));
        _world.Step();
        return hero;
    }

    private NewEntity MakeItem(string what, params string[] modifiers) =>
        modifiers.Length == 0 ? _entities.Make(new DefinitionId(what)) : _modifiers.Make(_entities, _entities.Find(new(what))!, Made(modifiers));

    private World Loaded(World world)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        World loaded = World.Load(_schema, json.ToArray());
        (loaded.ThrowsOnRuleError, loaded.ChecksKeptValues) = (true, true);
        return loaded;
    }

    private static string RuleOf(World world, EntityId owner, string name)
    {
        List<EntityId> rules = [];
        world.View.FindRules(owner, rules);
        return string.Join(", ", rules.Where(rule => world.View.GetParameters(rule).GetType().Name == name).Select(rule => $"awake {world.View.IsAwake(rule)} idle {world.View.IsIdle(rule)}"));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "It was made with it")]
    [DataRow(true, DisplayName = "It gets it now")]
    public void WhoeverHearsOfANewItemCanThinkOfWearingItWithItsModifiers(bool changes)
    {
        EntityId hero = CreateHero();
        EntityId plain = changes ? _world.Create(MakeItem("ring") with { Item = new NewItem(hero) }) : default;
        _world.Step();
        _world.Attach(hero, new Compares());
        _world.Step();

        EntityId item = plain;
        if (changes)
        {
            Assert.IsTrue(_world.TryRequest(_modifiers.Change, new ChangeMadeItem(plain, Made("sturdy")), out _, out Refusal? refusal), refusal?.Reason);
        }
        else
        {
            item = _world.Create(MakeItem("ring", "sturdy") with { Item = new NewItem(hero) });
        }
        _world.Step();

        double later = _world.View.AsIf(new AsIf { Moves = Plan(_world.View, hero, item)! }, world => Get(world, hero, "armour"));
        Assert.AreEqual(20, later);
        Assert.AreSequenceEqual([20d], _thoughts);
    }

    private List<ItemMove>? Plan(WorldView world, EntityId wearer, EntityId item)
    {
        List<ItemMove> moves = [];
        return _equipment.Plan(world, wearer, item, moves) is null ? moves : null;
    }

    [TestMethod]
    public void ACueOfAnItemOnTheGroundGoesByItsCondition()
    {
        EntityId torch = _world.Create(MakeItem("torch") with { Item = new NewItem(new NavigationPlace(Vector3.Zero)) });
        _world.Step();
        Assert.AreEqual("awake True idle False", RuleOf(_world, torch, "PlacedCue"));
    }

    [TestMethod]
    public void ACueOfAnItemThatWasTakenOffGoesByItsCondition()
    {
        EntityId hero = CreateHero();
        EntityId torch = _world.Create(MakeItem("torch") with { Item = new NewItem(hero, _equipment.SlotsOf("main_hand")) });
        _world.Step();
        Assert.AreEqual("awake True idle False", RuleOf(_world, torch, "PlacedCue"));
        _world.MoveItems(new MoveItems([new ItemMove(torch, hero, default) { Place = new NavigationPlace(Vector3.Zero) }]));
        _world.Step();
        _world.SetFact(new(_days, 1));
        _world.Step();
        Assert.AreEqual("awake False idle True", RuleOf(_world, torch, "PlacedCue"));
    }

    [TestMethod]
    [TestCategory("Slow")]
    public void WhatCountsIsWhatCountsInAWorldThatIsLoaded()
    {
        int changes = 0;
        Gen.UInt.Array[900].Sample(
            numbers =>
            {
                Load();
                Interlocked.Add(ref changes, Play(new Draws(numbers)));
            },
            iter: 20, threads: 1, print: static _ => "draws");

        Assert.IsGreaterThan(200, Volatile.Read(ref changes));
    }

    private int Play(Draws random)
    {
        List<EntityId> heroes = [CreateHero(), CreateHero()];
        List<EntityId> items = [];
        Dictionary<EntityId, EntityId> boosts = [];
        List<string> log = [];
        for (int index = 0; index < 8; index++)
        {
            items.Add(_world.Create(MakeItem(ItemNames[random.Next(ItemNames.Length)], SomeModifiers()) with { Item = new NewItem(new NavigationPlace(Vector3.Zero)) }));
        }
        _world.Step();
        int changes = 0;
        string before = "";
        for (int step = 0; step < 30; step++)
        {
            for (int act = random.Next(3); act >= 0; act--)
            {
                Act();
            }
            _world.Step();
            for (int index = items.Count - 1; index >= 0; index--)
            {
                if (!_world.Exists(items[index]))
                {
                    items.RemoveAt(index);
                }
            }
            CheckByContent(step);
            World loaded = Loaded(_world);
            string stored = Describe(_world);
            loaded.Land();
            Assert.AreEqual(stored, Describe(loaded), $"After step {step}: {string.Join("; ", log)}");
            changes += stored == before ? 0 : 1;
            before = stored;
            if (random.Next(5) == 4)
            {
                _world = loaded;
            }
        }
        return changes;

        string[] SomeModifiers() => [.. ModifierNames.Where(_ => random.Next(4) == 0)];

        void Act()
        {
            EntityId who = heroes[random.Next(2)];
            EntityId item = items.Count > 0 ? items[random.Next(items.Count)] : default;
            // One that was made in this step is not there before it lands.
            item = _world.View.IsItem(item) ? item : default;
            int what = random.Next(20);
            log.Add($"{what} {who} {item}");
            switch (what)
            {
                case <= 6 when item != default:
                    EntityId holder = HolderOf(item);
                    if (holder == who && !_world.View.GetSlots(item).IsEmpty)
                    {
                        Move([new ItemMove(item, who, random.Next(2) == 0 ? who : default)]);
                    }
                    else if (Plan(_world.View, who, item) is not null)
                    {
                        // What was asked for before would land with it.
                        _world.Land();
                        if (!_world.View.IsItem(item) || Plan(_world.View, who, item) is not { } moves)
                        {
                            break;
                        }
                        string thought = "";
                        bool canThink = !_world.View.IsAway(who) && !_life.IsDead(_world.View, who);
                        thought = canThink ? _world.View.AsIf(new AsIf { Moves = moves }, world => Numbers(world, who)) : "";
                        Move(moves);
                        if (random.Next(2) == 0)
                        {
                            break;
                        }
                        _world.Land();
                        if (canThink && HolderOf(item) == who && !_world.View.GetSlots(item).IsEmpty)
                        {
                            Assert.AreEqual(thought, Numbers(_world.View, who), $"Thought of {item}: {string.Join("; ", log)}");
                        }
                    }
                    break;
                case 7 or 8:
                    EntityId weapon = items.Find(one => _world.View.IsItem(one) && Named(one) is "axe" or "bow");
                    EntityId gem = items.Find(one => _world.View.IsItem(one) && Named(one) == "gem");
                    if (weapon != default && gem != default)
                    {
                        if (HolderOf(gem) == weapon)
                        {
                            Move([new ItemMove(gem, weapon, who)]);
                        }
                        else if (Plan(_world.View, weapon, gem) is { } sockets)
                        {
                            Move(sockets);
                        }
                    }
                    break;
                case 9 when item != default:
                    EntityId bag = items.Find(one => _world.View.IsItem(one) && Named(one) == "bag" && one != item);
                    if (bag != default)
                    {
                        Move([new ItemMove(item, HolderOf(item), bag)]);
                    }
                    break;
                case 10 or 11 when item != default:
                    MadeItem made = Made(SomeModifiers());
                    _world.TryRequest(_modifiers.Change, new ChangeMadeItem(item, made), out _, out _);
                    break;
                case 12:
                    if (_life.IsDead(_world.View, who))
                    {
                        _world.Request(_life.Revive, new Revive(who, 50));
                    }
                    else
                    {
                        _world.Request(_life.Kill, new Kill(who));
                    }
                    break;
                case 13:
                    if (_world.View.IsAway(who))
                    {
                        _world.Return(who);
                    }
                    else
                    {
                        _world.Leave(who);
                    }
                    break;
                case 14:
                    _world.ChooseSet(new ChooseSet(who, 1 - _world.View.GetChosenSet(who)));
                    break;
                case 15:
                    _world.SetFact(new(_days, random.Next(4)));
                    break;
                case 16:
                    _world.SetFact(new(_fame, random.Next(4), who));
                    break;
                case 17:
                    if (boosts.Remove(who, out EntityId boost) && _world.Exists(boost))
                    {
                        _world.End(boost);
                    }
                    else
                    {
                        boosts[who] = _world.Attach(who, new AttributeChange(new DefinitionReference<AttributeDefinition>(_attributes[new(random.Next(2) == 0 ? "strength" : "vigour")])) { Add = Formula.FromNumber(random.Next(1, 6)) });
                    }
                    break;
                case 18:
                    items.Add(_world.Create(MakeItem(ItemNames[random.Next(ItemNames.Length)], SomeModifiers()) with { Item = new NewItem(who) }));
                    break;
                case 19 when !_world.View.IsAway(who):
                    ThingRecord record = _entities.TakeRecord(_world.View, who);
                    _world.Remove(who);
                    _world.Step();
                    EntityId again = _world.Create(_entities.Make(record, new NavigationPlace(default)));
                    _world.Step();
                    heroes[heroes.IndexOf(who)] = again;
                    boosts.Remove(who);
                    items.RemoveAll(one => !_world.Exists(one));
                    List<EntityId> held = [];
                    _world.View.FindHeld(again, held);
                    items.AddRange(held.Where(one => !items.Contains(one)));
                    break;
            }
        }

        void Move(List<ItemMove> moves) => _world.MoveItems(new MoveItems(moves));

        string Named(EntityId item) => _entities.TryGet(_world.View, item, out EntityDefinition? definition) ? definition.Id.Value : "";

        // What the content says, without asking the judge.
        void CheckByContent(int step)
        {
            foreach (EntityId item in items)
            {
                List<EntityId> rules = [];
                _world.View.FindRules(item, rules);
                bool isWorn = _world.View.TryGetWearer(item, out EntityId wearer) && !_world.View.IsAway(wearer) && !_life.IsDead(_world.View, wearer);
                foreach (EntityId rule in rules)
                {
                    RuleParameters parameters = _world.View.GetParameters(rule);
                    bool isGiven = _world.Store.TryGet(rule, _schema.GivenBy, out DefinitionId giver) && ModifierNames.Contains(giver.Value);
                    string where = $"{parameters} of {Named(item)} {item} in step {step}: {string.Join("; ", log)}";
                    if (parameters.While is null && isGiven)
                    {
                        Assert.IsFalse(_world.View.IsIdle(rule), where);
                    }
                    if (parameters.While is null && isGiven && isWorn)
                    {
                        Assert.AreEqual(!IsIdleWithHolders(item), _world.View.IsAwake(rule), where);
                    }
                    if (parameters is PlacedCue && (isWorn || wearer == default))
                    {
                        Assert.AreEqual(_world.View.GetFact(_days) >= 1, _world.View.IsIdle(rule), where);
                    }
                    if (isWorn && giver.Value == "learned")
                    {
                        Assert.AreEqual(_world.View.GetFact(_fame, wearer) < 2, _world.View.IsIdle(rule), where);
                    }
                    if (isWorn && giver.Value == "wary" && parameters.While is not null)
                    {
                        Assert.AreEqual(Get(_world.View, wearer, "strength") < 15, _world.View.IsIdle(rule), where);
                    }
                }
            }
        }

        bool IsIdleWithHolders(EntityId item)
        {
            for (EntityId at = item; _world.View.IsItem(at); at = HolderOf(at))
            {
                if (_world.Store.Has(at, _schema.Idle))
                {
                    return true;
                }
            }
            return false;
        }

        EntityId HolderOf(EntityId item) => _world.View.TryGetHolder(item, out EntityId holder) ? holder : default;

        string Numbers(WorldView world, EntityId who) => string.Join(" ", _attributes.All.Select(one => $"{one.Id} {_attributes.Get(world, who, one)}"));

        string Describe(World world)
        {
            List<string> all = [];
            foreach (EntityId hero in heroes)
            {
                all.Add($"{hero} {Numbers(world.View, hero)} life {world.View.Get(hero, _life.State)} of {world.View.GetMaximum(hero, _life)}");
            }
            foreach (EntityId owner in heroes.Concat(items))
            {
                bool isWorn = !world.View.IsItem(owner) || world.View.TryGetWearer(owner, out _);
                List<EntityId> rules = [];
                world.View.FindRules(owner, rules);
                all.Add($"{owner}: {string.Join(", ", rules.Select(rule => $"{rule} {world.View.IsAwake(rule)}{(isWorn ? $" {world.View.IsIdle(rule)}" : "")}"))}");
            }
            return string.Join("\n", all);
        }
    }
}
