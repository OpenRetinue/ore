// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using GameAbilities = Ore.Simulation.Abilities.Abilities;

namespace Ore.Simulation.Tests.Items;

[TestClass]
public sealed class EquipmentTests
{
    private const string Human = """
        { "id": "human",
          "slots": { "main_hand": "hand", "off_hand": "hand", "reserve_main": "hand", "reserve_off": "hand", "ring_left": "finger", "ring_right": "finger", "page": "book" },
          "sets": [["main_hand", "off_hand"], ["reserve_main", "reserve_off"]] }
        """;

    private const string FourArmed = """
        , { "id": "four_armed", "inherits": "human", "slots": { "third_hand": "hand", "fourth_hand": "hand" }, "sets": [["main_hand", "off_hand", "third_hand", "fourth_hand"]] }
        """;

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed class Room(int most) : ItemRoom
    {
        private readonly int _most = most;

        // What is worn takes no room.
        protected internal override Refusal? Find(in RoomChange change, ItemPlacing placing)
        {
            int carried = 0;
            foreach (HeldItem held in change.After)
            {
                carried += held.Slots.IsEmpty ? held.Count : 0;
            }
            return carried > _most ? new Refusal("it is full") : null;
        }
    }

    private readonly List<ItemMove> _moves = [];
    private GameAbilities _abilities = null!;
    private Equipment _equipment = null!;
    private EntityDefinitions _entities = null!;
    private Life _life = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private int _room = 99;
    private Func<EntityId, SlotSet, Refusal?>? _refuses;

    private string[] Load(string human = Human, string hero = "", string more = "")
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = """[{ "id": "spark", "targets": "self", "leaves": { "attach": { "rule": "ore:invulnerable" }, "seconds": 1 } }]""",
            ["equipment/all.json"] = $$"""
                [{{human}}{{(human == Human ? FourArmed : "")}},
                 { "id": "spell_book", "slots": { "first": "ability", "second": "ability" } }]
                """,
            ["entities/all.json"] = $$"""
                [{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human"{{hero}} },
                 { "id": "goro", "body": { "radius": 0.4, "height": 1.8 }{{(human == Human ? ", \"equipment\": \"four_armed\"" : "")}} },
                 { "id": "wolf", "body": { "radius": 0.4, "height": 1.8 } },
                 { "id": "sword", "isItem": true, "takes": { "hand": 1 } }, { "id": "halberd", "isItem": true, "takes": { "hand": 2 } },
                 { "id": "shield", "isItem": true, "takes": { "off_hand": 1 } }, { "id": "ring", "isItem": true, "takes": { "finger": 1 } }, { "id": "stone", "isItem": true, "stack": 5 }, { "id": "arrow", "isItem": true, "takes": { "hand": 1 }, "stack": 20 },
                 { "id": "book", "isItem": true, "equipment": "spell_book", "takes": { "book": 1 } },
                 { "id": "rune", "isItem": true, "takes": { "ability": 1 }, "rules": { "known": { "rule": "abilities:known", "abilities": ["spark"] } } }{{more}}]
                """,
        });
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddItems(new ItemOptions { RoomOf = (_, _) => new Room(_room), CanWear = (_, _, item, slots) => _refuses?.Invoke(item, slots) });
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddMovement(new MovementOptions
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
        _life = rules.AddLife(new Hundred());
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        _equipment = setup.AddEquipment(_entities);
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }),
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
        });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _schema = schema;
        _world ??= new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        return [];
    }

    [TestMethod]
    public void AnItemGoesWhereItFitsAndWhatIsInTheWayComesOff()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        (EntityId sword, EntityId second, EntityId third, EntityId halberd, EntityId shield) = (Give("sword", hero), Give("sword", hero), Give("sword", hero), Give("halberd", hero), Give("shield", hero));

        Assert.AreEqual("main_hand", Wear(sword, hero));
        Assert.AreEqual("off_hand", Wear(second, hero));
        // The other set is free, so nothing comes off. Both hands of one set are needed.
        Assert.AreEqual("reserve_main reserve_off", Wear(halberd, hero));
        // Now all hands are full, and the first of them gives way.
        Assert.AreEqual("main_hand", Wear(third, hero));
        Assert.AreEqual("", Slots(sword));
        // By its name, a slot is the only one.
        Assert.AreEqual("off_hand", Wear(shield, hero));
        Assert.AreEqual("", Slots(second));

        Assert.IsNull(_equipment.Plan(_world.View, hero, sword, _moves, ["reserve_off"]));
        Assert.AreSequenceEqual([sword, halberd], _moves.Select(static move => move.Item));
        Assert.AreEqual("reserve_off", string.Join(' ', _equipment.NamesOf(_moves[0].Slots)));
        Assert.AreEqual(ItemRefusals.DoesNotFit, _equipment.Plan(_world.View, hero, shield, _moves, ["ring_left"])?.Kind);
    }

    [TestMethod]
    public void TheSetInHandComesFirst()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        (EntityId sword, EntityId second, EntityId third, EntityId halberd) = (Give("sword", hero), Give("sword", hero), Give("sword", hero), Give("halberd", hero));
        _world.ChooseSet(new ChooseSet(hero, 1));
        _world.Step();

        Assert.AreEqual("reserve_main reserve_off main_hand", $"{Wear(sword, hero)} {Wear(second, hero)} {Wear(third, hero)}");
        // Fewer would come off in the other set.
        Assert.AreEqual("reserve_main reserve_off", Wear(halberd, hero));
        Assert.AreEqual("main_hand", Slots(third));
    }

    [TestMethod]
    public void ALayoutSaysWhichSlotIsTakenWhenNobodyNamesOne()
    {
        string human = Human.Replace("\"sets\"", """ "fills": { "hand": "first", "finger": "free_or_last" }, "sets" """, StringComparison.Ordinal);
        Assert.IsEmpty(Load(human, hero: """, "holds": [{ "item": "sword", "worn": true }, { "item": "sword", "worn": true }]"""));
        EntityId hero = Create("hero");
        // What a definition gives goes to the first free slots.
        Assert.AreEqual("1 main_hand, 1 off_hand", Piles(hero));

        EntityId sword = Give("sword", hero);
        Assert.AreEqual("main_hand", Wear(sword, hero));
        Assert.AreEqual("1, 1 off_hand, 1 main_hand", Piles(hero));

        (EntityId left, EntityId right, EntityId third) = (Give("ring", hero), Give("ring", hero), Give("ring", hero));
        Assert.AreEqual("ring_left ring_right ring_right", $"{Wear(left, hero)} {Wear(right, hero)} {Wear(third, hero)}");
        Assert.AreEqual("", Slots(right));

        // Nothing is pushed out of the slots of an item.
        EntityId book = Give("book", hero);
        Assert.AreEqual("first second", $"{Wear(Give("rune", hero), book)} {Wear(Give("rune", hero), book)}");
        Assert.AreEqual(ItemRefusals.SlotTaken, Check(new(Give("rune", hero), hero, book) { Wear = true }));
    }

    [TestMethod]
    public void TheNamesOfASetAreMadeOnceItsSlotsHaveThem()
    {
        SlotNames names = new();
        SlotSet slots = SlotSet.Of(0);
        Assert.AreEqual("0", names.NamesOf(slots).Single());

        JsonSerializer.Deserialize("""["head"]""", names.SavedForm);

        Assert.AreEqual("head", names.NamesOf(slots).Single());
        Assert.AreSame(names.NamesOf(slots), names.NamesOf(slots));
    }

    [TestMethod]
    public void AFreeSlotThatRefusesAnItemIsPassedOver()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId ring) = (Create("hero"), Give("ring", Create("wolf")));
        _refuses = (_, slots) => slots == _equipment.SlotsOf("ring_left") ? new Refusal("not on this hand") : null;
        Assert.AreEqual("ring_right", Wear(ring, hero));

        _refuses = (_, slots) => new Refusal(string.Join(' ', _equipment.NamesOf(slots)));
        EntityId other = Give("sword", hero);
        Assert.AreEqual("reserve_off", _world.Check(new MoveItems([new ItemMove(other, hero, hero) { Wear = true }]))?.Reason);
    }

    [TestMethod]
    public void WhatDoesNotFitIsRefused()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId goro, EntityId wolf) = (Create("hero"), Create("goro"), Create("wolf"));
        (EntityId ring, EntityId stone, EntityId halberd) = (Give("ring", hero), Give("stone", hero), Give("halberd", hero));

        Assert.AreEqual(ItemRefusals.DoesNotFit, Check(new(ring, hero, hero) { Slots = _equipment.SlotsOf("main_hand") }));
        Assert.AreEqual(ItemRefusals.DoesNotFit, Check(new(halberd, hero, hero) { Slots = _equipment.SlotsOf("off_hand", "reserve_main") }));
        Assert.AreEqual(ItemRefusals.DoesNotFit, Check(new(stone, hero, hero) { Wear = true }));
        Assert.AreEqual(ItemRefusals.DoesNotFit, Check(new(ring, hero, wolf) { Wear = true }));
        Assert.AreEqual(ItemRefusals.DoesNotFit, Check(new(ring, hero, hero) { Slots = _equipment.SlotsOf("third_hand") }));
        Assert.IsNull(Check(new(halberd, hero, goro) { Slots = _equipment.SlotsOf("off_hand", "third_hand") }));
        Assert.AreEqual(ItemRefusals.Elsewhere, Check(new(ring, default, goro) { Wear = true }), "somebody has picked it up meanwhile");
        Wear(ring, hero);
        Assert.AreEqual(new DefinitionId("ore:same-as-present"), Check(new(ring, hero, hero) { Wear = true }));
    }

    [TestMethod]
    public void ABookLendsTheAbilitiesThatAreSetIntoItToWhoeverWearsIt()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId other) = (Create("hero"), Create("hero"));
        (EntityId book, EntityId rune) = (Give("book", hero), Give("rune", hero));
        AbilityDefinition spark = _abilities.Find(new("spark"))!;
        Wear(book, hero);
        Assert.IsEmpty(Known(hero));

        Assert.AreEqual("first", Wear(rune, book));
        Assert.AreSequenceEqual([spark], Known(hero));
        Assert.IsNull(_abilities.Check(_world.View, hero, spark, new AbilityTarget(hero)));
        SaveAndLoad();
        Assert.AreSequenceEqual([spark], Known(hero));
        Assert.AreEqual("page first", $"{Slots(book)} {Slots(rune)}");

        Move(new(book, hero, hero));
        Assert.IsEmpty(Known(hero));
        Assert.AreEqual("first", Slots(rune));

        Move(new(book, hero, other) { Wear = true });
        Assert.AreSequenceEqual([spark], Known(other));
        Assert.IsEmpty(Known(hero));
    }

    [TestMethod]
    [DataRow(99, false)]
    [DataRow(1, true)]
    public void WhatWasWornInASlotThatIsGoneIsCarriedOrLiesBeside(int room, bool liesOnGround)
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        (EntityId ring, EntityId sword, EntityId _) = (Give("ring", hero), Give("sword", hero), Give("stone", hero));
        Move(new(ring, hero, hero) { Slots = _equipment.SlotsOf("ring_right") });
        Wear(sword, hero);

        _room = room;
        Assert.IsEmpty(Load(Human.Replace("\"ring_right\": \"finger\", ", "", StringComparison.Ordinal)));
        SaveAndLoad(expected: "The slot 'ring_right' is gone");
        _world.Step();

        Assert.AreEqual("main_hand", Slots(sword));
        Assert.AreEqual("", Slots(ring));
        Assert.AreEqual(liesOnGround, _world.View.TryGetGround(ring, out _));
    }

    [TestMethod]
    public void WhatIsHeldFromTheStartIsWornWhereItFits()
    {
        Assert.IsEmpty(Load(hero: """, "holds": [{ "item": "ring", "worn": true }, { "item": "ring", "worn": true }, { "item": "halberd", "slots": ["reserve_off"] }, { "item": "stone" }]"""));
        EntityId hero = Create("hero");

        List<EntityId> held = [];
        _world.View.FindHeld(hero, held);
        Assert.AreEqual("ring_left, ring_right, reserve_main reserve_off, ", string.Join(", ", held.Select(Slots)));
    }

    [TestMethod]
    [DataRow("""{ "item": "ring", "slots": { "bits": 1 } }""", "by their names")]
    [DataRow("""{ "item": "ring", "slots": ["main_hand"] }""", "'ring' does not fit there")]
    [DataRow("""{ "item": "ring", "slots": ["tail"] }""", "has no slot 'tail'")]
    [DataRow("""{ "item": "book", "worn": true }, { "item": "book", "worn": true }""", "worn where it would go")]
    [DataRow("""{ "item": "ring", "worn": true, "amount": 2 }""", "Only one pile is worn")]
    public void WhatCannotBeWornFromTheStartIsAProblem(string holds, string message) =>
        Assert.Contains(message, Assert.ContainsSingle(Load(hero: $$""", "holds": [{{holds}}]""")));

    [TestMethod]
    public void PartOfAPileGoesIntoThoseOfTheNewHolder()
    {
        Assert.IsEmpty(Load());
        (EntityId trader, EntityId hero) = (Create("wolf"), Create("hero"));
        (EntityId stock, EntityId mine) = (Give("arrow", trader, 20), Give("arrow", hero, 18));
        Give("stone", hero, 5);

        Move(new(stock, trader, hero) { Count = 5, Joins = true });
        Assert.AreEqual("15 | 20, 5, 3", $"{Piles(trader)} | {Piles(hero)}");
        SaveAndLoad();
        Move(new(stock, trader, hero) { Joins = true });
        Assert.AreEqual(" | 20, 5, 18", $"{Piles(trader)} | {Piles(hero)}");
        Assert.IsFalse(_world.Exists(stock));

        // Two that come at once join each other, and without the wish nothing does.
        EntityId[] two = [Give("stone", trader, 2), Give("stone", trader, 1)];
        _world.MoveItems(new([.. two.Select(one => new ItemMove(one, trader, trader) { Joins = true })]));
        _world.Step();
        Assert.AreEqual("3", Piles(trader));
        Move(new(mine, hero, trader) { Count = 1 });
        Move(new(mine, hero, trader) { Count = 1 });
        Assert.AreEqual("3, 1, 1", Piles(trader));
    }

    [TestMethod]
    public void AsIfPilesHadMovedAPartCountsWhereItIsWornAndWhatIsPouredAwayIsGone()
    {
        Assert.IsEmpty(Load(hero: """, "holds": [{ "item": "arrow", "amount": 3, "worn": true }, { "item": "arrow", "amount": 5 }]"""));
        (EntityId trader, EntityId hero) = (Create("wolf"), Create("hero"));
        (EntityId stock, EntityId ring) = (Give("arrow", trader, 20), Give("ring", hero));
        List<EntityId> held = [];
        _world.View.FindHeld(hero, held);
        (EntityId worn, EntityId carried) = (held[0], held[1]);
        SlotSet hand = _equipment.SlotsOf("main_hand");

        Assert.AreEqual("3 main_hand, 5, 1", With(new ItemMove(stock, trader, hero) { Joins = true, Count = 2 }));
        Assert.AreEqual("3 main_hand, 5, 1", With(new ItemMove(worn, hero, hero) { Count = 1 }), "What is left of the pile is still worn.");
        Assert.AreEqual("5, 1", With(new ItemMove(worn, hero, hero) { Into = carried }));
        Assert.AreEqual("5, 1", With(new ItemMove(worn, hero, hero) { Joins = true }));
        Assert.AreEqual("3, 5 main_hand, 1", With(new ItemMove(worn, hero, hero), new ItemMove(carried, hero, hero) { Count = 2, Slots = hand }));
        Assert.AreEqual("1 main_hand", With(new ItemMove(worn, hero, trader) { Joins = true }, new ItemMove(carried, hero, trader) { Joins = true }, new ItemMove(ring, hero, hero) { Slots = hand }));
        Assert.ThrowsExactly<ArgumentException>(() => With(new ItemMove(worn, hero, hero) { Count = 1, Slots = _equipment.SlotsOf("off_hand") }));

        string With(params ItemMove[] moves) => _world.View.AsIf(new AsIf { Moves = moves }, _ => Piles(hero));
    }

    [TestMethod]
    public void WhatIsTakenFromAWornPileIsCarriedAndTheLastLeavesTheSlot()
    {
        Assert.IsEmpty(Load(hero: """, "holds": [{ "item": "arrow", "amount": 3, "worn": true }, { "item": "arrow", "amount": 45 }]"""));
        EntityId hero = Create("hero");
        Assert.AreEqual("3 main_hand, 20, 20, 5", Piles(hero));
        List<EntityId> held = [];
        _world.View.FindHeld(hero, held);

        Move(new(held[0], hero, hero) { Count = 1 });
        Assert.AreEqual("2 main_hand, 20, 20, 5, 1", Piles(hero));
        Assert.AreEqual(ItemRefusals.SlotTaken, Check(new(held[1], hero, hero) { Count = 1, Slots = _equipment.SlotsOf("main_hand") }));
        ItemMove[] swap = [new(held[0], hero, hero) { Count = 1 }, new(held[1], hero, hero) { Slots = _equipment.SlotsOf("main_hand") }];
        Assert.AreEqual(ItemRefusals.SlotTaken, _world.Check(new MoveItems(swap))?.Kind);
        // Only what is carried fills up by itself.
        Move(new(held[3], hero, hero) { Joins = true });
        Assert.AreEqual("2 main_hand, 20, 20, 6", Piles(hero));
        Move(new(held[1], hero, hero) { Into = held[0] });
        Assert.AreEqual("20 main_hand, 2, 20, 6", Piles(hero));
        Assert.AreEqual(ItemRefusals.NoRoom, Check(new(held[1], hero, hero) { Into = held[0] }));

        Move(new(held[0], hero, default) { Count = 19, Place = new NavigationPlace(default) });
        Move(new(held[0], hero, hero) { Joins = true });
        Assert.AreEqual("2, 20, 7", Piles(hero));
        Assert.IsFalse(_world.Exists(held[0]));
        List<EntityId> worn = [];
        _world.View.FindWorn(hero, worn);
        Assert.IsEmpty(worn);
    }

    [TestMethod]
    public void APileThatCannotMoveLikeThatStaysAsItIs()
    {
        Assert.IsEmpty(Load());
        (EntityId trader, EntityId hero) = (Create("wolf"), Create("hero"));
        (EntityId stock, EntityId stones) = (Give("arrow", trader, 10), Give("stone", hero, 2));
        EntityId marked = Give("arrow", hero, 3);
        _world.Attach(marked, new KnownAbilities([]));
        _world.Step();

        Assert.AreEqual(ItemRefusals.NotEnough, Check(new(stock, trader, hero) { Count = 11 }));
        Assert.AreEqual(ItemRefusals.DoesNotJoin, Check(new(stock, trader, hero) { Into = stones }));
        Assert.AreEqual(ItemRefusals.DoesNotJoin, Check(new(stock, trader, hero) { Into = marked }));
        Assert.IsNotNull(_world.Check(new MoveItems([new(stones, hero, stock)])));
        _room = 9;
        Assert.AreEqual(ItemRefusals.NoRoom, Check(new(stock, trader, hero) { Count = 5, Joins = true }));
        _world.MoveItems(new([new ItemMove(stock, trader, hero) { Count = 5 }]));
        _world.Step();
        Assert.AreEqual("10 | 2, 3", $"{Piles(trader)} | {Piles(hero)}");
        Move(new(stock, trader, hero) { Count = 4, Joins = true });
        Assert.AreEqual("6 | 2, 3, 4", $"{Piles(trader)} | {Piles(hero)}");
    }

    [TestMethod]
    [DataRow("\"isItem\": true, \"stack\": 0")]
    [DataRow("\"body\": { \"radius\": 1, \"height\": 1 }, \"stack\": 2")]
    [DataRow("\"isItem\": true, \"stack\": 2, \"holds\": [{ \"item\": \"ring\" }]")]
    public void WhatCannotStackIsAProblem(string members) =>
        Assert.Contains("stacks", Assert.ContainsSingle(Load(more: $$""", { "id": "odd", {{members}} }""")));

    [TestMethod]
    [DataRow("""{ "id": "human", "slots": { "book": "book", "ring": "finger", "main": "hand", "off_hand": "hand" } }""", null)]
    [DataRow("""{ "id": "human", "slots": { "hand": "arm", "off_hand": "hand", "page": "book", "ring": "finger" } }""", "a slot and a kind too")]
    [DataRow("""{ "id": "human", "slots": { "off_hand": "hand", "page": "book", "ring": "finger" }, "sets": [["off_hand", "tail"]] }""", "no slot 'tail'")]
    [DataRow("""{ "id": "human", "slots": { "off_hand": "hand", "page": "book", "ring": "finger" }, "sets": [["off_hand"], ["off_hand"]] }""", "in a set already")]
    [DataRow("""{ "id": "human", "slots": { "off_hand": "hand", "page": "book" } }""", "No layout has a slot 'finger'")]
    [DataRow("""{ "id": "human", "slots": { "off_hand": "hand", "page": "book", "ring": "finger" }, "fills": { "tail": "first" } }""", "No slot is of the kind 'tail'")]
    public void AWrongLayoutIsAProblem(string human, string? message)
    {
        string[] problems = Load(human);

        if (message is null)
        {
            Assert.IsEmpty(problems, string.Join('\n', problems));
        }
        else
        {
            Assert.Contains(problem => problem.Contains(message, StringComparison.Ordinal), problems, string.Join('\n', problems));
        }
    }

    private EntityId Create(string what)
    {
        EntityId made = _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(default)));
        _world.Step();
        _world.Step();
        return made;
    }

    private EntityId Give(string what, EntityId holder, int count = 1)
    {
        EntityId item = _world.Create(_entities.Make(new DefinitionId(what)) with { Item = new NewItem(holder) { Count = count } });
        _world.Step();
        return item;
    }

    private string Wear(EntityId item, EntityId wearer)
    {
        Move(new(item, _world.View.TryGetHolder(item, out EntityId holder) ? holder : default, wearer) { Wear = true });
        return Slots(item);
    }

    private void Move(ItemMove move)
    {
        MoveItems request = new([move]);
        Assert.IsNull(_world.Check(request));
        _world.MoveItems(request);
        _world.Step();
    }

    private DefinitionId? Check(ItemMove move) => _world.Check(new MoveItems([move]))?.Kind;

    // What somebody holds, each pile by its number, with the slots of what is worn.
    private string Piles(EntityId holder)
    {
        List<EntityId> held = [];
        _world.View.FindHeld(holder, held);
        return string.Join(", ", held.Select(item => $"{_world.View.GetCount(item)} {Slots(item)}".TrimEnd()));
    }

    private string Slots(EntityId item) => string.Join(' ', _equipment.NamesOf(_world.View.GetSlots(item)));

    private List<AbilityDefinition> Known(EntityId who)
    {
        List<AbilityDefinition> found = [];
        GameAbilities.FindKnown(_world.View, who, found);
        return found;
    }

    private void SaveAndLoad(string? expected = null)
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray());
        _world.ThrowsOnRuleError = true;
        Assert.AreEqual(expected is null ? 0 : 1, _world.LoadProblems.Count);
        Assert.Contains(expected ?? "", _world.LoadProblems.Count > 0 ? _world.LoadProblems[0].Message : "");
    }

    [TestMethod]
    [DataRow(5, 2, "5")]
    [DataRow(6, 4, "5, 2")]
    [DataRow(5, 4, "3")]
    public void ANewItemFillsThePilesOfItsHolderFirst(int room, int count, string piles)
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        Give("stone", hero, 3);
        _room = room == 5 ? 5 : 7;

        EntityId made = _world.Create(_entities.Make(new DefinitionId("stone")) with { Item = new NewItem(hero) { Count = count, Joins = true } });
        _world.Step();

        Assert.AreEqual((piles, piles == "5, 2"), (Piles(hero), _world.Exists(made)));
    }

    [TestMethod]
    public void TwoThatArePutOnTogetherTakeTwoSlots()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero");
        (EntityId one, EntityId other) = (Give("sword", hero), Give("sword", hero));
        MoveItems both = new([new(one, hero, hero) { Wear = true }, new(other, hero, hero) { Wear = true }]);

        Assert.IsNull(_world.Check(both));
        _world.MoveItems(both);
        _world.Step();

        Assert.AreEqual(("main_hand", "off_hand"), (Slots(one), Slots(other)));
    }
}
