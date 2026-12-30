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
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Attributes;

[TestClass]
public sealed class AttributeTests
{
    private const string Content = """
        [
          { "id": "strength", "is": 10, "least": 1, "most": "level * 4" },
          { "id": "level", "is": 5 },
          { "id": "full_life", "is": "50 + strength * 3" },
          { "id": "burden", "is": "base(strength) * 2" }
        ]
        """;

    private sealed class Room : ItemRoom
    {
        protected internal override Refusal? Find(in RoomChange change, ItemPlacing placing) => null;
    }

    private sealed record Ask(DefinitionId Id, Formula Is) : IDefinition;

    private sealed record Piercing(double By) : RuleParameters;

    private sealed class PiercingRule : Rule<Piercing>, IContribute<Resistance>
    {
        public void Contribute(RuleAnswer rule, in Resistance question, Role role, Contributions to)
        {
            if (role.IsSource)
            {
                to.Add(-Parameters(rule).By);
            }
        }
    }

    // The strongest one of somebody counts.
    private sealed record Knack(string[] Of, double Add) : RuleParameters;

    private sealed class KnackRule(bool isSteady, Func<double> getMore) : Rule<Knack>, IContribute<AttributeValue>, INamesAttributes<Knack>
    {
        private readonly Func<double> _getMore = getMore;

        public bool IsSteady { get; } = isSteady;

        protected internal override StackId? GetStack(Knack parameters) => new StackId("knack");

        protected internal override double? GetStrength(Knack parameters) => parameters.Add;

        public void NameAttributes(Knack parameters, List<DefinitionId> attributes) => attributes.AddRange(parameters.Of.Select(static of => new DefinitionId(of)));

        public void Contribute(RuleAnswer rule, in AttributeValue question, Role role, Contributions to) => to.Add(Parameters(rule).Add + _getMore());
    }

    private sealed record Charm : RuleParameters;

    private sealed class CharmRule(Action<WorldView, EntityId> tell) : Rule<Charm>, IContribute<AttributeValue>, INamesAttributes<Charm>, IReplace<HarmOutcome>
    {
        private readonly Action<WorldView, EntityId> _tell = tell;

        public bool IsSteady => true;

        public ReplaceStage Stage => ReplaceStage.Absorb;

        public void NameAttributes(Charm parameters, List<DefinitionId> attributes) => attributes.Add(new("strength"));

        public void Contribute(RuleAnswer rule, in AttributeValue question, Role role, Contributions to) => to.Add(5);

        public HarmOutcome Replace(RuleAnswer rule, in HarmOutcome outcome, Role role)
        {
            _tell(rule.World, rule.Owner);
            rule.EndIfApplied();
            _tell(rule.World, rule.Owner);
            return outcome;
        }
    }

    private sealed record PutsAway(EntityId Item) : RuleParameters;

    private sealed class PutsAwayRule(Action<WorldView> tell) : Rule<PutsAway>, IReactTo<Attached>
    {
        private readonly Action<WorldView> _tell = tell;

        public void React(RuleContext rule, in Attached happened)
        {
            rule.MoveItems(new MoveItems([new ItemMove(Parameters(rule).Item, rule.Owner, default) { Place = new NavigationPlace(default) }]));
            _tell(rule.World);
        }
    }

    // Part says that nothing else in the list differs.
    private readonly record struct GiveGifts(EntityId Who, DefinitionId[] Gifts, bool Adds = false, DefinitionId? Part = null);

    private sealed class GiveGiftsOperation(ListKind<DefinitionId> gifts) : Operation<GiveGifts, GiveGifts>
    {
        private readonly ListKind<DefinitionId> _gifts = gifts;

        protected internal override void Describe(in GiveGifts request, OperationScope scope)
        {
            scope.AddTarget(request.Who);
            scope.AllowChange(request.Who, _gifts);
        }

        protected internal override GiveGifts Resolve(in GiveGifts request, OperationRolls rolls) => request;

        protected internal override void Apply(in GiveGifts request, in GiveGifts outcome, OperationChanges changes)
        {
            if (request.Adds)
            {
                changes.AddToList(request.Who, _gifts, request.Gifts[0]);
            }
            else if (request.Part is { } part)
            {
                changes.SetList<DefinitionId>(request.Who, _gifts, request.Gifts, part);
            }
            else
            {
                changes.SetList<DefinitionId>(request.Who, _gifts, request.Gifts);
            }
        }

        protected internal override void Tell(in GiveGifts request, in GiveGifts outcome, OperationEvents events) => events.Tell(outcome);
    }

    private sealed record Grateful : RuleParameters;

    // Adds one to strength for each gift that is a gem.
    private sealed class GratefulRule(ListKind<DefinitionId> gifts) : Rule<Grateful>, IContribute<AttributeValue>, INamesAttributes<Grateful>
    {
        private static readonly DefinitionId Gem = new("gem");
        private readonly ListKind<DefinitionId> _gifts = gifts;

        public bool IsSteady => true;

        public void NameAttributes(Grateful parameters, List<DefinitionId> attributes) => attributes.Add(new("strength"));

        public void Contribute(RuleAnswer rule, in AttributeValue question, Role role, Contributions contributions)
        {
            rule.World.NoteRead(question.Who, _gifts, Gem);
            List<DefinitionId> gifts = [];
            rule.World.GetList(question.Who, _gifts, gifts);
            contributions.Add(gifts.Count(static gift => gift == Gem));
        }
    }

    private GiveGiftsOperation _give = null!;
    private readonly List<double> _told = [];
    private Action<WorldView> _whenPutAway = static _ => { };
    private Func<EntityId, EntityId> _whoseLife = static who => who;
    private Func<WorldView, EntityId, EquipmentLayout?>? _layoutOf;
    private bool _hasSteadyKnacks = true;
    private string _fullLife = "full_life";
    private Value<Resistance> _resistance = null!;
    private int _hour;
    private Life _life = null!;
    private BodyMovement _movement = null!;
    private GameAttributes _attributes = null!;
    private EntityDefinitions _entities = null!;
    private DefinitionCatalog<Ask> _asks = null!;
    private FactNames _names = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;

    private string[] Load(string attributes, string entities) =>
        [.. LoadProblems(entities, attributes).Select(static problem => $"{problem.Path} {problem.JsonPath} {problem.Message}")];

    private IReadOnlyList<ContentProblem> LoadProblems(string entities, string attributes = Content)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/a.json"] = attributes,
            ["entities/a.json"] = entities,
            ["equipment/a.json"] = """[{ "id": "human", "slots": { "first": "any", "second": "any" } }]""",
            ["asks/a.json"] = """[{ "id": "edge", "is": "strength - base(target.strength) + target.full_life" }]""",
            ["facts/a.json"] = """[{ "id": "mood", "type": "number", "of": "actor" }, { "id": "war", "type": "flag" }]""",
        });
        _names = setup.Facts;
        _names.AddRole("target");
        _names.AddName(new GameName("hour", FormulaType.Number, _ => _hour));
        _asks = setup.Content.AddDefinitions<Ask>("asks");
        Room room = new();
        setup.Rules.AddItems(new ItemOptions { RoomOf = (_, _) => room, LayoutOf = _layoutOf });
        _entities = setup.AddEntities<EntityDefinition>();
        if (_layoutOf is null)
        {
            setup.AddEquipment(_entities);
        }
        setup.Rules.AddGroups(new GroupOptions());
        setup.Rules.AddVolumes(new VolumeOptions());
        _attributes = setup.AddAttributes();
        _resistance = _attributes.AsValue<Resistance>("level", static question => question.Context.Target, static (_, level) => level / 10);
        _life = setup.Rules.AddLife(_attributes.AsValue<FullLife>(_fullLife, question => _whoseLife(question.Of)), resistance: _resistance);
        setup.Rules.AddRule("piercing", 1, new PiercingRule());
        setup.Rules.AddRule("knack", 1, new KnackRule(_hasSteadyKnacks, () => _hour));
        ListKind<DefinitionId> gifts = setup.Rules.States.AddList("gifts", 1, RuleForms.Default.DefinitionId);
        setup.Rules.AddRule("grateful", 1, new GratefulRule(gifts));
        setup.Rules.AddOperation("give", _give = new GiveGiftsOperation(gifts));
        setup.Rules.AddRule("puts-away", 1, new PutsAwayRule(world => _whenPutAway(world)));
        setup.Rules.AddRule("charm", 1, new CharmRule((world, who) => _told.Add(_attributes.Get(world, who, _attributes[new("strength")]))));
        _movement = setup.Rules.AddMovement(new MovementOptions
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
            Speed = _attributes.AsValue<MoveSpeed>("level", static question => question.Of, static (question, level) => question.Base * level),
        });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return problems;
        }
        _schema = schema;
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true, ChecksKeptValues = true };
        return [];
    }

    private static string Entities(string rules = "", string attributes = "") => $$"""
        [
          { "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { {{attributes}} }, "rules": { {{rules}} },
            "equipment": "human", "holds": [{ "item": "belt", "worn": true }] },
          { "id": "belt", "isItem": true, "takes": { "any": 1 }, "rules": { "strong": { "rule": "attributes:change", "of": "strength", "add": "level", "share": 0.5 } } }
        ]
        """;

    private EntityId Create()
    {
        EntityId hero = _world.Create(_entities.Make(new DefinitionId("hero"), new NavigationPlace(default)));
        _world.Step();
        return hero;
    }

    private double Get(EntityId who, string attribute) => _attributes.Get(_world.View, who, _attributes[new(attribute)]);

    [TestMethod]
    public void RulesChangeTheCurrentValueAndNotTheBase()
    {
        Assert.IsEmpty(Load(Content, Entities(attributes: "\"strength\": { \"is\": 8, \"most\": \"level * 3\" }, \"level\": \"2 + 2\"")));
        EntityId hero = Create();

        // (8 + 4) * 1.5 is more than 4 * 3.
        Assert.AreEqual(12, Get(hero, "strength"));
        Assert.AreEqual(8, _attributes.GetBase(_world.View, hero, _attributes[new("strength")]));
        Assert.AreEqual(86, Get(hero, "full_life"));
        Assert.AreEqual(74, _attributes.GetBase(_world.View, hero, _attributes[new("full_life")]));
        Assert.AreEqual(16, Get(hero, "burden"));

        FactScope scope = new(_names, _world.View, (FactNames.Owner, hero), ("target", hero));
        Assert.AreEqual(12 - 8 + 86, _asks[new("edge")].Is.Evaluate(scope));
    }

    [TestMethod]
    public void AttributeFollowsAFactOfItsOwner()
    {
        Assert.IsEmpty(Load(
            """[{ "id": "strength", "is": "10 + owner.mood" }, { "id": "full_life", "is": 1 }, { "id": "level", "is": 1 }]""",
            """[{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 } }]"""));
        EntityId hero = Create();
        Assert.AreEqual(10, Get(hero, "strength"));

        _world.SetFact(new SetFact(_names["mood"], 3, hero));
        _world.Step();

        Assert.AreEqual(13, Get(hero, "strength"));
    }

    [TestMethod]
    public void KeptValueFollowsWhatItDependsOn()
    {
        Assert.IsEmpty(Load(
            """
            [
              { "id": "wary", "is": "war ? 2 : 1" }, { "id": "late", "is": "hour * 2" }, { "id": "later", "is": "late + 1" },
              { "id": "slow", "is": "wears(heavy) ? 5 : 3" }, { "id": "strength", "is": 1 }, { "id": "full_life", "is": 1 },
              { "id": "level", "is": "holds(ring) ? 1 : 0" }, { "id": "bold", "is": "war and holds(ring) ? 1 : 0" }
            ]
            """,
            """
            [
              { "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "plate", "worn": true }, { "item": "ring", "worn": true }] },
              { "id": "plate", "isItem": true, "takes": { "any": 1 }, "marks": ["heavy"] },
              { "id": "ring", "isItem": true, "takes": { "any": 1 }, "rules": { "strong": { "rule": "attributes:change", "of": "strength", "add": 2 } } }
            ]
            """));
        EntityId hero = Create();
        // Bold, full life, late, later, level, slow, strength and wary. The ring counts for the first only once there is war.
        Assert.AreEqual("0 1 0 1 1 5 3 1", GetAll());

        (_hour, List<EntityId> held) = (3, []);
        _world.SetFact(new SetFact(_names["war"], 1));
        _world.View.FindHeld(hero, held);
        EntityId ring = held[1];
        foreach (string expected in (string[])["1 1 6 7 1 3 3 2", "1 1 6 7 1 3 1 2"])
        {
            _world.MoveItems(new MoveItems([new ItemMove(held[0], hero, hero)]));
            held.RemoveAt(0);
            _world.Step();
            _world.ChecksKeptValues = true;
            Assert.AreEqual(expected, GetAll());
            _world.ChecksKeptValues = false;
            Assert.AreEqual(expected, GetAll());
        }

        _hour = 5;
        Assert.AreEqual("1 1 10 11 1 3 1 2", GetAll());

        // Nobody wore it any more.
        _world.MoveItems(new MoveItems([new ItemMove(ring, hero, default) { Place = new NavigationPlace(default) }]));
        _world.Step();
        Assert.AreEqual("0 1 10 11 0 3 1 2", GetAll());

        string GetAll() => string.Join(' ', _attributes.All.Select(attribute => _attributes.Get(_world.View, hero, attribute)));
    }

    [TestMethod]
    public void OnlyWhatReadsWhatChangedIsWorkedOutAgain()
    {
        Assert.IsEmpty(Load(
            """
            [
              { "id": "strength", "is": 10 }, { "id": "full_life", "is": "50 + strength" }, { "id": "burden", "is": "base(strength) * 2" },
              { "id": "level", "is": "1 + owner.mood" }, { "id": "wary", "is": "war ? 2 : 1" }, { "id": "wits", "is": 3 }
            ]
            """,
            """[{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 } }]"""));
        EntityId hero = Create();
        _world.ChecksKeptValues = false;
        _world.Profiler.Enabled = true;

        Assert.AreEqual(6, CountWorkedOut(static () => { }));
        Assert.AreEqual(0, CountWorkedOut(static () => { }));
        Assert.AreEqual(1, CountWorkedOut(() => _world.SetFact(new SetFact(_names["war"], 1))), "wary");
        Assert.AreEqual(1, CountWorkedOut(() => _world.SetFact(new SetFact(_names["mood"], 1, hero))), "level");
        foreach (EntityId owner in (EntityId[])[hero, _world.Entity])
        {
            Assert.AreEqual(1, CountWorkedOut(() => _world.Attach(owner, Change("wits", "1"))), "wits");
            Assert.AreEqual(2, CountWorkedOut(() => _world.Attach(owner, Change("strength", "1"))), "strength and full life, and not the burden, which reads the base");
        }

        // Without what the change itself asks for, such as the full life before and after it.
        long CountWorkedOut(Action change)
        {
            change();
            _world.Step();
            long before = Count();
            foreach (AttributeDefinition attribute in _attributes.All)
            {
                _attributes.Get(_world.View, hero, attribute);
            }
            return Count() - before;
        }

        long Count() => _world.Profiler.Report().Parts.Where(static part => part.Name == "Explain").Sum(static part => part.Calls);
    }

    [TestMethod]
    public void ARuleThatNamesItsAttributesLeavesTheOthersKept()
    {
        Assert.IsEmpty(Load(
            """[{ "id": "strength", "is": 10 }, { "id": "wits", "is": 3 }, { "id": "level", "is": 1 }, { "id": "full_life", "is": "50 + strength" }]""",
            """
            [
              { "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "belt", "worn": true }] },
              { "id": "belt", "isItem": true, "takes": { "any": 1 } }
            ]
            """));
        EntityId hero = Create();
        List<EntityId> held = [];
        _world.View.FindHeld(hero, held);
        _world.ChecksKeptValues = false;
        _world.Profiler.Enabled = true;
        AskAll();

        foreach (EntityId owner in (EntityId[])[hero, held[0]])
        {
            EntityId wise = default;
            EntityId strong = default;
            EntityId both = default;
            Check("10 5 1 60 60", 1, () => wise = _world.Attach(owner, new Knack(["Wits"], 2)));
            // The weaker one sleeps, and wakes again.
            Check("13 3 1 63 63", 4, () => strong = _world.Attach(owner, new Knack(["strength"], 3)));
            Check("10 5 1 60 60", 4, () => _world.End(strong));
            Check("10 3 1 60 60", 1, () => _world.End(wise));
            Check("14 7 1 64 64", 4, () => both = _world.Attach(owner, new Knack(["strength", "wits"], 4)));
            Check("10 3 1 60 60", 4, () => _world.End(both));
        }

        // Strength, wits, level, full life and the maximum of life, and how many of them were worked out for it.
        void Check(string expected, int workedOut, Action change)
        {
            change();
            _world.Step();
            long before = Count();
            Assert.AreEqual(expected, AskAll());
            Assert.AreEqual(workedOut, Count() - before);
        }

        string AskAll() => string.Join(' ', Get(hero, "strength"), Get(hero, "wits"), Get(hero, "level"), Get(hero, "full_life"), _world.View.GetMaximum(hero, _life));

        long Count() => _world.Profiler.Report().Parts.Where(static part => part.Name == "Explain").Sum(static part => part.Calls);
    }

    [TestMethod]
    public void OnlyASteadyRuleIsTrustedToContributeTheSame()
    {
        _hasSteadyKnacks = false;
        Assert.IsEmpty(Load(Content, Entities()));
        EntityId hero = Create();
        _world.Attach(hero, new Knack(["level"], 1));
        _world.Step();
        Assert.AreEqual(6, Get(hero, "level"));
        _hour = 2;
        Assert.AreEqual(8, Get(hero, "level"));

        (_hasSteadyKnacks, _hour) = (true, 0);
        Assert.IsEmpty(Load(Content, Entities()));
        hero = Create();
        _world.Attach(hero, new Knack(["level"], 1));
        _world.Step();
        Assert.AreEqual(6, Get(hero, "level"));
        _hour = 2;
        Assert.Contains("'level'", Assert.ThrowsExactly<QuestionException>(() => Get(hero, "level")).Message);
    }

    [TestMethod]
    public void NamedAttributesAreKnownAfterALoad()
    {
        Assert.IsEmpty(Load(Content, Entities()));
        EntityId hero = Create();
        _world.Attach(hero, new Knack(["level"], 1));
        _world.Step();

        World loaded = SaveAndLoad();

        Assert.AreEqual((6, 20), (_attributes.Get(loaded.View, hero, _attributes[new("level")]), _attributes.Get(loaded.View, hero, _attributes[new("burden")])));
    }

    [TestMethod]
    public void WhatIsAskedWhileAWorldIsLoadedIsNotKept()
    {
        double seen = 0;
        EquipmentLayout layout = new(new DefinitionId("human")) { Slots = new() { ["waist"] = new("belt") } };
        _layoutOf = (world, who) =>
        {
            seen = world.GetMaximum(who, _life);
            return layout;
        };
        Assert.IsEmpty(Load(Content, """[{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 } }]"""));
        EntityId hero = Create();
        _world.Create(new NewEntity { Item = new NewItem(hero, SlotSet.Of(0)), Rules = [Change("strength", "5")] });
        _world.Step();
        Assert.AreEqual(95, _world.View.GetMaximum(hero, _life));

        seen = 0;
        World loaded = SaveAndLoad();

        Assert.AreEqual(80, seen, "Before the item is there.");
        Assert.AreEqual((95, 15), (loaded.View.GetMaximum(hero, _life), _attributes.Get(loaded.View, hero, _attributes[new("strength")])));
    }

    [TestMethod]
    public void ARuleCannotReadAKeptValueThatItHasAskedToChange()
    {
        Assert.IsEmpty(Load(
            """[{ "id": "strength", "is": 1 }, { "id": "level", "is": 1 }, { "id": "full_life", "is": "holds(belt) ? 10 : 20" }]""", Entities()));
        EntityId hero = Create();
        List<EntityId> held = [];
        _world.View.FindHeld(hero, held);
        _world.ChecksKeptValues = false;
        Assert.AreEqual((10, 10), (Get(hero, "full_life"), _world.View.GetMaximum(hero, _life)));
        int refused = 0;
        _whenPutAway = world =>
        {
            Assert.ThrowsExactly<QuestionException>(() => _attributes.Get(world, hero, _attributes[new("full_life")]));
            Assert.ThrowsExactly<QuestionException>(() => world.GetMaximum(hero, _life));
            refused++;
        };

        _world.Attach(hero, new PutsAway(held[0]));
        _world.Step();

        Assert.AreEqual((1, 20, 20), (refused, Get(hero, "full_life"), _world.View.GetMaximum(hero, _life)));
    }

    [TestMethod]
    public void AMaximumIsThatOfWhomTheGameNamesNow()
    {
        Assert.IsEmpty(Load(Content, """[{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 } }, { "id": "mount", "attributes": { "full_life": 30 } }]"""));
        (EntityId rider, EntityId mount) = (Create(), _world.Create(_entities.Make(new DefinitionId("mount"))));
        _world.Step();
        _world.ChecksKeptValues = false;
        Assert.AreEqual(30, _world.View.GetMaximum(mount, _life));

        _whoseLife = who => who == mount ? rider : who;
        Assert.AreEqual(80, _world.View.GetMaximum(mount, _life));

        _whoseLife = static who => who;
        Assert.AreEqual(30, _world.View.GetMaximum(mount, _life));
    }

    [TestMethod]
    [DataRow(false, null, DisplayName = "the list as a whole")]
    [DataRow(true, null, DisplayName = "an entry is added")]
    [DataRow(false, "gem", DisplayName = "the part that is read")]
    public void AChangeOfAStateConcernsWhoeverHasReadAPartOfIt(bool adds, string? part)
    {
        Assert.IsEmpty(Load(
            """[{ "id": "strength", "is": 1 }, { "id": "level", "is": 1 }, { "id": "full_life", "is": 20 }]""",
            """
            [{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "rules": {
                "thanks": { "rule": "grateful" }, "tough": { "rule": "attributes:change", "of": "full_life", "add": 5, "while": "strength >= 2" } } }]
            """));
        EntityId hero = Create();
        _world.ChecksKeptValues = false;
        Assert.AreEqual((1, 20), (Get(hero, "strength"), _world.View.GetMaximum(hero, _life)));
        uint before = _world.View.GetRevision(hero, _schema.ChangeAspects.Values);

        _world.Request(_give, new GiveGifts(hero, [new("gem")], adds, part is null ? null : new DefinitionId(part)));
        _world.Step();

        Assert.AreEqual((2, 25), (Get(hero, "strength"), _world.View.GetMaximum(hero, _life)));
        Assert.AreNotEqual(before, _world.View.GetRevision(hero, _schema.ChangeAspects.Values));
    }

    private World SaveAndLoad()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream save = new();
        using (Utf8JsonWriter writer = new(save))
        {
            snapshot.Write(writer);
        }
        return World.Load(_schema, save.ToArray());
    }

    [TestMethod]
    public void ASteadyRuleThatIsUsedUpNoLongerCounts()
    {
        Assert.IsEmpty(Load(Content, """[{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 } }]"""));
        NewEntity made = _entities.Make(new DefinitionId("hero"), new NavigationPlace(default));
        EntityId hero = _world.Create(made with { States = [.. made.States, _life.WithValue(80)] });
        _world.Attach(hero, new Charm());
        _world.Step();

        _world.Request(_life.Harm, new Harm(hero, 1));
        _world.Step();

        Assert.AreSequenceEqual([15, 10], _told);
    }

    [TestMethod]
    [TestCategory("Slow")]
    public void KeptValuesAreAsThoseThatAreWorkedOutAnew()
    {
        Gen.UInt.Array[2000].Sample(numbers => PlayWithChanges(new Draws(numbers)), iter: 10, threads: 1, print: static _ => "draws");
    }

    // With more attributes than there are bits for what is read. Each reads only those before it.
    private void PlayWithChanges(Draws random)
    {
        const int Count = 70;
        Assert.AreEqual("", string.Join('\n', Load(
            $$"""[{ "id": "level", "is": 1 }, { "id": "strength", "is": 1 }, { "id": "full_life", "is": "10 + a_69" }, {{string.Join(", ", Enumerable.Range(0, Count).Select(index => $$"""{ "id": "a_{{index}}", "is": "{{SomeNumber(index)}}" }"""))}}]""",
            """
            [{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "belt", "worn": true }] }, { "id": "belt", "isItem": true, "takes": { "any": 1 } }]
            """)));
        EntityId group = _world.Create(new NewEntity { IsGroup = true });
        EntityId volume = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Sphere(3), Vector3.Zero) });
        EntityId[] heroes = [Create(), _world.Create(_entities.Make(new DefinitionId("hero"), new NavigationPlace(new(20, 0, 0))))];
        List<EntityId> belts = [];
        _world.View.FindHeld(heroes[0], belts);
        _world.Attach(heroes[0], new Member(group));
        EntityId[] owners = [.. heroes, belts[0], group, volume, _world.Entity];
        List<EntityId> uses = [];
        for (int step = 0; step < 60; step++)
        {
            EntityId hero = heroes[random.Next(2)];
            switch (random.Next(6))
            {
                case 0:
                    _world.SetFact(new SetFact(_names["war"], random.Next(2)));
                    break;
                case 1:
                    _world.SetFact(new SetFact(_names["mood"], random.Next(4), hero));
                    break;
                case 2 when uses.Count > 0:
                    int ending = random.Next(uses.Count);
                    _world.End(uses[ending]);
                    uses.RemoveAt(ending);
                    break;
                case 3:
                    _world.PutBodies([new BodyPlacement(hero, new NavigationPlace(new(random.Next(2) * 20, 0, 0)))]);
                    break;
                default:
                    int of = random.Next(Count);
                    uses.Add(_world.Attach(owners[random.Next(owners.Length)], Change($"a_{of}", SomeNumber(of))));
                    break;
            }
            _world.Step();
            // One that differs from what is worked out anew throws.
            _world.ChecksKeptValues = random.Next(2) == 0;
            foreach (EntityId who in heroes)
            {
                foreach (AttributeDefinition attribute in _attributes.All)
                {
                    _attributes.Get(_world.View, who, attribute);
                }
            }
        }

        string SomeNumber(int before) => random.Next(before == 0 ? 3 : 6) switch
        {
            0 => "1",
            1 => "(war ? 2 : 1)",
            2 => "owner.mood",
            3 => $"base(a_{random.Next(before)}) + 1",
            _ => $"a_{random.Next(before)} + 1",
        };
    }

    private AttributeChange Change(string of, string add) => new(new DefinitionReference<AttributeDefinition>(_attributes[new(of)])) { Add = _names.Read(add) };

    [TestMethod]
    [DataRow("\"level\": \"full_life\"", "", "$[0].attributes.level", "base(level), base(full_life), base(strength), base(level)")]
    [DataRow("", "\"x\": { \"rule\": \"attributes:change\", \"of\": \"level\", \"add\": \"burden + strength\" }", "$[0].is", "base(...)")]
    [DataRow("\"level\": { \"is\": 3, \"must\": 1 }", "", "$[0].attributes.level", "'must'")]
    [DataRow("\"lvl\": 3", "", "$[0].attributes.lvl", "no attribute 'lvl'")]
    [DataRow("\"Strength\": \"level\", \"Level\": \"strength\"", "", "$[0].attributes.Strength", "base(strength), base(level), base(strength)")]
    [DataRow("\"lvl \": \"level\", \"strength\": \"level * 2\"", "", "$[0].attributes", "no attribute 'lvl '")]
    [DataRow("\"level\": \"target.level\"", "", "$[0].attributes.level", "owner alone")]
    [DataRow("", "\"x\": { \"rule\": \"attributes:change\", \"of\": \"level\", \"add\": \"target.level\" }", "$[0].rules.x", "owner alone")]
    [DataRow("", "\"x\": { \"rule\": \"attributes:change\", \"of\": \"lvl\", \"add\": 1 }", "$[0].rules.x.of", "'lvl'")]
    public void WhatIsWrongIsFoundWhenLoading(string attributes, string rules, string path, string message)
    {
        string[] problems = Load(Content, Entities(rules, attributes));

        Assert.Contains(problem => problem.Contains(path) && problem.Contains(message), problems, string.Join('\n', problems));
    }

    [TestMethod]
    public void NumberAndObjectOfAnAttributeAreLaidOverEachOther()
    {
        Assert.IsEmpty(Load(Content, """
            [
              { "id": "number", "attributes": { "Level": 14 } },
              { "id": "hero", "inherits": "number", "attributes": { "Level": { "most": 20 } } },
              { "id": "capped", "attributes": { "level": { "most": 3 } } },
              { "id": "below_capped", "inherits": "capped", "attributes": { "level": 10 } }
            ]
            """));
        EntityId belowCapped = _world.Create(_entities.Make(new DefinitionId("below_capped")));

        Assert.AreEqual((14, 3), (Get(Create(), "level"), Get(belowCapped, "level")));
    }

    [TestMethod]
    public void InheritedFaultIsReportedOnceWhereItWasWritten()
    {
        Assert.AreEqual("1 $[0].rules.x", Assert.ContainsSingle(LoadProblems("""
            [ { "id": "hero", "rules": { "x": { "rule": "attributes:change", "of": "level", "add": "target.level" } } },
              { "id": "child", "inherits": "hero" } ]
            """).Select(static problem => $"{problem.Line} {problem.JsonPath}")));
    }

    [TestMethod]
    public void GivenValueStandsForTheBase()
    {
        Assert.IsEmpty(Load(Content, Entities()));
        EntityId hero = Create();
        List<EntityId> held = [];
        _world.View.FindHeld(hero, held);
        // (10 + 5) * 1.5 is more than 5 * 4.
        Assert.AreEqual(20, Get(hero, "strength"));

        AsIf given = new() { Values = [new(hero, new("level"), 6), new(hero, new("strength"), 8)] };
        Assert.AreEqual("21 113 16", _world.View.AsIf(given, AskAll));
        Assert.AreEqual("8 74 16", _world.View.AsIf(given with { Moves = [new(held[0], hero, hero)] }, AskAll));
        Assert.AreEqual("20 110 20", AskAll(_world.View));
        Assert.ThrowsExactly<ArgumentException>(() => _world.View.AsIf(new AsIf { Values = [new(hero, new("strenght"), 6)] }, AskAll));

        string AskAll(WorldView world) =>
            string.Join(' ', _attributes.Get(world, hero, _attributes[new("strength")]), world.GetMaximum(hero, _life), Get(hero, "burden"));
    }

    [TestMethod]
    public void AttributesAnswerQuestionsOfTheEngine()
    {
        Assert.IsEmpty(Load(Content, Entities()));
        EntityId hero = Create();
        Assert.AreEqual(Get(hero, "full_life"), _world.View.GetMaximum(hero, _life));
        Assert.AreEqual(10, _world.View.Get(_movement.Speed, new MoveSpeed(hero, default, 2)));

        _fullLife = "vigor";
        Assert.Contains("needs an attribute 'vigor'", Assert.ContainsSingle(Load(Content, Entities())));
    }

    [TestMethod]
    public void AttributeThatAnswersForResistanceLeavesTheRulesOfTheAttackerIn()
    {
        Assert.IsEmpty(Load(Content, Entities()));
        NewEntity made = _entities.Make(new DefinitionId("hero"), new NavigationPlace(default));
        EntityId hero = _world.Create(made with { States = [.. made.States, _life.WithValue(80)] });
        EntityId foe = Create();
        _world.Attach(foe, new Piercing(0.3));
        double lost = 0;
        _world.Events.Listen<Struck>(struck => lost = struck.Event.Outcome.LifeLost);

        _world.Request(_life.Strike, new Strike(hero, foe, new BlowNumbers([new HarmRange(new("slash"), 10, 10)])));
        _world.Step();
        _world.Events.Deliver();

        Assert.AreEqual(8, lost, 0.001);
    }

    [TestMethod]
    public void ValueIsExplainedByWhatContributesInTheOrderInWhichItCounts()
    {
        Assert.IsEmpty(Load(Content, Entities(rules: "\"blessed\": { \"rule\": \"attributes:change\", \"of\": \"strength\", \"add\": 1 }")));
        EntityId hero = Create();
        List<EntityId> belt = [];
        _world.View.FindHeld(hero, belt);
        List<Contribution> found = [default];

        Explanation now = _attributes.Explain(_world.View, hero, _attributes[new("strength")], found);

        Assert.AreEqual(new Explanation(10, 20), now);
        Assert.AreSequenceEqual(
            [(ContributionStage.Add, 1, hero), (ContributionStage.Add, 5, belt[0]), (ContributionStage.Scale, 0.5, belt[0])],
            found.Select(static one => (one.Stage, one.Amount, one.Owner)));

        Explanation without = _world.View.AsIf(
            new AsIf { Moves = [new(belt[0], hero, hero)] }, world => _attributes.Explain(world, hero, _attributes[new("strength")], found));
        Assert.AreEqual((new Explanation(10, 11), 1), (without, found.Count));
        Assert.AreEqual(20, Get(hero, "strength"));
    }

    [TestMethod]
    [DataRow("full_life", false)]
    [DataRow("burden", true)]
    public void StartSaysWhichAttributesItReads(string id, bool isBase)
    {
        Assert.IsEmpty(Load(Content, Entities()));
        EntityId hero = Create();

        Assert.AreSequenceEqual(
            [(new DefinitionId("strength"), isBase)],
            _attributes.FindRead(_world.View, hero, _attributes[new(id)]).Select(static read => (read.Attribute.Id, read.IsBase)));
    }

    [TestMethod]
    [DataRow("not", "no name")]
    [DataRow("mood", "mood")]
    public void NameOfAnAttributeMustBeFree(string id, string message)
    {
        string[] problems = Load(Content.TrimEnd()[..^1] + $$""", { "id": "{{id}}", "is": 1 }]""", Entities());

        Assert.Contains(problem => problem.Contains(message), problems, string.Join('\n', problems));
    }
}
