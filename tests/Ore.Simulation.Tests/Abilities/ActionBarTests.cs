// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Text.Json;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Abilities.Bars;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using GameAbilities = Ore.Simulation.Abilities.Abilities;

namespace Ore.Simulation.Tests.Abilities;

/// <summary>The cases of the request for the bar, each with a save and a load after every step.</summary>
[TestClass]
public sealed class ActionBarTests
{
    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly List<string> _told = [];
    private GameAbilities _abilities = null!;
    private ActionBars _bars = null!;
    private Equipment _equipment = null!;
    private EntityDefinitions _entities = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private EntityId _hero;

    private WorldView View => _world.View;

    [TestInitialize]
    public void Load()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = """
                [{ "id": "leap", "targets": "self", "isCosmetic": true, "cooldown": { "seconds": 0.4 } }, { "id": "mend", "targets": "self", "isCosmetic": true }, { "id": "secret", "targets": "self", "isCosmetic": true },
                 { "id": "smash", "targets": "self", "isCosmetic": true, "needs": [{ "if": "1 > 2", "reason": "weak" }] },
                 { "id": "slash", "marks": ["attack"], "targets": "self", "isCosmetic": true }, { "id": "shot", "marks": ["attack"], "targets": "self", "isCosmetic": true }, { "id": "drink", "targets": "self", "isCosmetic": true },
                 { "id": "jab", "targets": "anybody", "range": { "most": 3 }, "windUp": 0.1, "isCosmetic": true, "repeats": true, "cooldown": { "seconds": 20 } }, { "id": "hex", "targets": "anybody", "range": { "most": 3 }, "windUp": 0.1, "isCosmetic": true, "repeats": true, "costs": { "mana": 60 } }]
                """,
            ["amounts/all.json"] = """[{ "id": "mana", "most": 100 }]""",
            ["equipment/all.json"] = """
                [{ "id": "human", "slots": { "main_hand": "hand", "reserve_hand": "hand", "page": "book" }, "sets": [["main_hand"], ["reserve_hand"]] },
                 { "id": "spell_book", "slots": { "first": "ability", "second": "ability" } }]
                """,
            ["item_sets/all.json"] = """[{ "id": "storm", "steps": [{ "pieces": 1, "gives": { "known": { "rule": "abilities:known", "abilities": ["shot"] } } }] }]""",
            ["entities/all.json"] = """
                [{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "amounts": ["mana"], "rules": { "bar": { "rule": "abilities:bar", "rows": [3, 1] } } },
                 { "id": "sword", "isItem": true, "takes": { "hand": 1 }, "rules": { "known": { "rule": "abilities:known", "abilities": ["slash", "leap", "smash", "jab", "hex"] } } },
                 { "id": "bow", "isItem": true, "takes": { "hand": 1 }, "rules": { "known": { "rule": "abilities:known", "abilities": ["shot"] } } },
                 { "id": "book", "isItem": true, "equipment": "spell_book", "takes": { "book": 1 } },
                 { "id": "storm_book", "isItem": true, "itemSet": "storm", "takes": { "book": 1 } },
                 { "id": "bag", "isItem": true },
                 { "id": "rune", "isItem": true, "takes": { "ability": 1 }, "rules": { "known": { "rule": "abilities:known", "abilities": ["mend"] } } },
                 { "id": "potion", "isItem": true, "stack": 5, "use": { "ability": "drink", "uses": 2 } },
                 { "id": "wand", "isItem": true, "use": { "ability": "jab", "uses": 9 } }]
                """,
        });
        RuleSchemaBuilder rules = setup.Rules;
        setup.AddClocks();
        rules.AddItems(new ItemOptions());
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
        Life life = rules.AddLife(new Hundred());
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [life.WithFull()] });
        setup.AddAmounts();
        _equipment = setup.AddEquipment(_entities);
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }),
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
        });
        _bars = setup.AddActionBars();
        setup.AddItemSets();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("; ", problems.Select(static one => one.Message)));
        _schema = schema!;
        Take(new World(_schema, ticksPerSecond: 20, seed: 1) { ThrowsOnRuleError = true });
        _hero = _world.Create(_entities.Make(new DefinitionId("hero"), new NavigationPlace(default)));
        Step();
    }

    private void Take(World world)
    {
        _world = world;
        _world.Events.Listen<BarChanged>(told => _told.Add($"{told.Event.Row}:{told.Event.Place}"));
        _world.Events.Listen<BarReadied>(told => _told.Add($"{told.Event.Row} ready {told.Event.Now?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "hands"}"));
    }

    private void Step()
    {
        _world.Step();
        _world.Events.Deliver();
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        Take(World.Load(_schema, json.ToArray()));
    }

    private EntityId Give(string what, EntityId holder, string? slot = null, int count = 1)
    {
        EntityId item = _world.Create(_entities.Make(new DefinitionId(what)) with { Item = new NewItem(holder, slot is null ? default : _equipment.SlotsOf(slot)) { Count = count } });
        Step();
        return item;
    }

    private void Put(int? place, BarAction? action, int row = 0)
    {
        Assert.IsNull(_world.Check(_bars.Put, new PutOnBar(_hero, row, place, action))?.Reason);
        _world.Request(_bars.Put, new PutOnBar(_hero, row, place, action));
        Step();
    }

    private void Ready(int? place, int row = 0)
    {
        Assert.IsNull(_world.Check(_bars.Ready, new ReadyOnBar(_hero, row, place))?.Reason);
        _world.Request(_bars.Ready, new ReadyOnBar(_hero, row, place));
        Step();
    }

    private void MovePlace(int row, int place, int toRow, int toPlace)
    {
        MoveOnBar request = new(_hero, row, place, toRow, toPlace);
        Assert.IsNull(_world.Check(_bars.Move, request)?.Reason);
        _world.Request(_bars.Move, request);
        Step();
    }

    private void Recall(int number)
    {
        Assert.IsNull(_world.Check(_bars.Recall, new RecallReady(_hero, number))?.Reason);
        _world.Request(_bars.Recall, new RecallReady(_hero, number));
        Step();
    }

    private void Move(EntityId item, EntityId to, string? slot = null)
    {
        EntityId from = View.TryGetHolder(item, out EntityId holder) ? holder : default;
        _world.MoveItems(new MoveItems([new ItemMove(item, from, to) { Slots = slot is null ? default : _equipment.SlotsOf(slot) }]));
        Step();
    }

    private string? WhatWouldBeUsed(int place, int row = 0) =>
        _bars.Find(View, _hero, row, place) is { } action ? _bars.FindUse(View, _hero, action).Ability?.Id.Value : null;

    [TestMethod]
    public void AnOrderOfAPlayerUsesAnAbilityOrAnItemUnlessNoOrdersAreTaken()
    {
        Give("sword", _hero, "main_hand");
        EntityId potion = Give("potion", _hero);
        bool isInScene = false;
        PlayerOrders orders = new(new() { CheckAny = (_, _) => isInScene ? new Refusal("a scene is on") { Kind = new("game:scene") } : null });
        orders.Begin(_world);
        OrderReply Use(string? ability, EntityId item = default) =>
            orders.Give(_abilities.UseOrder, _hero, new AbilityOrder(ability is null ? null : _abilities.Find(new(ability)), new(_hero)) { Item = item });

        Assert.IsTrue(orders.TryFind(Use("slash").Number, out OrderEntry slash));
        Assert.IsInstanceOfType<UseAbility>(View.GetParameters(slash.Started));
        Assert.AreEqual("weak", Use("smash").Refusal?.Kind.ToString());
        Assert.IsTrue(orders.TryFind(Use(null, potion).Number, out OrderEntry drink));
        Assert.AreEqual(("slash", "drink", OrderAnswer.Taken), (slash.Note.What.ToString(), drink.Note.What.ToString(), drink.Answer));

        isInScene = true;
        Assert.AreEqual("game:scene", Use("leap").Refusal?.Kind.ToString());
        Assert.IsNull(orders.Give(_abilities.StopRepeatingOrder, _hero, default).Refusal);
    }

    [TestMethod]
    public void AnOrderOfAPlayerUsesAPlaceOfTheBarAndSaysWhatIsMissing()
    {
        Give("sword", _hero, "main_hand");
        Give("potion", _hero);
        PlayerOrders orders = new();
        orders.Begin(_world);
        (string, string?, bool) Click(BarAction action)
        {
            OrderReply reply = orders.Give(_bars.UseOrder, _hero, new BarOrder(action, new(_hero)));
            Assert.IsTrue(orders.TryFind(reply.Number, out OrderEntry entry));
            return (entry.Note.What.Value, reply.Refusal?.Kind.Value, entry.Started != default);
        }

        Assert.AreEqual(("leap", null, true), Click(BarAction.OfAbility(new("leap"))));
        Assert.AreEqual(("potion", null, true), Click(BarAction.OfItem(new("potion"))));
        Assert.AreEqual(("secret", "abilities:not_known", false), Click(BarAction.OfAbility(new("secret"))));
        Assert.AreEqual(("first", "abilities:bar_empty", false), Click(BarAction.OfSlot("first")));
    }

    [TestMethod]
    public void AHeldButtonUsesAnAbilityAsSoonAsItIsReadyAgainAndStaysOneLine()
    {
        Give("sword", _hero, "main_hand");
        PlayerOrders orders = new();
        orders.Begin(_world);
        List<(EntityId Rule, long Step)> uses = [];
        void Hold(OrderPress press)
        {
            OrderReply reply = orders.Give(_bars.UseOrder, _hero, new BarOrder(BarAction.OfAbility(new("leap")), new(_hero)), new OrderGiving(Press: press));
            Assert.IsTrue(orders.TryFind(reply.Number, out OrderEntry entry));
            if (uses.Count == 0 || entry.Started != uses[^1].Rule)
            {
                uses.Add((entry.Started, _world.Tick));
            }
        }

        Hold(OrderPress.Pressed);
        for (int step = 0; step < 40; step++)
        {
            _world.Step();
            _world.Events.Deliver();
            Hold(OrderPress.Held);
        }

        Assert.AreEqual(2, orders.Count, "with the line of the world");
        Assert.IsTrue(uses.Zip(uses.Skip(1)).All(static pair => pair.Second.Step - pair.First.Step <= 10), string.Join(" ", uses));
        Assert.IsGreaterThan(3, uses.Count);
    }

    [TestMethod]
    [DataRow("jab", "abilities:cooling_down", false)]
    [DataRow("jab", "abilities:cooling_down", true)]
    [DataRow("hex", "abilities:too_expensive", false)]
    [DataRow("wand", "abilities:cooling_down", true)]
    public void WhoeverWaitsToRepeatAnAbilityTurnsToAnotherTargetByThePlaceOfTheBar(string ability, string refusal, bool isCall)
    {
        Give("sword", _hero, "main_hand");
        Give("wand", _hero);
        (EntityId first, EntityId second) = (Make(1), Make(-1));
        Step();
        PlayerOrders orders = new();
        orders.Begin(_world);
        BarAction action = ability == "wand" ? BarAction.OfItem(new(ability)) : BarAction.OfAbility(new(ability));
        Assert.IsNull(Use(first));
        for (int step = 0; step < 20; step++)
        {
            _world.Step();
        }
        Assert.AreEqual(refusal, Use(first)?.Kind.Value);
        Assert.IsNull(Use(second)?.Reason);
        _world.Step();
        List<EntityId> uses = [];
        View.FindRules<UseAbility>(uses);
        Assert.AreEqual(second, ((UseAbility)View.GetParameters(uses.Single())).Target.Who);

        EntityId Make(float x) => _world.Create(_entities.Make(new DefinitionId("hero"), new NavigationPlace(new(x, 0, 0))));

        Refusal? Use(EntityId target) => isCall ? _bars.Use(_world, _hero, action, new(target))
            : orders.Give(_bars.UseOrder, _hero, new BarOrder(action, new(target)) { WaitsForPrice = true }).Refusal;
    }

    [TestMethod]
    public void AnAbilityOfAnItemSetIsNotOneOfThePieceThatCarriesIt()
    {
        Give("storm_book", _hero, "page");
        Put(0, BarAction.OfSlot("page"));
        Put(1, BarAction.OfAttack());
        Assert.AreEqual((null, "shot"), (WhatWouldBeUsed(0), WhatWouldBeUsed(1)));

        Give("sword", _hero, "main_hand");

        Assert.AreEqual("slash", WhatWouldBeUsed(1));
    }

    [TestMethod]
    public void APlaceShowsWhatLiesInASlotOfAWornBookAndTheHandsAreReadyOnceItIsMovedOut()
    {
        EntityId book = Give("book", _hero, "page");
        EntityId rune = Give("rune", book, "first");
        Put(0, BarAction.OfSlot("first"));
        Put(1, BarAction.OfSlot("second"));
        Ready(0);
        Assert.AreEqual(("mend", null), (WhatWouldBeUsed(0), WhatWouldBeUsed(1)));

        _told.Clear();
        Move(rune, book, "second");
        Assert.AreEqual((null, "mend"), (WhatWouldBeUsed(0), WhatWouldBeUsed(1)));
        Assert.IsNull(_bars.FindReady(View, _hero, 0));
        Assert.AreSequenceEqual(["0:0", "0:1", "0 ready hands"], _told);

        Move(rune, book, "first");
        Assert.IsNull(_bars.FindReady(View, _hero, 0), "It is not ready by itself when something comes back.");
    }

    [TestMethod]
    public void AnItemThatIsUsedUpLeavesTheHandsReady()
    {
        EntityId potion = Give("potion", _hero, count: 3);
        BarAction potions = BarAction.OfItem(new("potion"));
        Put(0, potions);
        Ready(0);
        BarUse use = _bars.FindUse(View, _hero, potions);
        Assert.AreEqual((potion, 3), (use.Item, use.Supply.Count));

        for (int left = 6; left > 0; left--)
        {
            Assert.AreEqual(0, _bars.FindReady(View, _hero, 0));
            Assert.IsNull(_bars.Use(_world, _hero, potions, new(_hero)));
            for (int steps = 0; steps < 20; steps++)
            {
                Step();
            }
        }
        Assert.IsNull(_bars.FindReady(View, _hero, 0));
        Assert.AreEqual("abilities:bar_empty", _bars.Check(View, _hero, potions)?.Kind.Value);
        Assert.AreEqual(potions, _bars.Find(View, _hero, 0, 0), "It stays on its place.");
    }

    [TestMethod]
    public void WhatIsPutIntoAnEmptyBagIsToldAndDoesNotMakeItsPlaceReady()
    {
        EntityId bag = Give("bag", _hero);
        BarAction potions = BarAction.OfItem(new("potion"));
        Put(0, BarAction.OfAttack());
        Ready(0);
        Put(0, potions);
        Assert.IsNull(_bars.FindReady(View, _hero, 0), "There is no potion yet.");

        _told.Clear();
        Give("potion", bag);
        Assert.AreSequenceEqual(["0:0"], _told);
        Assert.AreEqual(1, _bars.FindUse(View, _hero, potions).Supply.Count);
        Assert.IsNull(_bars.FindReady(View, _hero, 0));
    }

    [TestMethod]
    public void AnAbilityIsOnOnePlaceOfARowAndTakesTheReadinessAlong()
    {
        Give("sword", _hero, "main_hand");
        BarAction leap = BarAction.OfAbility(new("leap"));
        Put(0, leap);
        Put(0, leap, row: 1);
        Ready(0);
        _told.Clear();
        Put(2, leap);
        Assert.AreEqual((null, "leap", 2), (WhatWouldBeUsed(0), WhatWouldBeUsed(2), _bars.FindReady(View, _hero, 0)));
        Assert.AreEqual(("leap", null), (WhatWouldBeUsed(0, row: 1), _bars.FindReady(View, _hero, 1)), "The other row is as it was.");
        Assert.AreSequenceEqual(["0:0", "0:2", "0 ready 2"], _told);
    }

    [TestMethod]
    public void AnAbilityOfTheOtherSetStaysAndSaysWhyItCannotBeUsed()
    {
        Give("sword", _hero, "main_hand");
        Give("bow", _hero, "reserve_hand");
        BarAction leap = BarAction.OfAbility(new("leap"));
        Put(0, leap);
        Ready(0);
        _world.ChooseSet(new(_hero, 1));
        Step();
        Assert.AreEqual("abilities:not_known", _bars.Check(View, _hero, leap)?.Kind.Value);
        Assert.AreEqual(0, _bars.FindReady(View, _hero, 0));
        Assert.IsNull(_bars.Check(View, _hero, BarAction.OfAbility(new("leap"), set: 0)));
        Assert.AreEqual(("slash", "shot"), (AttackOf(0), AttackOf(1)));

        Put(1, leap);
        Assert.AreEqual("abilities:not_learned", _world.Check(_bars.Put, new PutOnBar(_hero, 0, 2, BarAction.OfAbility(new("secret"))))?.Kind.Value);

        string? AttackOf(int set) => _bars.FindUse(View, _hero, BarAction.OfAttack(set)).Ability?.Id.Value;
    }

    [TestMethod]
    public void WithoutAPlaceItTakesTheFirstEmptyOneAndSaysWhenAllAreFull()
    {
        Give("sword", _hero, "main_hand");
        Put(0, BarAction.OfAttack(0));
        Put(null, BarAction.OfAttack(1));
        Put(null, BarAction.OfItem(new("potion")));
        Assert.AreEqual(BarAction.OfAttack(1), _bars.Find(View, _hero, 0, 1));
        PutOnBar more = new(_hero, 0, null, BarAction.OfAbility(new("leap")));
        Assert.AreEqual("abilities:bar_full", _world.Check(_bars.Put, more)?.Kind.Value);

        Ready(1);
        Put(1, null);
        Assert.IsNull(_bars.FindReady(View, _hero, 0));
        Assert.IsNull(_world.Check(_bars.Put, more));
        Assert.IsTrue(_world.Check(_bars.Put, new PutOnBar(_hero, 0, 3, null))?.IsMistake);
        Assert.IsTrue(_world.Check(_bars.Put, new PutOnBar(_hero, 2, 0, null))?.IsMistake);
    }

    [TestMethod]
    public void TwoPlacesOfAFullBarChangeAlsoWithWhatIsNotKnownNowAndTakeTheReadinessAlong()
    {
        EntityId sword = Give("sword", _hero, "main_hand");
        BarAction leap = BarAction.OfAbility(new("leap"));
        Put(0, leap);
        Put(1, BarAction.OfAttack());
        Put(2, BarAction.OfItem(new("potion")));
        Put(0, BarAction.OfAttack(0), row: 1);
        Ready(0);
        _world.Remove(sword);
        Step();

        _told.Clear();
        MovePlace(0, 0, 0, 1);
        Assert.AreEqual((BarAction.OfAttack(), leap, 1), (_bars.Find(View, _hero, 0, 0), _bars.Find(View, _hero, 0, 1), _bars.FindReady(View, _hero, 0)));
        Assert.AreSequenceEqual(["0:0", "0:1", "0 ready 1"], _told);

        _told.Clear();
        MovePlace(0, 1, 1, 0);
        Assert.AreEqual((BarAction.OfAttack(0), leap), (_bars.Find(View, _hero, 0, 1), _bars.Find(View, _hero, 1, 0)));
        Assert.AreEqual((null, 0), (_bars.FindReady(View, _hero, 0), _bars.FindReady(View, _hero, 1)));
        Assert.AreSequenceEqual(["0:1", "1:0", "0 ready hands", "1 ready 0"], _told);

        Ready(0);
        MovePlace(1, 0, 0, 1);
        Assert.AreEqual(0, _bars.FindReady(View, _hero, 0), "A row with a ready place keeps it.");
        Put(2, null);
        Assert.AreEqual("abilities:bar_empty", _world.Check(_bars.Move, new MoveOnBar(_hero, 0, 2, 0, 0))?.Kind.Value);
    }

    [TestMethod]
    public void AStoredNumberMakesThePlacesReadyAgainThatCanBe()
    {
        Give("sword", _hero, "main_hand");
        Give("bow", _hero, "reserve_hand");
        Put(0, BarAction.OfAbility(new("leap")));
        Put(1, BarAction.OfAbility(new("smash")));
        Put(2, BarAction.OfAttack());
        Put(0, BarAction.OfAttack(), row: 1);
        Assert.AreEqual("abilities:nothing_stored", _world.Check(_bars.Recall, new RecallReady(_hero, 1))?.Kind.Value);
        Ready(0);
        Store(1);
        Ready(1);
        Ready(0, row: 1);
        Store(2);

        Recall(1);
        Assert.AreEqual((0, null), ReadyPlaces());
        Recall(2);
        Assert.AreEqual((0, 0), ReadyPlaces(), "What it needs is not met, and the other row changes all the same.");

        Ready(2);
        _world.ChooseSet(new(_hero, 1));
        Step();
        Recall(1);
        Assert.AreEqual((2, null), ReadyPlaces(), "They do not have it with the bow.");
        _world.ChooseSet(new(_hero, 0));
        Step();
        _world.Leave(_hero);
        Step();
        Assert.IsTrue(View.IsAway(_hero));
        Recall(1);
        Assert.AreEqual((0, null), ReadyPlaces(), "Somebody away is called back too.");
        _world.Return(_hero);
        Step();
        Assert.AreEqual((0, null), ReadyPlaces());

        Ready(2);
        Put(0, null);
        Recall(1);
        Assert.AreEqual((2, null), ReadyPlaces(), "The place is empty.");

        void Store(int number)
        {
            _world.Request(_bars.Store, new StoreReady(_hero, number));
            Step();
        }

        (int?, int?) ReadyPlaces() => (_bars.FindReady(View, _hero, 0), _bars.FindReady(View, _hero, 1));
    }
}
