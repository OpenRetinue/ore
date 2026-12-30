// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using CsCheck;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Growth;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Growth;

/// <summary>Items whose need fails, and rules that a skill gives.</summary>
[TestClass]
public sealed class PartsTests
{
    private const string Attributes = """
        [
          { "id": "points", "is": 5 },
          { "id": "strength", "is": 27, "buy": { "costs": { "points": 1 } } },
          { "id": "wits", "is": 20 },
          { "id": "max_life", "is": 100 },
          { "id": "vigour", "is": 0, "buy": { "costs": { "points": 1 } }, "gives": [{ "rule": "attributes:change", "of": "max_life", "add": "10 * vigour" }] },
          { "id": "focus", "is": 0, "gives": [{ "rule": "attributes:change", "of": "wits", "add": 5 }] }
        ]
        """;

    private const string Entities = """
        [
          { "id": "hero", "learns": true, "body": { "radius": 0.4, "height": 1.8 } },
          { "id": "troll", "attributes": { "vigour": 2 }, "body": { "radius": 0.4, "height": 1.8 } },
          { "id": "wolf", "body": { "radius": 0.4, "height": 1 } },
          { "id": "helm", "isItem": true, "needs": [{ "if": "strength >= 30", "reason": "needs_strength" }],
            "rules": { "a": { "rule": "attributes:change", "of": "strength", "add": 5 }, "b": { "rule": "attributes:change", "of": "max_life", "add": 50 } } },
          { "id": "belt", "isItem": true, "rules": { "a": { "rule": "attributes:change", "of": "strength", "add": 4 } } },
          { "id": "vigour_ring", "isItem": true, "rules": { "a": { "rule": "attributes:change", "of": "vigour", "add": 1 } } },
          { "id": "focus_ring", "isItem": true, "rules": { "a": { "rule": "attributes:change", "of": "focus", "add": 1 } } },
          { "id": "needs_wits", "isItem": true, "needs": [{ "if": "wits >= 25", "reason": "wits" }],
            "rules": { "a": { "rule": "attributes:change", "of": "strength", "add": 10 } } },
          { "id": "needs_strength", "isItem": true, "needs": [{ "if": "strength >= 35", "reason": "strength" }],
            "rules": { "a": { "rule": "attributes:change", "of": "wits", "add": 10 } } },
          { "id": "saps_strength", "isItem": true, "needs": [{ "if": "wits >= 20", "reason": "wits" }],
            "rules": { "a": { "rule": "attributes:change", "of": "strength", "add": -10 } } },
          { "id": "saps_wits", "isItem": true, "needs": [{ "if": "strength >= 20", "reason": "strength" }],
            "rules": { "a": { "rule": "attributes:change", "of": "wits", "add": -10 } } },
          { "id": "trophy", "isItem": true, "needs": [{ "if": "kills >= 2", "reason": "kills" }], "rules": { "a": { "rule": "attributes:change", "of": "max_life", "add": 50 } } },
          { "id": "medal", "isItem": true, "needs": [{ "if": "owner.fame >= 1", "reason": "fame" }], "rules": { "a": { "rule": "attributes:change", "of": "max_life", "add": 50 } } },
          { "id": "badge", "isItem": true, "rules": { "a": { "rule": "attributes:change", "of": "strength", "add": "kills" } } }
        ]
        """;

    private sealed record Beats : RuleParameters;

    private enum BeatTimer
    {
        Beat,
    }

    private sealed class BeatsRule(List<string> told) : Rule<Beats>, IReactTo<Attached>, IReactTo<Ended>, IReactToTimer<BeatTimer>
    {
        private readonly List<string> _told = told;

        protected internal override float GetDuration(Beats parameters) => 1;

        protected internal override bool DurationCountsWhileAsleep(Beats parameters) => true;

        public void React(RuleContext rule, in Attached happened) => rule.StartTimer(BeatTimer.Beat, 0.2f, repeat: true, countsWhileAsleep: true);

        public void React(RuleContext rule, in Ended happened) => _told.Add("ended");

        public void ReactToTimer(RuleContext rule, BeatTimer timer, int times) => _told.Add($"beat x{times}");
    }

    // Lets everybody be judged when it comes and when it ends, since it may contribute to anything of anybody.
    private sealed record Nothing : RuleParameters;

    private sealed class NothingRule : Rule<Nothing>, IContribute<AttributeValue>
    {
        public void Contribute(RuleAnswer rule, in AttributeValue question, Role role, Contributions to)
        {
        }
    }

    private sealed record Mood : RuleParameters;

    // Which fact it reads depends on another.
    private sealed class MoodRule(FactDefinition kills, FactDefinition days, FactDefinition fame) : Rule<Mood>, IContribute<AttributeValue>
    {
        private readonly FactDefinition _kills = kills;
        private readonly FactDefinition _days = days;
        private readonly FactDefinition _fame = fame;

        public void Contribute(RuleAnswer rule, in AttributeValue question, Role role, Contributions to)
        {
            if (question.Attribute.Id.Value == "strength")
            {
                to.Add(rule.World.GetFact(_kills) >= 2 ? rule.World.GetFact(_days) : rule.World.GetFact(_fame, question.Who));
            }
        }
    }

    private readonly List<string> _beats = [];
    private FactDefinition _kills = null!;
    private FactDefinition _days = null!;
    private FactDefinition _fame = null!;
    private FactDefinition _grief = null!;
    private Life _life = null!;
    private GameAttributes _attributes = null!;
    private EntityDefinitions _entities = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private Hands? _hands;

    private string[] Load(string attributes = Attributes, string entities = Entities, bool hasHands = false)
    {
        MemoryContentFiles files = new() { ["attributes/a.json"] = attributes, ["entities/a.json"] = entities };
        if (hasHands)
        {
            files["equipment/a.json"] = """[{ "id": "human", "slots": { "main": "hand", "off": "hand", "head": "head" } }]""";
            files["items/hands.json"] = """
                { "hands": "hand", "grips": ["blade", "shield"], "strikes": ["blade"], "fallback": "unarmed", "stances": [{ "main": "blade", "off": "shield", "stance": "guard" }] }
                """;
        }
        GameSetup setup = new(files);
        setup.Rules.AddItems(new ItemOptions());
        setup.Rules.AddRule("beats", 1, new BeatsRule(_beats));
        setup.Rules.AddRule("nothing", 1, new NothingRule());
        _kills = setup.Facts.Add(new FactDefinition(new("kills"), FactType.Number));
        _days = setup.Facts.Add(new FactDefinition(new("days"), FactType.Number));
        _fame = setup.Facts.Add(new FactDefinition(new("fame"), FactType.Number, of: FactOwner.Actor));
        _grief = setup.Facts.Add(new FactDefinition(new("grief"), FactType.Number, of: FactOwner.Actor));
        setup.Rules.AddRule("mood", 1, new MoodRule(_kills, _days, _fame));
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.AddHiding();
        _entities = setup.AddEntities(new EntityOptions
        {
            GetStates = made => made.Body is null ? [] : [_life.State.WithValue(made.Id.Value == "troll" ? 120 : 100)],
        });
        if (hasHands)
        {
            setup.AddEquipment(_entities);
            _hands = setup.AddHands(_entities);
        }
        _attributes = setup.AddAttributes();
        _life = setup.Rules.AddLife(_attributes.AsValue<FullLife>("max_life", static question => question.Of));
        setup.AddHarmBonuses(_life);
        setup.Facts.AddName(new GameName("hour", FormulaType.Number, static _ => 9));
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _schema = schema;
        Take(new World(_schema, ticksPerSecond: 10, seed: 1));
        return [];
    }

    [TestMethod]
    public void AWeaponAndAShieldWhoseNeedsFailNeitherStrikeNorGiveAStance()
    {
        Assert.IsEmpty(Load(hasHands: true, entities: """
            [{ "id": "hero", "learns": true, "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "sword", "slots": ["main"] }, { "item": "shield", "slots": ["off"] }] },
             { "id": "sword", "isItem": true, "takes": { "hand": 1 }, "marks": ["blade"], "needs": [{ "if": "strength >= 28", "reason": "weak" }] },
             { "id": "shield", "isItem": true, "takes": { "hand": 1 }, "marks": ["shield"], "needs": [{ "if": "strength >= 29", "reason": "weak" }] }]
            """));
        EntityId hero = Create("hero");
        Assert.AreEqual("False unarmed", Held());
        Buy(hero, "strength");
        Assert.AreEqual("True unarmed", Held());

        uint before = _world.View.GetRevision(hero, _schema.ChangeAspects.Wearing);
        Buy(hero, "strength");

        Assert.AreEqual("True guard", Held());
        Assert.AreNotEqual(before, _world.View.GetRevision(hero, _schema.ChangeAspects.Wearing));

        string Held() => $"{_hands!.TryFindWeapon(_world.View, hero, 0, out _)} {_hands.GetStance(_world.View, hero)}";
    }

    [TestMethod]
    [DataRow("shield", "helm", "")]
    [DataRow("helm", "shield", "")]
    [DataRow("helm", "shield", """, "rules": { "a": { "rule": "attributes:change", "of": "wits", "add": 1 } }""")]
    public void AStanceCountsForTheNeedOfAnotherItemInWhateverOrderTheyWerePutOn(string first, string second, string rules)
    {
        Assert.IsEmpty(Load(hasHands: true, entities: $$"""
            [{ "id": "hero", "learns": true, "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "sword", "slots": ["main"] }, { "item": "{{first}}", "worn": true }, { "item": "{{second}}", "worn": true }] },
             { "id": "sword", "isItem": true, "takes": { "hand": 1 }, "marks": ["blade"] },
             { "id": "helm", "isItem": true, "takes": { "head": 1 }, "needs": [{ "if": "has_stance(guard)", "reason": "guard" }]{{rules}} },
             { "id": "shield", "isItem": true, "takes": { "hand": 1 }, "marks": ["shield"], "needs": [{ "if": "strength >= 28", "reason": "weak" }] }]
            """));
        EntityId hero = Create("hero");
        Assert.AreEqual("helm: guard, shield: weak", Idle(hero));

        Buy(hero, "strength");

        Assert.AreEqual("", Idle(hero));
    }

    private void Take(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.ChecksKeptValues = true;
    }

    private EntityId Create(string what)
    {
        EntityId made = _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(default)));
        _world.Step();
        return made;
    }

    private EntityId PutOn(EntityId hero, string what, int slot)
    {
        EntityId item = Create(what);
        Move(new ItemMove(item, default, hero) { Slots = SlotSet.Of(slot) });
        return item;
    }

    private void Move(ItemMove move)
    {
        _world.MoveItems(new MoveItems([move]));
        _world.Step();
    }

    private byte[] Save() => Save(_world);

    private static byte[] Save(World world)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }

    private void Buy(EntityId who, string rank)
    {
        _world.Request(_attributes.Buy, new BuyRanks(who, [new(rank)]));
        _world.Step();
    }

    private double Get(EntityId who, string attribute) => Get(_world.View, who, attribute);

    private double Get(WorldView world, EntityId who, string attribute) => _attributes.Get(world, who, _attributes[new(attribute)]);

    private string Idle(EntityId who) => Idle(_world.View, who);

    private string Idle(WorldView world, EntityId who) => string.Join(", ", world.FindIdleItems(who)
        .Select(one => $"{(_entities.TryGet(world, one.Item, out EntityDefinition? item) ? item.Id : default)}: {string.Join(' ', one.Reasons)}").Order());

    [TestMethod]
    public void ARuleOfASkillThatHasEndedStaysAwayAfterALoad()
    {
        Assert.IsEmpty(Load(Attributes.Replace("""{ "rule": "attributes:change", "of": "wits", "add": 5 }""", """{ "rule": "beats" }""", StringComparison.Ordinal),
            Entities.Replace("\"vigour\": 2", "\"focus\": 1", StringComparison.Ordinal)));
        Create("troll");
        List<EntityId> beats = [];
        _world.View.FindRules<Beats>(beats);
        Assert.HasCount(1, beats);
        for (int step = 0; step < 12; step++)
        {
            _world.Step();
        }
        _world.View.FindRules<Beats>(beats);
        Assert.IsEmpty(beats);

        Take(World.Load(_schema, Save()));
        _world.Step();

        _world.View.FindRules<Beats>(beats);
        Assert.IsEmpty(beats);
    }

    [TestMethod]
    public void ItemWhoseNeedFailsStaysOnAndDoesNothing()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        EntityId helm = PutOn(hero, "helm", 0);

        Assert.AreEqual("helm: needs_strength", Idle(hero));
        Assert.AreEqual((27, 100), (Get(hero, "strength"), Get(hero, "max_life")));
        EntityId belt = Create("belt");
        ItemMove move = new(belt, default, hero) { Slots = SlotSet.Of(1) };
        Assert.AreEqual((36, 150, ""), _world.View.AsIf(
            new AsIf { Moves = [move] }, world => (Get(world, hero, "strength"), Get(world, hero, "max_life"), Idle(world, hero))));
        Assert.AreEqual("helm: needs_strength", Idle(hero));

        Move(move);
        Assert.AreEqual((36, 150, ""), (Get(hero, "strength"), Get(hero, "max_life"), Idle(hero)));
        _world.Request(_life.Heal, new Heal(hero, 50));
        Move(new ItemMove(belt, hero, hero));

        Assert.AreEqual((27, 100, 100), (Get(hero, "strength"), Get(hero, "max_life"), _world.View.Get(hero, _life.State)));
        Assert.IsTrue(_world.View.TryGetWearer(helm, out _));
    }

    [TestMethod]
    public void BeatsThatCountOnAreToldBeforeTheEndAlsoWhileANeedFails()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        EntityId belt = PutOn(hero, "belt", 1);
        EntityId helm = PutOn(hero, "helm", 0);
        _world.Attach(helm, new Beats());
        Move(new ItemMove(belt, hero, hero));
        Assert.AreEqual("helm: needs_strength", Idle(hero));

        List<EntityId> beats = [];
        _world.View.FindRules<Beats>(beats);
        double? before = _world.View.GetSecondsOfTimer(beats[0], BeatTimer.Beat);
        for (int step = 0; step < 5; step++)
        {
            _world.Step();
        }
        Assert.AreEqual(before + 0.5, _world.View.GetSecondsOfTimer(beats[0], BeatTimer.Beat));
        for (int step = 0; step < 7; step++)
        {
            _world.Step();
        }

        Assert.AreSequenceEqual(["beat x5", "ended"], _beats);
    }

    [TestMethod]
    [DataRow("trophy", 2, false, "trophy: kills", DisplayName = "a need reads a fact of the world")]
    [DataRow("medal", 1, true, "medal: fame", DisplayName = "of the wearer")]
    [DataRow("badge", 3, false, "helm: needs_strength", DisplayName = "a rule adds it to what a need reads")]
    public void AFactLetsAnItemWorkAndRestInTheStepInWhichItChangesAlsoAfterALoad(string item, int value, bool isOfWearer, string idle)
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        PutOn(hero, item, 1);
        if (item == "badge")
        {
            PutOn(hero, "helm", 0);
        }
        Assert.AreEqual(idle, Idle(hero));
        SetFact fact = isOfWearer ? new(_fame, value, hero) : new(_kills, value);

        _world.SetFact(fact);
        _world.Step();
        Assert.AreEqual("", Idle(hero));
        Assert.AreEqual(150, Get(hero, "max_life"));

        Take(World.Load(_schema, Save()));
        _world.Step();
        _world.SetFact(fact with { Value = 0 });
        _world.Step();
        Assert.AreEqual(idle, Idle(hero));
    }

    [TestMethod]
    [TestCategory("Slow")]
    public void JudgingWhoReadsAFactIsAsJudgingEverybody()
    {
        int changes = 0;
        Gen.UInt.Array[500].Sample(numbers => Interlocked.Add(ref changes, PlayWithFacts(new Draws(numbers))), iter: 20, threads: 1, print: static _ => "draws");

        Assert.IsGreaterThan(100, Volatile.Read(ref changes));
    }

    // Plays a world twice. In the second one everybody is judged in each step.
    private int PlayWithFacts(Draws random)
    {
        string[] changed = ["strength", "wits", "vigour", "focus", "max_life"];
        string attributes = $$"""
            [{ "id": "strength", "is": "27 + {{SomeNumber()}}" }, { "id": "wits", "is": 20 }, { "id": "max_life", "is": 100 },
             { "id": "vigour", "is": 0, "gives": [{ "rule": "attributes:change", "of": "strength", "add": "{{SomeNumber()}}" }] },
             { "id": "focus", "is": "{{SomeNumber()}} >= 2 ? 1 : 0", "gives": [{ "rule": "attributes:change", "of": "wits", "add": "{{SomeNumber()}}" }] },
             { "id": "level", "is": 1, "grows": { "experience": [0, 4, 8, 20] } }, { "id": "skill", "is": "strength / 27", "grows": { "experience": [0, 4, 8] } }]
            """;
        IEnumerable<string> made = Enumerable.Range(0, 6).Select(item => $$"""
            { "id": "item_{{item}}", "isItem": true, "needs": [{{(random.Next(4) > 0 ? $$"""{ "if": "{{SomeNeed()}}", "reason": "a" }""" : "")}}],
              "rules": { "a": { "rule": "attributes:change", "of": "{{changed[random.Next(5)]}}", "add": "{{SomeNumber()}}" } } }
            """);
        Assert.AreEqual("", string.Join("; ", Load(attributes, $$"""
            [{ "id": "hero", "learns": true, "body": { "radius": 0.4, "height": 1.8 } }, { "id": "troll", "attributes": { "vigour": 1 }, "body": { "radius": 0.4, "height": 1.8 } }, {{string.Join(", ", made)}}]
            """)));
        World[] worlds = [_world, new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true, ChecksKeptValues = true }];
        List<EntityId> people = [];
        List<EntityId> items = [];
        for (int index = 0; index < 3; index++)
        {
            people.Add(Both(world => world.Create(_entities.Make(new DefinitionId(index == 2 ? "troll" : "hero"), new NavigationPlace(default)))));
        }
        for (int index = 0; index < 9; index++)
        {
            string what = $"item_{random.Next(6)}";
            items.Add(Both(world => world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(default)))));
        }
        All(static world => world.Step());
        EntityId[] moods = [default, default];
        EntityId judging = default;
        string before = "";
        int changes = 0;
        for (int step = 0; step < 40; step++)
        {
            if (random.Next(6) == 5)
            {
                worlds[0] = Loaded(worlds[0]);
            }
            for (int act = random.Next(3); act >= 0; act--)
            {
                EntityId who = people[random.Next(3)];
                EntityId item = items[random.Next(9)];
                switch (random.Next(13))
                {
                    case 11 or 12:
                        GainExperience gain = new(who, _attributes[new(random.Next(2) == 0 ? "level" : "skill")], random.Next(1, 4));
                        All(world => world.Request(_attributes.Gain, gain));
                        break;
                    case 0 or 1 or 2:
                        SetFact fact = new(random.Next(2) == 0 ? _kills : _days, random.Next(4));
                        All(world => world.SetFact(fact));
                        break;
                    case 3 or 4 or 5:
                        SetFact own = new(random.Next(2) == 0 ? _fame : _grief, random.Next(4), who);
                        All(world => world.SetFact(own));
                        break;
                    case 6 or 7 or 8:
                        int slot = random.Next(4);
                        All(world => world.MoveItems(new MoveItems([
                            new ItemMove(item, world.View.TryGetHolder(item, out EntityId holder) ? holder : default, holder == who ? default : who) { Slots = holder == who ? default : SlotSet.Of(slot) }])));
                        break;
                    case 9:
                        All(world =>
                        {
                            if (world.View.IsAway(who))
                            {
                                world.Return(who);
                            }
                            else
                            {
                                world.Leave(who);
                            }
                        });
                        break;
                    case 10:
                        bool isOfWorld = random.Next(2) == 0;
                        for (int index = 0; index < 2; index++)
                        {
                            if (moods[index] == default)
                            {
                                moods[index] = worlds[index].Attach(isOfWorld ? worlds[index].Entity : who, new Mood());
                            }
                            else
                            {
                                worlds[index].End(moods[index]);
                                moods[index] = default;
                            }
                        }
                        break;
                }
            }
            if (judging != default)
            {
                worlds[1].End(judging);
            }
            judging = worlds[1].Attach(worlds[1].Entity, new Nothing());
            All(static world => world.Step());

            string now = Describe(worlds[1]);
            Assert.AreEqual(now, Describe(worlds[0]), $"Step {step}");
            if (step % 8 == 7)
            {
                World loaded = Loaded(worlds[0]);
                loaded.Step();
                Assert.AreEqual(now, Describe(loaded), $"Loaded after step {step}");
            }
            changes += now == before ? 0 : 1;
            before = now;
        }
        return changes;

        string SomeNumber() => random.Next(9) switch
        {
            7 => "level",
            8 => "2 * progress(level)",
            0 => "kills",
            1 => "days",
            2 => "owner.fame",
            3 => "owner.grief",
            4 => "(kills >= 2 ? days : owner.fame)",
            5 => "2",
            _ => "1",
        };

        string SomeNeed() => random.Next(7) switch
        {
            5 => $"skill >= {random.Next(1, 4)}",
            6 => "progress(skill) >= 0.5",
            0 => $"strength >= {27 + random.Next(1, 6)}",
            1 => $"wits >= {20 + random.Next(1, 4)}",
            2 => $"vigour + focus >= {random.Next(1, 3)}",
            _ => $"{SomeNumber()} >= {random.Next(1, 4)}",
        };

        EntityId Both(Func<World, EntityId> create)
        {
            EntityId first = create(worlds[0]);
            Assert.AreEqual(first, create(worlds[1]));
            return first;
        }

        void All(Action<World> act)
        {
            foreach (World world in worlds)
            {
                act(world);
            }
        }

        World Loaded(World world)
        {
            World loaded = World.Load(_schema, Save(world));
            (loaded.ThrowsOnRuleError, loaded.ChecksKeptValues) = (true, true);
            return loaded;
        }

        string Describe(World world) =>
            string.Join("; ", people.Select(who => string.Join(" ", changed.Select(attribute => Get(world.View, who, attribute)))))
            + " idle " + string.Join(" ", items.Where(item => world.Store.Has(item, _schema.Idle)).Select(item => items.IndexOf(item)));
    }

    [TestMethod]
    public void AFactThatNoItemOrSkillReadsJudgesNobody()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        PutOn(hero, "belt", 1);
        PutOn(hero, "helm", 0);
        Buy(hero, "vigour");
        _world.ChecksKeptValues = false;
        float value = 0;

        Assert.AreEqual(0, Allocations.WhenWarm(() =>
        {
            _world.SetFact(new(_kills, ++value));
            _world.SetFact(new(_fame, value, hero));
            _world.Step();
        }));
    }

    [TestMethod]
    public void AFactThatNoConditionReadsJudgesNobody()
    {
        Assert.IsEmpty(Load(entities: """
            [{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "rules": {
                 "safe": { "rule": "attributes:change", "of": "max_life", "add": 50, "while": "not (kills >= 2)" },
                 "calm": { "rule": "attributes:change", "of": "strength", "add": 1, "while": "owner.fame >= 1" } } }]
            """));
        EntityId hero = Create("hero");
        _world.ChecksKeptValues = false;
        float value = 0;

        Assert.AreEqual(0, Allocations.WhenWarm(() =>
        {
            _world.SetFact(new(_days, ++value));
            _world.SetFact(new(_grief, value, hero));
            _world.Step();
        }));
    }

    [TestMethod]
    public void VolumeThatMeetsANeedWakesTheItemInTheSameStep()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        PutOn(hero, "helm", 0);

        _world.Create(new NewEntity
        {
            Volume = new Volume(VolumeShape.Sphere(2), Vector3.Zero),
            Rules = [.. _entities.Find(new("belt"))!.Rules.Values],
        });
        _world.Step();

        Assert.AreEqual((36, 150), (Get(hero, "strength"), Get(hero, "max_life")));
    }

    [TestMethod]
    [DataRow("needs_wits", "needs_strength", "needs_strength: strength, needs_wits: wits", DisplayName = "Two that hold up only each other")]
    [DataRow("saps_strength", "saps_wits", "saps_strength: wits, saps_wits: strength", DisplayName = "Two that bring each other down")]
    [DataRow("focus_ring", "needs_wits", "", DisplayName = "One that needs what a lent skill gives")]
    public void OrderAndLoadMakeNoDifference(string first, string second, string idle)
    {
        Assert.IsEmpty(Load());
        (EntityId one, EntityId other) = (Create("hero"), Create("hero"));
        PutOn(one, first, 0);
        PutOn(one, second, 1);
        PutOn(other, second, 1);
        PutOn(other, first, 0);

        Assert.AreEqual((idle, idle), (Idle(one), Idle(other)));
        (double, double) values = (Get(one, "strength"), Get(one, "wits"));
        Assert.AreEqual(values, (Get(other, "strength"), Get(other, "wits")));
        Take(World.Load(_schema, Save()));
        _world.Step();
        Assert.AreEqual(values, (Get(one, "strength"), Get(one, "wits")));
        Assert.AreEqual(idle, Idle(one));
    }

    [TestMethod]
    public void ARuleSleepsWhileItsConditionFailsAlsoAfterALoadAndForWhoeverWasNotThere()
    {
        const string Guards = """
            [{ "id": "guard", "body": { "radius": 0.4, "height": 1.8 }, "rules": {
                 "safe": { "rule": "attributes:change", "of": "max_life", "add": 50, "while": "not (kills >= 2)" },
                 "calm": { "rule": "attributes:change", "of": "strength", "add": 1, "while": "owner.fame >= 1" } } }]
            """;
        Assert.IsEmpty(Load(entities: Guards));
        (EntityId one, EntityId other, EntityId away) = (Create("guard"), Create("guard"), Create("guard"));
        Assert.AreEqual((150, 27), (Get(one, "max_life"), Get(one, "strength")));
        _world.Leave(away);
        _world.SetFact(new(_fame, 1, one));
        _world.Step();
        Assert.AreEqual((28, 27), (Get(one, "strength"), Get(other, "strength")));

        _world.SetFact(new(_kills, 2));
        _world.Step();
        Assert.AreEqual((100, 28), (Get(one, "max_life"), Get(one, "strength")));
        Take(World.Load(_schema, Save()));
        _world.Step();
        Assert.AreEqual((100, 28, 27), (Get(one, "max_life"), Get(one, "strength"), Get(other, "strength")));
        _world.Return(away);
        _world.Step();
        Assert.AreEqual((100, 100), (Get(away, "max_life"), Get(Create("guard"), "max_life")));

        _world.SetFact(new(_kills, 0));
        _world.Step();
        Assert.AreEqual((150, 150), (Get(one, "max_life"), Get(away, "max_life")));
    }

    [TestMethod]
    public void ARuleOfAnItemOrASkillAsksForWhoeverHasIt()
    {
        Assert.IsEmpty(Load(
            attributes: """
                [{ "id": "points", "is": 5 }, { "id": "strength", "is": 20 }, { "id": "max_life", "is": 100 },
                 { "id": "vigour", "is": 0, "buy": { "costs": { "points": 1 } }, "gives": [{ "rule": "attributes:change", "of": "max_life", "add": 10, "while": "owner.fame >= 1" }] }]
                """,
            entities: """
                [{ "id": "hero", "learns": true, "body": { "radius": 0.4, "height": 1.8 } },
                 { "id": "sash", "isItem": true, "rules": { "a": { "rule": "attributes:change", "of": "strength", "add": 5, "while": "owner.fame >= 1" } } }]
                """));
        EntityId hero = Create("hero");
        EntityId sash = PutOn(hero, "sash", 0);
        _world.SetFact(new(_fame, 1, hero));
        _world.Step();
        Assert.AreEqual((25, 100), (Get(hero, "strength"), Get(hero, "max_life")));

        Buy(hero, "vigour");
        Assert.AreEqual((25, 110), (Get(hero, "strength"), Get(hero, "max_life")));
        Move(new ItemMove(sash, hero, hero));
        Assert.AreEqual(20, Get(hero, "strength"));
        _world.SetFact(new(_fame, 0, hero));
        _world.Step();
        Move(new ItemMove(sash, hero, hero) { Slots = SlotSet.Of(0) });
        Assert.AreEqual((20, 100), (Get(hero, "strength"), Get(hero, "max_life")));
    }

    [TestMethod]
    [DataRow("strength >= 30", 27, 28, DisplayName = "It does not hold itself up")]
    [DataRow("strength < 30", 37, 38, DisplayName = "It does not bring itself down")]
    public void WhatARuleGivesDoesNotCountForItsOwnCondition(string condition, int strength, int withOneMore)
    {
        Assert.IsEmpty(Load(entities: $$"""
            [{ "id": "hero", "learns": true, "body": { "radius": 0.4, "height": 1.8 },
               "rules": { "a": { "rule": "attributes:change", "of": "strength", "add": 10, "while": "{{condition}}" } } }]
            """));
        EntityId hero = Create("hero");
        Assert.AreEqual(strength, Get(hero, "strength"));
        Buy(hero, "strength");
        Assert.AreEqual(withOneMore, Get(hero, "strength"));
    }

    [TestMethod]
    public void AConditionFollowsASideThatWasSkippedBefore()
    {
        Assert.IsEmpty(Load(entities: """
            [{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 },
               "rules": { "a": { "rule": "attributes:change", "of": "strength", "add": 1, "while": "owner.fame >= 1 and owner.grief >= 1" } } }]
            """));
        EntityId hero = Create("hero");
        double before = Get(hero, "strength");

        Assert.AreEqual(before, After(_fame, 1));
        Assert.AreEqual(before + 1, After(_grief, 1));
        Assert.AreEqual(before, After(_fame, 0));

        double After(FactDefinition fact, float value)
        {
            _world.SetFact(new(fact, value, hero));
            _world.Step();
            return Get(hero, "strength");
        }
    }

    [TestMethod]
    public void WhoIsHiddenUnderAConditionIsSeenWhileItFails()
    {
        Assert.IsEmpty(Load(entities: """[{ "id": "ghost", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "a": { "rule": "things:hidden", "while": "kills >= 1" } } }]"""));
        EntityId ghost = Create("ghost");
        Assert.IsFalse(_world.View.IsHidden(ghost));
        int told = 0;
        using IDisposable listener = _world.Events.Listen<HiddenChanged>(_ => told++);

        Assert.AreEqual((true, 1), Kill(1));
        Assert.AreEqual((false, 2), Kill(0));

        (bool IsHidden, int Told) Kill(int count)
        {
            _world.SetFact(new(_kills, count));
            _world.Step();
            _world.Events.Deliver();
            return (_world.View.IsHidden(ghost), told);
        }
    }

    [TestMethod]
    public void ARuleOfTheWorldHasAConditionToo()
    {
        Assert.IsEmpty(Load(entities: """[{ "id": "omen", "body": { "radius": 0.4, "height": 1 }, "rules": { "a": { "rule": "nothing", "while": "kills >= 1" }, "b": { "rule": "nothing", "while": "owner.fame >= 1" } } }]"""));
        EntityDefinition omen = _entities.Find(new("omen"))!;
        Assert.ThrowsExactly<ArgumentException>(() => _world.Attach(_world.Entity, omen.Rules["b"]));
        _world.Attach(_world.Entity, omen.Rules["a"]);
        _world.Step();
        List<EntityId> rules = [];
        _world.View.FindRules(_world.Entity, rules);
        Assert.IsFalse(_world.View.IsAwake(rules[0]));

        _world.SetFact(new(_kills, 1));
        _world.Step();
        Assert.IsTrue(_world.View.IsAwake(rules[0]));
    }

    [TestMethod]
    [DataRow("hour > 8", "The 'while' of a rule cannot read 'hour', since nothing tells when that changes.")]
    [DataRow("target.strength > 8", "The 'while' of a rule reads only its owner, without a role.")]
    public void AConditionThatNothingTellsAboutIsRefused(string condition, string problem) =>
        Assert.AreSequenceEqual([$"$[0].rules.a.while {problem}"], Load(entities: $$"""
            [{ "id": "wolf", "body": { "radius": 0.4, "height": 1 }, "rules": { "a": { "rule": "nothing", "while": "{{condition}}" } } }]
            """));

    [TestMethod]
    public void WhoeverIsMadeWithARuleUnderAConditionBeginsWithTheLifeThatItGivesNow()
    {
        Assert.IsEmpty(Load(entities: """
            [{ "id": "troll", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "hard": { "rule": "attributes:change", "of": "max_life", "add": 20, "while": "days == 0" } } }]
            """));

        EntityId troll = Create("troll");

        Assert.AreEqual((120, 120), (Get(troll, "max_life"), _world.View.Get(troll, _life.State)));
    }

    [TestMethod]
    public void SkillIsLentOnlyToWhoeverCanHaveIt()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId troll, EntityId wolf) = (Create("hero"), Create("troll"), Create("wolf"));
        Assert.AreEqual((100, 120, 120), (Get(hero, "max_life"), Get(troll, "max_life"), _world.View.Get(troll, _life.State)));

        EntityId ring = PutOn(hero, "vigour_ring", 0);
        PutOn(wolf, "vigour_ring", 0);
        Assert.AreEqual((110, 100), (Get(hero, "max_life"), Get(wolf, "max_life")));
        Assert.AreEqual(130, _world.View.AsIf(
            _attributes.AsIfBought(_world.View, hero, new Dictionary<DefinitionId, int> { [new("vigour")] = 2 }), world => Get(world, hero, "max_life")));
        Buy(hero, "vigour");
        Assert.AreEqual(120, Get(hero, "max_life"));
        Move(new ItemMove(ring, hero, hero));

        Assert.AreEqual((110, 1), (Get(hero, "max_life"), Get(hero, "vigour")));
    }

    [TestMethod]
    [DataRow("hour >= 5", "hour")]
    [DataRow("life_share > 0.5", "life_share")]
    public void NeedReadsOnlyWhatTellsWhenItChanges(string condition, string name)
    {
        string[] problems = Load(entities: Entities.Replace("wits >= 25", condition), attributes: Attributes);

        Assert.AreEqual($"$[7].needs[0].if The need of an item cannot read '{name}', since nothing tells when that changes.", Assert.ContainsSingle(problems));
    }
}
