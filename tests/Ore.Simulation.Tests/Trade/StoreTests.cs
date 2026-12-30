// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Characters.Inventories;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Trade;

namespace Ore.Simulation.Tests.Trade;

[TestClass]
public sealed class StoreTests
{
    private const string Entities = """
        [
          { "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "charm": 10 }, "amounts": ["gold", "iron"] },
          { "id": "smith", "inherits": "hero", "rules": { "store": { "rule": "items:store", "price": { "gold": "item.value * (1.2 - visitor.charm / 100)", "iron": "item.item_level" }, "pays": { "gold": "item.value * 0.5" },
            "stock": { "blades": { "table": "blades", "takes": "blade" }, "nails": { "table": "nails", "takes": "nail" }, "other": { "takesRest": true } } } } },
          { "id": "beggar", "inherits": "hero", "rules": { "store": { "rule": "items:store", "pays": { "gold": "item.value" } } } },
          { "id": "sword", "isItem": true, "marks": ["blade"], "value": "10 + 4 * item_level + 100 * rarity_rank" },
          { "id": "nail", "isItem": true, "stack": 99, "value": 0.7 },
          { "id": "leaf", "isItem": true },
          { "id": "gem", "isItem": true, "value": 20 }
        ]
        """;

    private const string Loot = """
        [{ "id": "blades", "pools": [{ "times": { "least": "visitor.charm / 5", "most": "visitor.charm / 5" }, "entries": [{ "item": "sword" }] }] },
         { "id": "nails", "pools": [{ "entries": [{ "item": "nail", "amount": { "least": 10, "most": 10 } }] }] },
         { "id": "of_the_dead", "pools": [{ "chance": "killer.charm", "entries": [{ "item": "nail" }] }] }]
        """;

    private sealed record Discount(double Share) : RuleParameters;

    private sealed class DiscountRule : Rule<Discount>, IContribute<ItemPrice>
    {
        public void Contribute(RuleAnswer rule, in ItemPrice question, Role role, Contributions to)
        {
            if (role.IsSource && question.Side == TradeSide.StoreSells && question.Amount.ToString() == "amounts:gold")
            {
                to.Scale(-Parameters(rule).Share);
            }
        }
    }

    private sealed class OneCell : GridRoom
    {
        protected override GridSize GetGridSize(EntityId holder, ReadOnlySpan<HeldItem> items, WorldView world) => new(1, 1);

        protected override GridSize? GetItemSize(EntityId item, WorldView world) => new GridSize(1, 1);
    }

    private EntityId _full;
    private Stores _stores = null!;
    private EntityDefinitions _entities = null!;
    private GameAmounts _amounts = null!;
    private GameAttributes _attributes = null!;
    private World _world = null!;

    private string[] Load(string entities = Entities, string loot = Loot, string? luck = null)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/a.json"] = """[{ "id": "charm", "is": 0 }, { "id": "paid", "is": "traded_for_in(gold)" }]""",
            ["amounts/a.json"] = """[{ "id": "gold", "most": 100, "starts": 97 }, { "id": "iron", "most": 100, "starts": 3 }]""",
            ["rarities/a.json"] = """[{ "id": "rare", "rank": 2 }]""",
            ["loot/a.json"] = loot,
            ["entities/a.json"] = entities,
        });
        _entities = setup.AddEntities();
        _attributes = setup.AddAttributes();
        _amounts = setup.AddAmounts();
        setup.AddModifiers(new ModifierOptions { Luck = luck });
        _stores = setup.AddStores();
        setup.Rules.AddItems(new ItemOptions { RoomOf = (_, holder) => holder == _full ? new OneCell() : null });
        setup.Rules.AddRule("discount", 1, new DiscountRule());
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true, ChecksKeptValues = true };
        return [];
    }

    private EntityId Make(string what) => _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(default)));

    // Such as "115 gold, 5 iron", or null without a price.
    private string? Ask(EntityId store, EntityId visitor, EntityId item, TradeSide side, int count = 1)
    {
        List<PricePart> price = [];
        return _stores.TryGetPrice(_world.View, store, visitor, item, side, price, count)
            ? string.Join(", ", price.Select(static part => $"{part.By} {part.Amount.ToString().Split(':')[1]}")) : null;
    }

    [TestMethod]
    public void PriceIsRoundedOnceInFavourOfTheStore()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId smith, EntityId sword, EntityId nail, EntityId leaf) = (Make("hero"), Make("smith"), Make("sword"), Make("nail"), Make("leaf"));
        _world.Step();

        // 10 * 1.1 is a little above 11 in the numbers of a formula.
        Assert.AreEqual(("11 gold", "5 gold"), (Of(sword, TradeSide.StoreSells), Of(sword, TradeSide.VisitorSells)));
        Assert.AreEqual(("1 gold", "8 gold", "", "3 gold"), (Of(nail, TradeSide.StoreSells), Of(nail, TradeSide.StoreSells, 10), Of(nail, TradeSide.VisitorSells), Of(nail, TradeSide.VisitorSells, 10)));

        // What has no value is no gift. What a rule makes free is one.
        Assert.AreEqual((null, null), (Of(leaf, TradeSide.StoreSells), Of(leaf, TradeSide.VisitorSells)));
        Assert.AreEqual(ItemRefusals.NotWanted, WhyNot(hero, smith, new ItemMove(leaf, default, smith)));
        _world.Attach(hero, new Discount(1));
        _world.Step();
        Assert.AreEqual("", Of(sword, TradeSide.StoreSells));

        string? Of(EntityId item, TradeSide side, int count = 1) => Ask(smith, hero, item, side, count);
    }

    [TestMethod]
    [DataRow("\"has_mark(blade) ? 20 : 1\"", "10 gold")]
    [DataRow("{ \"gold\": \"has_mark(blade) ? 20 : 1\" }", "20 gold")]
    public void ValueCanAskAboutADefinition(string value, string pays)
    {
        const string Trader = """[{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "amounts": ["gold"] }, { "id": "sword", "isItem": true, "marks": ["blade"], "value": VALUE },""";
        string rest = $$"""{ "id": "trader", "inherits": "hero", "rules": { "store": { "rule": "items:store", "pays": { "gold": "{{(value[0] == '{' ? "item.value_in(gold)" : "item.value * 0.5")}}" } } } }]""";
        Assert.IsEmpty(Load(Trader.Replace("VALUE", value, StringComparison.Ordinal) + rest, "[]"));
        (EntityId hero, EntityId trader, EntityId sword) = (Make("hero"), Make("trader"), Make("sword"));
        _world.Step();
        Assert.AreEqual(pays, Ask(trader, hero, sword, TradeSide.VisitorSells));

        Assert.Contains("'blaade'", Assert.ContainsSingle(Load(Trader.Replace("VALUE", value.Replace("blade", "blaade", StringComparison.Ordinal), StringComparison.Ordinal) + rest, "[]")));
        Assert.Contains("cannot be null", Assert.ContainsSingle(Load(Trader.Replace("VALUE", "{ \"gold\": null }", StringComparison.Ordinal) + rest, "[]")));
    }

    [TestMethod]
    public void RuleOfTheVisitorAndTheQualityOfTheItemCount()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId smith) = (Make("hero"), Make("smith"));
        NewEntity sword = _entities.Make(new DefinitionId("sword"), new NavigationPlace(default));
        EntityId rare = _world.Create(sword with { Rules = [.. sword.Rules, new MadeItem(5, new("rare"), [])] });
        _world.Attach(hero, new Discount(0.5));
        _world.Step();

        Assert.AreEqual(230, _stores.GetValue(_world.View, rare));
        // Half off, and only for the gold.
        Assert.AreEqual("127 gold, 5 iron", Ask(smith, hero, rare, TradeSide.StoreSells));
        Assert.AreEqual("115 gold", Ask(smith, hero, rare, TradeSide.VisitorSells));
    }

    [TestMethod]
    public void StoreWithoutAPriceSellsNothing()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId beggar, EntityId sword) = (Make("hero"), Make("beggar"), Make("sword"));
        _world.Step();

        Assert.AreEqual((null, "10 gold"), (Ask(beggar, hero, sword, TradeSide.StoreSells), Ask(beggar, hero, sword, TradeSide.VisitorSells)));
        Assert.IsNull(Ask(hero, beggar, sword, TradeSide.VisitorSells));

        // Another rule takes the place of the first.
        _world.Attach(beggar, new Store { Price = new() { ["iron"] = Formula.FromNumber(3) } });
        _world.Step();
        Assert.AreEqual(("3 iron", null), (Ask(beggar, hero, sword, TradeSide.StoreSells), Ask(beggar, hero, sword, TradeSide.VisitorSells)));
    }

    private (double Gold, double Iron) Money(EntityId who) => (_world.View.Get(who, _amounts[new("gold")]), _world.View.Get(who, _amounts[new("iron")]));

    private DefinitionId? WhyNot(EntityId visitor, EntityId store, params ItemMove[] moves) => _world.Check(new MoveItems(moves) { By = visitor, PaymentBy = store })?.Kind;

    private void Trade(EntityId visitor, EntityId store, params ItemMove[] moves)
    {
        _world.MoveItems(new MoveItems(moves) { By = visitor, PaymentBy = store });
        _world.Step();
        _world.Events.Deliver();
    }

    private bool Holds(EntityId who, EntityId item) => _world.View.TryGetHolder(item, out EntityId holder) && holder == who;

    [TestMethod]
    public void WhoBuysPaysInEveryAmountOrGetsNothing()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId smith) = (Make("hero"), Make("smith"));
        NewEntity sword = _entities.Make(new DefinitionId("sword"), new NavigationPlace(default));
        EntityId good = _world.Create(sword with { Rules = [.. sword.Rules, new MadeItem(3, new("none"), [])] });
        EntityId better = _world.Create(sword with { Rules = [.. sword.Rules, new MadeItem(4, new("none"), [])] });
        _world.Step();
        _world.MoveItems(new MoveItems([new(good, default, smith), new(better, default, smith)]));
        _world.Step();

        // It has 3 iron, and the better one costs 4.
        Assert.AreEqual(ItemRefusals.NotEnough, WhyNot(hero, smith, new ItemMove(better, smith, hero)));
        Trade(hero, smith, new ItemMove(better, smith, hero));
        Assert.AreEqual((false, (97d, 3d)), (Holds(hero, better), Money(hero)));

        Trade(hero, smith, new ItemMove(good, smith, hero));
        Assert.AreEqual((true, (72d, 0d)), (Holds(hero, good), Money(hero)));
    }

    [TestMethod]
    public void WhatIsSetIntoAnItemIsTradedWithIt()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId smith, EntityId sword, EntityId gem) = (Make("hero"), Make("smith"), Make("sword"), Make("gem"));
        _world.Step();
        _world.MoveItems(new MoveItems([new(sword, default, hero), new(gem, default, sword) { Slots = SlotSet.Of(0) }]));
        _world.Step();

        Assert.AreEqual(("33 gold", "15 gold"), (Ask(smith, hero, sword, TradeSide.StoreSells), Ask(smith, hero, sword, TradeSide.VisitorSells)));
        Trade(hero, smith, new ItemMove(sword, hero, smith));
        Assert.AreEqual((true, 100d), (Holds(smith, sword), Money(hero).Gold));
        Assert.AreEqual(ItemRefusals.NotForSale, WhyNot(hero, smith, new ItemMove(gem, sword, hero)));
        Trade(hero, smith, new ItemMove(sword, smith, hero));
        Assert.AreEqual((true, true, 67d), (Holds(hero, sword), Holds(sword, gem), Money(hero).Gold));
    }

    [TestMethod]
    public void NothingIsPaidForWhatStaysOrIsGone()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId smith, EntityId gone) = (Make("hero"), Make("smith"), Make("sword"));
        List<EntityId> nails = [];
        for (int index = 0; index < 100; index++)
        {
            nails.Add(Make("nail"));
        }
        _world.Step();
        _world.MoveItems(new MoveItems([.. nails.Take(98).Select(nail => new ItemMove(nail, default, hero) { Joins = true }), .. nails.Skip(98).Select(nail => new ItemMove(nail, default, smith) { Joins = true })]));
        _world.Remove(gone);
        _world.Step();
        (EntityId pile, EntityId two) = (nails.First(nail => _world.View.Exists(nail) && Holds(hero, nail)), nails.First(nail => _world.View.Exists(nail) && Holds(smith, nail)));

        Assert.AreEqual(ItemRefusals.NoRoom, WhyNot(hero, smith, new ItemMove(two, smith, hero) { Into = pile }));
        Assert.IsNull(WhyNot(hero, smith, new ItemMove(two, smith, hero) { Into = pile, Count = 1 }));
        Assert.IsNotNull(WhyNot(hero, smith, new ItemMove(gone, smith, hero)));
        Assert.AreEqual(Refusal.Gone, _world.View.AskPayment(new MoveItems([new(gone, smith, hero)]) { By = hero, PaymentBy = smith }, []));
    }

    [TestMethod]
    [DataRow(0, "10", 3, 2)]
    [DataRow(49.8, "196", 52.8, 45.2)]
    public void SaleAtAFullPursePaysWhatFitsAndTellsWhatIsLeft(double spent, string value, double fits, double left)
    {
        Assert.IsEmpty(Load(Entities.Replace("10 + 4 * item_level + 100 * rarity_rank", value, StringComparison.Ordinal)));
        (EntityId hero, EntityId smith, EntityId sword) = (Make("hero"), Make("smith"), Make("sword"));
        _world.Step();
        _world.MoveItems(new MoveItems([new(sword, default, hero)]) { Payments = spent > 0 ? [new(hero, default, _amounts[new("gold")], spent)] : null });
        _world.Step();
        _world.Events.Deliver();
        List<AmountPaid> paid = [];
        _world.Events.Listen<AmountPaid>(one => paid.Add(one.Event));

        Trade(hero, smith, new ItemMove(sword, hero, smith));

        Assert.AreEqual((true, (100d, 3d)), (Holds(smith, sword), Money(hero)));
        AmountPaid told = Assert.ContainsSingle(paid);
        Assert.AreEqual((hero, hero), (told.To, told.Doer));
        Assert.AreEqual(fits, told.By, 1e-9);
        Assert.AreEqual(left, told.Left, 1e-9);
    }

    [TestMethod]
    public void WhoeverPaysWhatFitsLosesTheRestToo()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId smith, EntityId sword) = (Make("hero"), Make("smith"), Make("sword"));
        _world.Step();

        _world.MoveItems(new MoveItems([new(sword, default, hero)]) { Payments = [new(hero, smith, _amounts[new("gold")], 10) { PaysWhatFits = true }] });
        _world.Step();

        Assert.AreEqual((87d, 100d), (Money(hero).Gold, Money(smith).Gold));
        Assert.AreEqual(ItemRefusals.NotEnough, _world.Check(new MoveItems([new(sword, hero, smith)]) { Payments = [new(hero, smith, _amounts[new("gold")], 90) { PaysWhatFits = true }] })?.Kind);
    }

    [TestMethod]
    public void TradeIsRoundedAsAWhole()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId smith, EntityId first, EntityId second) = (Make("hero"), Make("smith"), Make("nail"), Make("nail"));
        EntityId third = Make("nail");
        _world.Step();

        // Each pays 0.35, so one alone gives nothing.
        Trade(hero, smith, new ItemMove(first, default, smith), new ItemMove(second, default, smith), new ItemMove(third, default, smith));

        Assert.AreEqual((98d, 3d), Money(hero));
    }

    [TestMethod]
    public void PriceThatRoseSinceItWasAgreedIsNotPaid()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId smith, EntityId sword) = (Make("hero"), Make("smith"), Make("sword"));
        _world.Step();
        _world.MoveItems(new MoveItems([new(sword, default, smith)]));
        EntityId discount = _world.Attach(hero, new Discount(0.5));
        _world.Step();
        List<Payment> seen = [];
        MoveItems buys = new([new ItemMove(sword, smith, hero)]) { By = hero, PaymentBy = smith };
        Assert.IsNull(_world.View.AskPayment(buys, seen));
        buys = buys with { Agreed = seen };
        Assert.AreEqual(6, Assert.ContainsSingle(seen).By);
        Assert.IsNull(_world.Check(buys));
        Assert.IsNull(_world.Check(buys with { Payments = [new(hero, default, _amounts[new("iron")], 1)] }));

        _world.End(discount);
        _world.Step();
        Assert.AreEqual(ItemRefusals.PriceChanged, _world.Check(buys)?.Kind);

        // A lower price is no surprise that anybody minds.
        _world.Attach(hero, new Discount(0.9));
        _world.MoveItems(buys);
        _world.Step();
        Assert.AreEqual((true, (95d, 3d)), (Holds(hero, sword), Money(hero)));
    }

    [TestMethod]
    public void WhatIsNoGoodIsNotTraded()
    {
        Assert.IsEmpty(Load(Entities.Replace("\"other\": { \"takesRest\": true }", "\"other\": { \"takes\": \"blade\" }", StringComparison.Ordinal)));
        (EntityId hero, EntityId smith, EntityId worn, EntityId full) = (Make("hero"), Make("smith"), Make("sword"), Make("sword"));
        (EntityId key, EntityId inside, EntityId found) = (Make("gem"), Make("sword"), Make("gem"));
        _world.Step();
        _world.MoveItems(new MoveItems([new(worn, default, smith) { Slots = SlotSet.Of(0) }, new(full, default, smith), new(key, default, smith), new(inside, default, full)]));
        _world.Step();

        Assert.AreEqual(ItemRefusals.NotForSale, WhyNot(hero, smith, new ItemMove(worn, smith, hero)));
        Assert.AreEqual(ItemRefusals.NotForSale, WhyNot(hero, smith, new ItemMove(key, smith, hero)));
        List<PricePart> price = [];
        Assert.AreEqual(ItemRefusals.NotForSale, _stores.AskPrice(_world.View, smith, hero, inside, TradeSide.StoreSells, price)?.Kind);
        Assert.AreEqual(ItemRefusals.HoldsOthers, _stores.AskPrice(_world.View, smith, hero, full, TradeSide.StoreSells, price)?.Kind);
        Assert.AreEqual(ItemRefusals.NotWanted, _stores.AskPrice(_world.View, smith, hero, found, TradeSide.VisitorSells, price)?.Kind);
        Assert.IsEmpty(price);
        Assert.AreEqual(ItemRefusals.NotForSale, WhyNot(hero, smith, new ItemMove(inside, full, hero)));
        Assert.AreEqual(ItemRefusals.HoldsOthers, WhyNot(hero, smith, new ItemMove(full, smith, hero)));
        Assert.AreEqual(ItemRefusals.NotWanted, WhyNot(hero, smith, new ItemMove(found, default, smith)));
    }

    private string Goods(EntityId store, string group)
    {
        List<EntityId> goods = [];
        _stores.GetGoods(_world.View, store, new(group), goods);
        return string.Join(", ", goods.Select(item => $"{_world.View.GetCount(item)} {(_entities.TryGet(_world.View, item, out EntityDefinition? what) ? what.Id : default)}"));
    }

    private void Look(EntityId store, string group, EntityId visitor)
    {
        _world.Attach(store, new DrawStock(new(group), new WeakId(visitor)));
        _world.Step();
    }

    [TestMethod]
    public void WhatIsEndlessIsThereAgainForTheNext()
    {
        string restocking = Entities.Replace("\"table\": \"nails\"", "\"table\": \"nails\", \"restocks\": 1", StringComparison.Ordinal);
        Assert.IsEmpty(Load(restocking.Replace("10 + 4 * item_level + 100 * rarity_rank", "10 + item_level", StringComparison.Ordinal), """
            [{ "id": "blades", "pools": [{ "entries": [{ "item": "sword", "level": 3, "endless": true }] }] },
             { "id": "nails", "pools": [{ "entries": [{ "item": "nail", "amount": { "least": 10, "most": 10 }, "endless": true }] }] }]
            """));
        (EntityId hero, EntityId smith) = (Make("hero"), Make("smith"));
        _world.Step();
        Look(smith, "blades", hero);
        Look(smith, "nails", hero);
        EntityId sword = Only("blades");
        EntityId nails = Only("nails");
        List<Payment> seen = [];
        MoveItems buys = new([new(sword, smith, hero)]) { By = hero, PaymentBy = smith };
        Assert.IsNull(_world.View.AskPayment(buys, seen));

        _world.MoveItems(buys with { Agreed = seen });
        _world.MoveItems(new MoveItems([new(nails, smith, hero) { Count = 4, Joins = true }]) { By = hero, PaymentBy = smith });
        _world.MoveItems(new MoveItems([new(nails, smith, hero) { Count = 3, Joins = true }]) { By = hero, PaymentBy = smith });
        _world.Step();

        Assert.IsTrue(Holds(hero, sword));
        Assert.AreEqual(("1 sword", "10 nail", nails), (Goods(smith, "blades"), Goods(smith, "nails"), Only("nails")));
        Assert.AreEqual((3, true), (Stores.GetLevel(_world.View, Only("blades")), _stores.IsEndless(_world.View, Only("blades"))));

        // Also once it is time to fill it anew, as long as nobody has looked again.
        for (int step = 0; step < 20; step++)
        {
            _world.Step();
        }
        Assert.IsFalse(_stores.IsDrawn(_world.View, smith, new("nails")));
        Trade(hero, smith, new ItemMove(nails, smith, hero) { Joins = true });
        Assert.AreEqual("10 nail", Goods(smith, "nails"));

        EntityId Only(string group)
        {
            List<EntityId> goods = [];
            _stores.GetGoods(_world.View, smith, new(group), goods);
            return Assert.ContainsSingle(goods);
        }
    }

    [TestMethod]
    public void WhatIsEndlessStaysSoInAStoreOfARecord()
    {
        string entities = Entities.Replace("10 + 4 * item_level + 100 * rarity_rank", "10 + item_level", StringComparison.Ordinal);
        const string Endless = """[{ "id": "blades", "pools": [{ "entries": [{ "item": "sword", "level": 3, "endless": true }] }] }, { "id": "nails", "pools": [] }]""";
        Assert.IsEmpty(Load(entities, Endless));
        EntityId smith = Make("smith");
        _world.Step();
        Look(smith, "blades", smith);
        ThingRecord record = _entities.TakeRecord(_world.View, smith);

        Assert.IsEmpty(Load(entities, Endless));
        EntityId hero = Make("hero");
        smith = _world.Create(_entities.Make(record, new NavigationPlace(default)));
        _world.Step();
        Assert.AreEqual("1 sword", Goods(smith, "blades"));

        List<EntityId> held = [];
        _stores.GetGoods(_world.View, smith, new("blades"), held);
        Trade(hero, smith, new ItemMove(held[0], smith, hero));
        Assert.AreEqual((true, "1 sword"), (Holds(hero, held[0]), Goods(smith, "blades")));
    }

    [TestMethod]
    public void GroupIsFilledAnewSoLongAfterTheLastVisit()
    {
        Assert.IsEmpty(Load(Entities.Replace("\"table\": \"nails\"", "\"table\": \"nails\", \"restocks\": 5", StringComparison.Ordinal)));
        (EntityId hero, EntityId smith, EntityId own) = (Make("hero"), Make("smith"), Make("nail"));
        List<bool> news = [];
        _world.Events.Listen<StockDrawn>(one => news.Add(one.Event.IsNew));
        _world.Step();
        Look(smith, "nails", hero);
        List<EntityId> goods = [];
        _stores.GetGoods(_world.View, smith, new("nails"), goods);
        Trade(hero, smith, new ItemMove(goods[0], smith, hero) { Count = 6 }, new ItemMove(own, default, smith));
        Assert.AreEqual("1 nail, 4 nail", Goods(smith, "nails"));

        Wait(3);
        Look(smith, "nails", hero);
        Wait(3);
        Look(smith, "nails", hero);
        Assert.AreEqual("1 nail, 4 nail", Goods(smith, "nails"));

        Wait(6);
        Assert.IsFalse(_stores.IsDrawn(_world.View, smith, new("nails")));
        Look(smith, "nails", hero);
        Assert.AreEqual("1 nail, 10 nail", Goods(smith, "nails"));
        _world.Attach(smith, new DrawStock(new("nails")) { Anew = true });
        _world.Step();
        _world.Events.Deliver();
        Assert.AreEqual("1 nail, 10 nail", Goods(smith, "nails"));
        Assert.AreEqual("True False False True True", string.Join(' ', news));

        void Wait(int seconds)
        {
            for (int step = 0; step < seconds * 10; step++)
            {
                _world.Step();
            }
        }
    }

    // 3 * 4 is its value, and 2 * 4 the rest.
    [TestMethod]
    public void AnAttributeOfAnItemCountsInItsValueAndInAPrice()
    {
        Assert.IsEmpty(Load(Entities.Replace("item.value * (1.2 - visitor.charm / 100)", "item.value + 2 * item.charm", StringComparison.Ordinal)
            .Replace("\"value\": 20", "\"value\": \"3 * charm\", \"attributes\": { \"charm\": 4 }", StringComparison.Ordinal)));
        (EntityId hero, EntityId smith, EntityId gem) = (Make("hero"), Make("smith"), Make("gem"));
        _world.Step();
        _world.MoveItems(new MoveItems([new(gem, default, smith)]));
        _world.Step();

        List<PricePart> price = [];
        Assert.IsTrue(_stores.TryGetPrice(_world.View, smith, hero, gem, TradeSide.StoreSells, price));
        Assert.AreEqual(20, Assert.ContainsSingle(price).By);
    }

    [TestMethod]
    public void WhatWasSoldCanBeBoughtBackForTheSame()
    {
        Assert.IsEmpty(Load(Entities.Replace("item.value * (1.2 - visitor.charm / 100)", "item.traded_for > 0 ? item.traded_for : item.value * 1.5", StringComparison.Ordinal)));
        (EntityId hero, EntityId smith, EntityId sword, EntityId gem, EntityId nail) = (Make("hero"), Make("smith"), Make("sword"), Make("gem"), Make("nail"));
        _world.Step();
        _world.MoveItems(new MoveItems([new(sword, default, hero), new(gem, default, sword) { Slots = SlotSet.Of(0) }, new(nail, default, hero)]));
        _world.Step();

        Assert.AreEqual(0, _attributes.Get(_world.View, gem, _attributes[new("paid")]));

        // 5 for the sword, 10 for the gem in it and 0.35 for the nail, together 15.
        Trade(hero, smith, new ItemMove(sword, hero, smith), new ItemMove(nail, hero, smith));
        double ofGem = 10 * 15 / 15.35;
        Assert.AreEqual(ofGem, _stores.GetTradedFor(_world.View, gem), 1e-5);
        Assert.AreEqual(ofGem, _attributes.Get(_world.View, gem, _attributes[new("paid")]), 1e-5);
        Trade(hero, smith, new ItemMove(sword, smith, hero), new ItemMove(nail, smith, hero));

        Assert.AreEqual((true, 85d), (Holds(hero, sword), Money(hero).Gold));
        Assert.AreEqual(ofGem, _stores.GetTradedFor(_world.View, gem), 1e-5);
    }

    private static readonly string TakesBack = Entities.Replace("item.value * (1.2 - visitor.charm / 100)", "item.value * 1.5", StringComparison.Ordinal)
        .Replace("item.value * 0.5", "item.traded_for > 0 ? item.traded_for : item.value * 0.5", StringComparison.Ordinal);

    [TestMethod]
    public void AStoreTakesItsGoodsBackForWhatTheyCost()
    {
        Assert.IsEmpty(Load(TakesBack));
        (EntityId hero, EntityId smith, EntityId beggar) = (Make("hero"), Make("smith"), Make("beggar"));
        _world.Step();
        Look(smith, "blades", hero);
        List<EntityId> goods = [];
        _stores.GetGoods(_world.View, smith, new("blades"), goods);
        (EntityId sword, EntityId other) = (goods[0], goods[1]);

        Trade(hero, smith, new ItemMove(sword, smith, hero));
        Assert.AreEqual(82, Money(hero).Gold);
        Trade(hero, smith, new ItemMove(sword, hero, smith));
        Assert.AreEqual(97, Money(hero).Gold);

        // Not without a trade.
        _world.MoveItems(new MoveItems([new(sword, smith, hero), new(other, smith, hero)]));
        _world.Step();
        Assert.AreEqual((0d, 0d), (_stores.GetTradedFor(_world.View, sword), _stores.GetTradedFor(_world.View, other)));
        Trade(hero, beggar, new ItemMove(sword, hero, beggar));
        Assert.AreEqual(10, _stores.GetTradedFor(_world.View, sword));
    }

    [TestMethod]
    public void WhatWasPaidIsKnownInAnotherWorld()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId smith, EntityId sword) = (Make("hero"), Make("smith"), Make("sword"));
        _world.Step();
        _world.MoveItems(new MoveItems([new(sword, default, smith)]));
        _world.Step();
        Trade(hero, smith, new ItemMove(sword, smith, hero));
        Assert.AreEqual(11, _stores.GetTradedFor(_world.View, sword, "gold"));
        ThingRecord record = _entities.TakeRecord(_world.View, hero);

        Assert.IsEmpty(Load());
        hero = _world.Create(_entities.Make(record, new NavigationPlace(default)));
        _world.Step();
        List<EntityId> held = [];
        _world.View.FindHeld(hero, held);
        Assert.AreEqual(11, _stores.GetTradedFor(_world.View, Assert.ContainsSingle(held), "gold"));
    }

    [TestMethod]
    public void APileRemembersTheLowerOfWhatWasPaidForItsParts()
    {
        Assert.IsEmpty(Load(TakesBack));
        (EntityId hero, EntityId friend, EntityId smith, EntityId found) = (Make("hero"), Make("hero"), Make("smith"), Make("nail"));
        _world.Step();
        Look(smith, "nails", hero);
        List<EntityId> goods = [];
        _stores.GetGoods(_world.View, smith, new("nails"), goods);

        // 4.2 becomes 5, and 3.15 becomes 4.
        Trade(hero, smith, new ItemMove(goods[0], smith, hero) { Count = 4, Joins = true });
        Trade(hero, smith, new ItemMove(goods[0], smith, hero) { Count = 3, Joins = true });
        EntityId pile = Assert.ContainsSingle(HeldBy(hero));
        Assert.AreEqual((7, 1.25), (_world.View.GetCount(pile), _stores.GetTradedFor(_world.View, pile)));

        Move(new ItemMove(pile, hero, friend) { Count = 2 });
        Move(new ItemMove(found, default, hero) { Joins = true });
        EntityId part = Assert.ContainsSingle(HeldBy(friend));
        Assert.AreEqual((6, 0d, 1.25), (_world.View.GetCount(pile), _stores.GetTradedFor(_world.View, pile), _stores.GetTradedFor(_world.View, part)));

        // Those that go to the store together become one pile, for 2.1 and 2.5.
        Move(new ItemMove(part, friend, hero));
        Trade(hero, smith, new ItemMove(pile, hero, smith) { Joins = true }, new ItemMove(part, hero, smith) { Joins = true });
        EntityId sold = Assert.ContainsSingle(HeldBy(smith).Where(one => _stores.GetTradedFor(_world.View, one) > 0));
        Assert.AreEqual((8, 0.5), (_world.View.GetCount(sold), _stores.GetTradedFor(_world.View, sold)));

        void Move(ItemMove move)
        {
            _world.MoveItems(new MoveItems([move]));
            _world.Step();
        }

        List<EntityId> HeldBy(EntityId who)
        {
            List<EntityId> held = [];
            _world.View.FindHeld(who, held);
            return held;
        }
    }

    [TestMethod]
    public void GroupIsDrawnOnceForWhoeverLooksFirst()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId smith) = (Make("hero"), Make("smith"));
        List<StockDrawn> told = [];
        _world.Events.Listen<StockDrawn>(one => told.Add(one.Event));
        _world.Step();
        Assert.AreEqual(("", false, true), (Goods(smith, "blades"), _stores.IsDrawn(_world.View, smith, new("blades")), _stores.IsDrawn(_world.View, smith, new("other"))));

        // Twice in one step, and once more later.
        _world.Attach(smith, new DrawStock(new("blades"), new WeakId(hero)));
        Look(smith, "blades", hero);
        Look(smith, "blades", hero);
        _world.Events.Deliver();

        Assert.AreEqual(("1 sword, 1 sword", ""), (Goods(smith, "blades"), Goods(smith, "nails")));
        Assert.AreEqual(new StockDrawn(smith, new("blades"), hero, 0), Assert.ContainsSingle(told));
        Assert.AreEqual("ore:same-as-present", _world.Check(new Attach(smith, new DrawStock(new("blades"))))?.Kind.ToString());
        Assert.IsNotNull(_world.Check(new Attach(hero, new DrawStock(new("blades")))));
    }

    [TestMethod]
    public void LuckIsNoneOfWhomADrawHasNot()
    {
        const string Drawn = """[{ "id": "blades", "pools": [{ "entries": [{ "item": "sword", "level": 5 }] }] }, { "id": "nails", "pools": [] }]""";
        string entities = Entities.Replace("""{ "id": "leaf",""", """{ "id": "chest", "holds": [{ "table": "blades" }] }, { "id": "leaf",""", StringComparison.Ordinal);
        Assert.IsEmpty(Load(entities, Drawn, "killer.charm + visitor.charm"));
        (EntityId hero, EntityId smith, EntityId chest) = (Make("hero"), Make("smith"), Make("chest"));
        _world.Attach(smith, new DrawStock(new("blades"), new WeakId(hero)));

        _world.Step();

        Assert.AreEqual("1 sword", Goods(smith, "blades"));
        List<EntityId> held = [];
        _world.View.FindHeld(chest, held);
        Assert.HasCount(1, held);
    }

    [TestMethod]
    public void WhatIsSoldLiesInTheGroupThatTakesItAndApartFromWhatWasDrawn()
    {
        Assert.IsEmpty(Load());
        (EntityId hero, EntityId smith, EntityId sword, EntityId nail, EntityId leaf) = (Make("hero"), Make("smith"), Make("sword"), Make("nail"), Make("leaf"));
        _world.Step();
        Look(smith, "nails", hero);
        _world.MoveItems(new MoveItems([new(sword, default, smith), new(nail, default, smith) { Joins = true }, new(leaf, default, smith)]));
        _world.Step();
        Assert.AreEqual(("1 sword", "1 nail, 10 nail", "1 leaf"), (Goods(smith, "blades"), Goods(smith, "nails"), Goods(smith, "other")));

        // Once a visitor has both, they are alike again.
        List<EntityId> nails = [];
        _stores.GetGoods(_world.View, smith, new("nails"), nails);
        _world.MoveItems(new MoveItems([new(nails[0], smith, hero)]));
        _world.Step();
        _world.MoveItems(new MoveItems([new(nails[1], smith, hero) { Count = 4, Joins = true }]));
        _world.Step();
        Assert.AreEqual((5, "6 nail"), (_world.View.GetCount(nails[0]), Goods(smith, "nails")));

        _world.MoveItems(new MoveItems([new(nails[1], smith, hero) { Joins = true }]));
        _world.Step();
        Assert.AreEqual((11, ""), (_world.View.GetCount(nails[0]), Goods(smith, "nails")));
    }

    [TestMethod]
    public void StoreWhoseConditionFailsDoesNotTrade()
    {
        Assert.IsEmpty(Load(Entities.Replace("\"items:store\", \"price\"", "\"items:store\", \"while\": \"charm < 5\", \"price\"", StringComparison.Ordinal)));
        (EntityId hero, EntityId smith, EntityId sword) = (Make("hero"), Make("smith"), Make("sword"));
        _world.Step();

        Assert.IsNull(Ask(smith, hero, sword, TradeSide.StoreSells));
        Assert.AreEqual("ore:does-not-trade", _world.Check(new Attach(smith, new DrawStock(new("blades"))))?.Kind.ToString());
        Assert.AreEqual(ItemRefusals.DoesNotTrade, WhyNot(hero, smith, new ItemMove(sword, default, smith)));
        Assert.AreEqual(ItemRefusals.DoesNotTrade, WhyNot(smith, hero, new ItemMove(sword, default, hero)));
    }

    [TestMethod]
    public void PriceWithoutANumberIsNone()
    {
        Assert.IsEmpty(Load(Entities.Replace("item.value * 0.5", "item.value / (visitor.charm - 10)", StringComparison.Ordinal)));
        (EntityId hero, EntityId smith, EntityId sword) = (Make("hero"), Make("smith"), Make("sword"));
        _world.Step();

        Assert.IsNull(Ask(smith, hero, sword, TradeSide.VisitorSells));
        Assert.AreEqual("11 gold", Ask(smith, hero, sword, TradeSide.StoreSells));
    }

    [TestMethod]
    public void ValueCanDifferByAmount()
    {
        Assert.IsEmpty(Load("""
            [
              { "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "store": { "rule": "items:store",
                "price": { "gold": "item.value_in(gold) * 2", "iron": "item.value_in(iron)" } } } },
              { "id": "sword", "isItem": true, "value": { "gold": 100, "iron": 5 } },
              { "id": "ring", "isItem": true, "value": { "gold": 30 } }
            ]
            """, loot: "[]"));
        (EntityId smith, EntityId sword, EntityId ring) = (Make("hero"), Make("sword"), Make("ring"));
        _world.Step();

        Assert.AreEqual(("200 gold, 5 iron", "60 gold"), (Ask(smith, smith, sword, TradeSide.StoreSells), Ask(smith, smith, ring, TradeSide.StoreSells)));
    }

    [TestMethod]
    [DataRow("\"pays\": { \"gold\": \"item.value\" }", "\"pays\": {}", "A store has a 'price'")]
    [DataRow("\"pays\": { \"gold\": \"item.value\" }", "\"pays\": { \"gold\": \"charm\" }", "each by its role in front")]
    [DataRow("\"pays\": { \"gold\": \"item.value\" }", "\"pays\": { \"wood\": 1 }", "There is no amount 'wood'.")]
    [DataRow("\"pays\": { \"gold\": \"item.value\" }", "\"pays\": { \"gold\": \"item.value_in(gold)\" }", "The items have a single value")]
    [DataRow("\"pays\": { \"gold\": \"item.value\" }", "\"pays\": { \"gold\": \"item.value\" }, \"while\": \"value_in(gold) > 0\"", "since nothing tells when that changes")]
    [DataRow("\"takesRest\": true", "\"takesRest\": false", "The group 'other' never has anything.")]
    [DataRow("\"takes\": \"nail\"", "\"takesRest\": true", "Only one group of a store takes the rest.")]
    [DataRow("\"takes\": \"nail\"", "\"takes\": \"nial\"", "nial")]
    [DataRow("\"table\": \"nails\"", "\"table\": \"of_the_dead\"", "The table 'of_the_dead' reads the 'killer', and there is only the store")]
    [DataRow("{ \"id\": \"leaf\"", "{ \"id\": \"chest\", \"isItem\": true, \"holds\": [{ \"table\": \"blades\" }] }, { \"id\": \"leaf\"", "reads the 'visitor', whom only a store has.")]
    [DataRow("\"value\": 0.7", "\"value\": \"value * 2\"", "The value cannot read itself.")]
    [DataRow("\"value\": 0.7", "\"value\": \"visitor.charm\"", "The value reads the item alone")]
    [DataRow("\"leaf\", \"isItem\": true", "\"leaf\", \"value\": 1", "Only an item has a value.")]
    public void WrongPriceOrValueIsAProblem(string right, string wrong, string message) =>
        Assert.Contains(message, Assert.ContainsSingle(Load(Entities.Replace(right, wrong, StringComparison.Ordinal))));

    [TestMethod]
    public void ItemsWithBothWaysOfValueAreAProblem()
    {
        string[] problems = Load(Entities.Replace("\"value\": 0.7", "\"value\": { \"gold\": 0.7 }", StringComparison.Ordinal));

        Assert.Contains(static problem => problem.Contains("Other items have a value for each amount", StringComparison.Ordinal), problems);
        Assert.Contains(static problem => problem.Contains("which is 0", StringComparison.Ordinal), problems);
    }

    [TestMethod]
    public void WhatIsEndlessIsFilledUpInAStoreWithoutAFreeCell()
    {
        Assert.IsEmpty(Load(Entities, """
            [{ "id": "blades", "pools": [] },
             { "id": "nails", "pools": [{ "entries": [{ "item": "nail", "amount": { "least": 10, "most": 10 }, "endless": true }] }] }]
            """));
        (EntityId hero, EntityId smith) = (Make("hero"), Make("smith"));
        _full = smith;
        _world.Step();
        Look(smith, "nails", hero);
        List<EntityId> goods = [];
        _stores.GetGoods(_world.View, smith, new("nails"), goods);

        Trade(hero, smith, new ItemMove(goods[0], smith, hero) { Count = 4, Joins = true });

        Assert.AreEqual("10 nail", Goods(smith, "nails"));
    }
}
