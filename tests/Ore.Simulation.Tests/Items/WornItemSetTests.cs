// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Items;

/// <summary>Whoever wears some pieces of an item set has the rules of its steps, in thought as in truth.</summary>
[TestClass]
public sealed class WornItemSetTests
{
    private const string Entities = """
        [{ "id": "hero", "amounts": ["life"], "equipment": "human", "holds": [{ "item": "bracer" }, { "item": "bracer" }, { "item": "axe" }, { "item": "coat" }, { "item": "bow" }, { "item": "ring" }, { "item": "fine_bracer" }, { "item": "fine_coat" }] },
         { "id": "piece", "isItem": true, "itemSet": "wolf" },
         { "id": "bracer", "inherits": "piece", "takes": { "arm": 1 }, "rules": { "own": { "rule": "attributes:change", "of": "strength", "add": 1 } } },
         { "id": "coat", "inherits": "piece", "setPiece": "body", "takes": { "chest": 1 }, "needs": [{ "if": "strength >= 1000", "reason": "weak" }],
           "rules": { "own": { "rule": "attributes:change", "of": "max_life", "add": 500 } } },
         { "id": "axe", "inherits": "piece", "takes": { "hand": 1 }, "rules": { "own": { "rule": "attributes:change", "of": "armour", "add": 3 } } },
         { "id": "fine_bracer", "inherits": "bracer", "setPiece": "bracer" },
         { "id": "fine_coat", "inherits": "coat" },
         { "id": "fine_axe", "inherits": "axe", "setPiece": "axe" },
         { "id": "bow", "isItem": true, "takes": { "hand": 1 }, "rules": { "own": { "rule": "attributes:change", "of": "armour", "add": 1 } } },
         { "id": "charm", "isItem": true, "takes": { "finger": 1 }, "needs": [{ "if": "strength >= 15", "reason": "weak" }] },
         { "id": "ring", "isItem": true, "takes": { "finger": 1 }, "needs": [{ "if": "strength >= 15", "reason": "weak" }],
           "rules": { "own": { "rule": "attributes:change", "of": "max_life", "add": 7 } } }]
        """;

    private const string Sets = """
        [{ "id": "wolf", "steps": [
            { "pieces": 2, "gives": { "armour": { "rule": "attributes:change", "of": "armour", "add": 10 }, "strength": { "rule": "attributes:change", "of": "strength", "add": 5 } } },
            { "pieces": { "least": 3 }, "gives": { "armour": { "rule": "attributes:change", "of": "armour", "add": 25 } } },
            { "pieces": { "least": 2 }, "gives": { "life": { "rule": "attributes:change", "of": "max_life", "add": 20 }, "hum": { "rule": "test:hum" },
              "strong": { "rule": "attributes:change", "of": "max_life", "add": 100, "while": "strength >= 15" } } }] }]
        """;

    private static readonly DefinitionId Wolf = new("wolf");

    private sealed record Hum : RuleParameters;

    private enum HumTimer
    {
        Beat,
    }

    private sealed class HumRule(List<string> told, ConditionKind body) : Rule<Hum>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<FellAsleep>, IReactToTimer<HumTimer>
    {
        private readonly List<string> _told = told;
        private readonly ConditionKind _body = body;

        protected internal override bool IsLasting(Hum parameters) => true;

        protected internal override IEnumerable<Claim> GetClaims(Hum parameters, EntityId owner) => [_body.On(owner)];

        public void React(RuleContext rule, in Attached happened)
        {
            _told.Add("begins");
            rule.StartTimer(HumTimer.Beat, 1, repeat: true);
        }

        public void React(RuleContext rule, in Awoke happened) => _told.Add("awake");

        public void React(RuleContext rule, in FellAsleep happened) => _told.Add("asleep");

        public void ReactToTimer(RuleContext rule, HumTimer timer, int times) => _told.Add("beat");
    }

    private sealed record Curse : RuleParameters;

    private sealed class CurseRule(List<string> told, ConditionKind marked) : Rule<Curse>, IContribute<FullLife>, IReactTo<LifeChanged>
    {
        private readonly List<string> _told = told;
        private readonly ConditionKind _marked = marked;

        protected internal override SleepReasons GetStaysAwakeWhile(Curse parameters) => SleepReasons.NotInUse;

        protected internal override IEnumerable<Claim> GetClaims(Curse parameters, EntityId owner) => [_marked.On(owner)];

        public void Contribute(RuleAnswer rule, in FullLife question, Role role, Contributions to) => to.Add(1000);

        public void React(RuleContext rule, in LifeChanged happened) => _told.Add("heard");
    }

    private readonly List<string> _told = [];
    private EntityDefinitions _entities = null!;
    private Equipment _equipment = null!;
    private GameAttributes _attributes = null!;
    private Life _life = null!;
    private ItemModifiers _modifiers = null!;
    private ItemSets _sets = null!;
    private ConditionKind _marked = null!;
    private ConditionKind _body = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private EntityId _hero;

    private IReadOnlyList<ContentProblem> Load(string sets = Sets, string entities = Entities)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 100 }, { "id": "strength", "is": 9 }, { "id": "armour", "is": 0 }]""",
            ["equipment/all.json"] = """
                [{ "id": "human", "slots": { "main_hand": "hand", "other_hand": "hand", "left_arm": "arm", "right_arm": "arm", "on_chest": "chest", "ring_finger": "finger" }, "sets": [["main_hand"], ["other_hand"]] }]
                """,
            ["entities/all.json"] = entities,
            ["item_sets/all.json"] = sets,
            ["modifiers/all.json"] = """
                [{ "id": "sturdy", "slot": "prefix", "gives": { "armour": { "rule": "attributes:change", "of": "armour", "add": 2 } } },
                 { "id": "humming", "slot": "suffix", "gives": { "hum": { "rule": "test:hum" } } }]
                """,
        });
        _attributes = setup.AddAttributes();
        _life = setup.Rules.AddLife(_attributes.AsValue<FullLife>("max_life", static question => question.Of));
        setup.Rules.AddItems(new ItemOptions());
        _marked = setup.Rules.AddClaim("marked");
        _body = setup.Rules.AddClaim("body", new ClaimOptions { IsExclusive = true });
        setup.Rules.AddRule("test:hum", 1, new HumRule(_told, _body));
        setup.Rules.AddRule("test:curse", 1, new CurseRule(_told, _marked));
        _entities = setup.AddEntities();
        _equipment = setup.AddEquipment(_entities);
        _modifiers = setup.AddModifiers();
        _sets = setup.AddItemSets();
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return problems;
        }
        _schema = schema;
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true, ChecksKeptValues = true };
        _hero = _world.Create(_entities.Make(new DefinitionId("hero")) with { Name = new("hero") });
        _world.Step();
        return problems;
    }

    private void Begin()
    {
        IReadOnlyList<ContentProblem> problems = Load();
        Assert.IsEmpty(problems, string.Join('\n', problems));
    }

    private List<EntityId> Items
    {
        get
        {
            List<EntityId> held = [];
            _world.View.FindHeld(_hero, held);
            return held;
        }
    }

    private EntityId Item(string kind, int index = 0) => Items.Where(item => _entities.TryGet(_world.View, item, out EntityDefinition? definition) && definition.Id.Value == kind).ElementAt(index);

    // Puts something on that is carried, and takes off what is worn.
    private List<ItemMove> PlanToggle(EntityId item, string? slot = null)
    {
        if (!_world.View.GetSlots(item).IsEmpty)
        {
            return [new ItemMove(item, _hero, _hero)];
        }
        List<ItemMove> moves = [];
        Assert.IsNull(slot is null ? _equipment.Plan(_world.View, _hero, item, moves) : _equipment.Plan(_world.View, _hero, item, moves, slot));
        return moves;
    }

    private void Toggle(EntityId item, string? slot = null)
    {
        _world.MoveItems(new MoveItems(PlanToggle(item, slot)));
        _world.Step();
    }

    private string Numbers(WorldView view) =>
        $"{ItemSets.CountWorn(view, _hero, Wolf)} pieces, " + string.Join(", ", _attributes.All.Select(one => $"{one.Id} {_attributes.Get(view, _hero, one)}"));

    private string NumbersNow => Numbers(_world.View);

    [TestMethod]
    public void WhatIsWornInThoughtHasTheNumbersOfWhatIsWornInTruth()
    {
        Begin();
        HashSet<string> seen = [];
        foreach (EntityId first in Items)
        {
            foreach (EntityId second in Items)
            {
                Compare(first);
                Compare(second);
                Choose();
                Compare(first);
                Choose();
            }
        }
        Assert.IsTrue(seen.Any(static numbers => numbers.StartsWith("3 pieces", StringComparison.Ordinal)), string.Join('\n', seen));

        void Compare(EntityId item)
        {
            AssertSame(new AsIf { Moves = PlanToggle(item) }, () => Toggle(item));
        }

        void Choose()
        {
            int other = 1 - _world.View.GetChosenSet(_hero);
            AssertSame(new AsIf { Sets = [new GivenSet(_hero, other)] }, () => ChooseSet(other));
        }

        void AssertSame(AsIf what, Action happens)
        {
            string before = NumbersNow;
            string thought = _world.View.AsIf(what, Numbers);
            Assert.AreEqual(before, NumbersNow);
            happens();
            Assert.AreEqual(thought, NumbersNow, $"It was {before}.");
            seen.Add(thought);
        }
    }

    private void ChooseSet(int number)
    {
        _world.ChooseSet(new ChooseSet(_hero, number));
        _world.Step();
    }

    [TestMethod]
    public void AStepTakesThePlaceOfAnotherOrAddsToItAndTheSamePieceCountsOnce()
    {
        Begin();
        Assert.AreEqual("0 pieces, armour 0, max_life 100, strength 9", NumbersNow);
        Toggle(Item("ring"));
        Toggle(Item("bracer"));
        Assert.AreEqual("1 pieces, armour 0, max_life 100, strength 10", NumbersNow);

        // The need of the coat fails, and it counts all the same. The set lets the need of the ring hold.
        Toggle(Item("coat"));
        Assert.AreEqual("2 pieces, armour 10, max_life 227, strength 15", NumbersNow);

        // It counts also in the set of weapons that is not chosen.
        Toggle(Item("axe"), "other_hand");
        Assert.AreEqual("3 pieces, armour 25, max_life 120, strength 10", NumbersNow);

        Toggle(Item("axe"));
        Toggle(Item("coat"));
        Toggle(Item("bracer", 1));
        Assert.AreEqual("1 pieces, armour 0, max_life 100, strength 11", NumbersNow);
    }

    [TestMethod]
    public void ItemsWithTheSameSetPieceAreOnePiece()
    {
        Begin();
        Assert.AreSequenceEqual(
            ["axe: axe, fine_axe", "body: coat, fine_coat", "bracer: bracer, fine_bracer"],
            _sets.GetPieces(Wolf).Select(static piece => $"{piece.Name}: {string.Join(", ", piece.Items.Select(static item => item.Id))}"));
        Toggle(Item("bracer"));
        string thought = _world.View.AsIf(new AsIf { Moves = PlanToggle(Item("fine_bracer")) }, Numbers);

        Toggle(Item("fine_bracer"));

        Assert.AreEqual(2, Items.Count(item => !_world.View.GetSlots(item).IsEmpty));
        Assert.AreEqual("1 pieces, armour 0, max_life 100, strength 11", NumbersNow);
        Assert.AreEqual(thought, NumbersNow);
    }

    [TestMethod]
    public void TheRulesGoOnWhenAPieceIsChangedForAnotherVersionOfIt()
    {
        Begin();
        Toggle(Item("axe"));
        Toggle(Item("coat"));
        AssertTold("begins");
        _world.Request(_life.SetLife, new SetLife(_hero, 120));
        _world.Step();
        string worn = NumbersNow;

        Toggle(Item("fine_coat"));

        Assert.IsTrue(_world.View.GetSlots(Item("coat")).IsEmpty);
        Assert.IsFalse(_world.View.GetSlots(Item("fine_coat")).IsEmpty);
        Assert.AreEqual(worn, NumbersNow);
        Assert.AreEqual((120, 120), (_world.View.GetMaximum(_hero, _life), _world.View.Get(_hero, _life.State)));
        AssertTold();
    }

    [TestMethod]
    public void TheRulesGoOnUntilThePieceThatCarriesThemIsTakenOff()
    {
        Begin();
        Toggle(Item("axe"));
        Toggle(Item("coat"));
        AssertTold("begins");

        // The older bracer is put on, the axe that carries them is no longer in use and is again, and another piece is taken off.
        Toggle(Item("bracer"));
        ChooseSet(1);
        ChooseSet(0);
        Toggle(Item("coat"));
        Toggle(Item("coat"));
        _world = World.Load(_schema, Save());
        Assert.IsTrue(_world.View.TryFind(new("hero"), out _hero));
        _world.Step();
        AssertTold();
        for (int step = 0; step < 4; step++)
        {
            _world.Step();
        }
        AssertTold("beat");

        // The life that they give is not lost in between.
        _world.Request(_life.SetLife, new SetLife(_hero, 120));
        _world.Step();
        Toggle(Item("axe"));
        Assert.AreEqual(120, _world.View.Get(_hero, _life.State));
        AssertTold("asleep", "begins");
    }

    [TestMethod]
    public void TheRulesSleepWhileTheWearerIsDeadAndEndWithAPieceThatIsLost()
    {
        Begin();
        Toggle(Item("coat"));
        Toggle(Item("bracer"));
        AssertTold("begins");
        string worn = NumbersNow;

        _world.Request(_life.Kill, new Kill(_hero));
        _world.Step();
        AssertTold("asleep");
        _world.Request(_life.Revive, new Revive(_hero, 50));
        _world.Step();
        AssertTold("awake");
        Assert.AreEqual(worn, NumbersNow);

        _world.Remove(Item("coat"));
        _world.Step();
        Assert.AreEqual("1 pieces, armour 0, max_life 100, strength 10", NumbersNow);
    }

    [TestMethod]
    public void TheRulesGoOnWhenTheModifiersOfThePieceThatCarriesThemChange()
    {
        Begin();
        Toggle(Item("axe"));
        Toggle(Item("bracer"));
        AssertTold("begins");

        ChangeMadeItem change = new(Item("axe"), new MadeItem(1, Rarity: null, [new PickedModifier(new("sturdy"), new Dictionary<string, float>())]));
        Assert.IsTrue(_world.TryRequest(_modifiers.Change, change, out _, out Refusal? refusal), refusal?.Reason);
        _world.Step();

        Assert.AreEqual("2 pieces, armour 15, max_life 220, strength 15", NumbersNow);
        AssertTold();

        // They go on for whoever is made after a record of the wearer, although another piece is older.
        _hero = _world.Create(_entities.Make(_entities.TakeRecord(_world.View, _hero)) with { Name = null });
        _world.Step();
        Assert.AreEqual("2 pieces, armour 15, max_life 220, strength 15", NumbersNow);
        AssertTold("awake");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void LifeIsNotCutWhenANewPieceTakesThePlaceOfTheCarrier(bool removes)
    {
        Begin();
        EntityId carrier = Item("bracer");
        Toggle(carrier);
        Toggle(Item("axe"));
        _world.Request(_life.SetLife, new SetLife(_hero, 220));
        _world.Step();
        Assert.AreEqual((220, 220), (_world.View.GetMaximum(_hero, _life), _world.View.Get(_hero, _life.State)));

        _world.Create(_entities.Make(new DefinitionId("bracer")) with { Item = new NewItem(_hero, _equipment.SlotsOf("right_arm")) });
        if (removes)
        {
            _world.Remove(carrier);
        }
        else
        {
            _world.MoveItems(new MoveItems([new ItemMove(carrier, _hero, _hero)]));
        }
        _world.Step();

        Assert.AreEqual((220, 220), (_world.View.GetMaximum(_hero, _life), _world.View.Get(_hero, _life.State)));
    }

    [TestMethod]
    public void WhoeverPutsOnWhatIsNewCanBeHealedInTheSameStep()
    {
        Begin();

        _world.Create(_entities.Make(new DefinitionId("bracer")) with { Item = new NewItem(_hero, _equipment.SlotsOf("left_arm")) });
        _world.Create(_entities.Make(new DefinitionId("axe")) with { Item = new NewItem(_hero, _equipment.SlotsOf("main_hand")) });
        _world.Request(_life.Heal, new Heal(_hero, 500));
        _world.Step();

        Assert.AreEqual((220, 220), (_world.View.GetMaximum(_hero, _life), _world.View.Get(_hero, _life.State)));
    }

    [TestMethod]
    public void APieceThatCarriedTheRulesBeforeDoesNotTakeThemBack()
    {
        Begin();
        Toggle(Item("bracer"));
        Toggle(Item("axe"));
        Toggle(Item("coat"));
        AssertTold("begins");
        Toggle(Item("bracer"));
        AssertTold("asleep", "begins");

        Toggle(Item("bracer"));

        AssertTold();
        Assert.IsTrue(_world.View.Has(_hero, _body));
    }

    [TestMethod]
    public void APieceCarriesTheRulesAlsoWhileTheirConditionFails()
    {
        IReadOnlyList<ContentProblem> problems =
            Load("""[{ "id": "wolf", "steps": [{ "pieces": { "least": 2 }, "gives": { "hum": { "rule": "test:hum", "while": "strength >= 10" } } }] }]""");
        Assert.IsEmpty(problems, string.Join('\n', problems));
        Toggle(Item("coat"));
        Toggle(Item("bracer"));
        AssertTold("begins");
        Toggle(Item("bracer"));
        AssertTold("asleep");
        Toggle(Item("axe"));

        Toggle(Item("bracer"));

        AssertTold("awake");
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("""
        "itemSet": "wolf",
        """)]
    public void TheOwnRulesOfAPieceThatIsNotInUseDoNotActForItsWearer(string itemSet)
    {
        IReadOnlyList<ContentProblem> problems = Load("""[{ "id": "wolf" }]""", $$"""
            [{ "id": "hero", "amounts": ["life"], "equipment": "human", "holds": [{ "item": "blade" }] },
             { "id": "blade", "isItem": true, {{itemSet}} "takes": { "hand": 1 }, "rules": { "curse": { "rule": "test:curse" } } }]
            """);
        Assert.IsEmpty(problems, string.Join('\n', problems));
        Toggle(Item("blade"), "other_hand");

        _world.Request(_life.SetLife, new SetLife(_hero, 50));
        _world.Step();

        AssertTold();
        Assert.AreEqual(100, _world.View.GetMaximum(_hero, _life));
        Assert.IsFalse(_world.View.Has(_hero, _marked));
        ChooseSet(1);
        Assert.AreEqual(1100, _world.View.GetMaximum(_hero, _life));
        Assert.IsTrue(_world.View.Has(_hero, _marked));
    }

    [TestMethod]
    public void APieceThatGoesFromOneWearerToAnotherCountsForTheOther()
    {
        Begin();
        Toggle(Item("axe"));
        Toggle(Item("coat"));
        (EntityId giver, EntityId axe) = (_hero, Item("axe"));
        _hero = _world.Create(_entities.Make(new DefinitionId("hero")));
        _world.Step();
        Toggle(Item("bracer"));
        AssertTold("begins");
        ItemMove[] moves = [new ItemMove(axe, giver, _hero) { Slots = _equipment.SlotsOf("other_hand") }];
        string thought = _world.View.AsIf(new AsIf { Moves = moves }, Numbers);

        _world.MoveItems(new MoveItems(moves));
        _world.Step();

        Assert.AreEqual("2 pieces, armour 10, max_life 220, strength 15", NumbersNow);
        Assert.AreEqual(thought, NumbersNow);
        AssertTold("asleep", "begins");
        _hero = giver;
        Assert.AreEqual("1 pieces, armour 0, max_life 100, strength 9", NumbersNow);
    }

    [TestMethod]
    [DataRow("""{ "pieces": { "least": 0, "most": 2 } }""", "steps[0].pieces")]
    [DataRow("""{ "pieces": 4 }""", "steps[0].pieces")]
    [DataRow("""{ "pieces": 2, "gives": { "burns": { "rule": "ore:weapon-harm", "least": 1 } } }""", "steps[0].gives.burns")]
    public void AWrongStepIsAProblemAtItsPlace(string step, string path) =>
        Assert.EndsWith(path, Assert.ContainsSingle(Load($$"""[{ "id": "wolf", "steps": [{{step}}] }]""")).JsonPath);

    [TestMethod]
    public void AnItemWithoutASetIsNoPiece() =>
        Assert.AreEqual("$[0].setPiece", Assert.ContainsSingle(Load("[]", """[{ "id": "helmet", "isItem": true, "takes": { "chest": 1 }, "setPiece": "helmet" }]""")).JsonPath);

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ARuleOfAModifierThatAddsToNothingActsOnceItsItemDoes(bool isMadeWhileWorn)
    {
        Begin();
        MadeItem humming = new(1, Rarity: null, [new PickedModifier(new("humming"), new Dictionary<string, float>())]);
        NewEntity plain = _entities.Make(new DefinitionId("charm"));
        NewEntity charm = isMadeWhileWorn ? plain : _modifiers.Make(_entities, _entities.Find(new("charm"))!, humming);
        EntityId item = _world.Create(charm with { Item = new NewItem(_hero) });
        _world.Step();

        Toggle(item);
        if (isMadeWhileWorn)
        {
            Assert.IsTrue(_world.TryRequest(_modifiers.Change, new ChangeMadeItem(item, humming), out _, out Refusal? refusal), refusal?.Reason);
        }
        AssertTold();
        _world.Attach(_hero, new AttributeChange(new DefinitionReference<AttributeDefinition>(_attributes[new("strength")])) { Add = Formula.FromNumber(10) });
        _world.Step();

        AssertTold("begins");
    }

    private byte[] Save()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }
}
