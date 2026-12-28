// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Characters.Equipment;
using Ore.Characters.Inventories;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Presentation.Items;
using Ore.Simulation;
using Ore.Simulation.Amounts;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Trade;

namespace Ore.Presentation.Tests.Items;

[TestClass]
public sealed class ItemActionsTests
{
    // Four by two for everybody. Swords and axes are one by two, a shield is two by two, and the rest takes one cell.
    private sealed class Grid : GridRoom
    {
        public EntityDefinitions Entities { get; set; } = null!;

        protected override GridSize GetGridSize(EntityId holder, ReadOnlySpan<HeldItem> items, WorldView world) => new(4, 2);

        protected override GridSize? GetItemSize(EntityId item, WorldView world) => Entities.TryGet(world, item, out EntityDefinition? kind)
            ? kind.Id.Value switch { "sword" or "axe" => new(1, 2), "shield" => new(2, 2), "gem" => null, _ => new(1, 1) }
            : null;
    }

    // Nothing is put into the last column of whoever has it.
    private sealed record Narrow : RuleParameters;

    private sealed class NarrowRule : Rule<Narrow>, IRefuse<MoveItems>
    {
        public Refusal? Refuse(RuleAnswer rule, in MoveItems request, Role role) =>
            request.Moves.Any(static move => move.Cell is { Column: 3 }) ? new("it is too narrow there") : null;
    }

    private readonly RuleSchema _schema;
    private World _world;
    private readonly EntityDefinitions _entities;
    private readonly Equipment _equipment;
    private readonly ItemActions _actions;
    private readonly Amount _gold;
    private readonly EntityId _hero;
    private readonly EntityId _chest;

    public ItemActionsTests()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["amounts/all.json"] = """[{ "id": "gold", "most": 100 }]""",
            ["equipment/all.json"] = """[{ "id": "human", "slots": { "hand": "arm", "spare": "arm" }, "sets": [["hand"], ["spare"]] }]""",
            ["entities/all.json"] = """
                [{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "amounts": ["gold"] },
                 { "id": "chest", "body": { "radius": 0.4, "height": 1 } },
                 { "id": "smith", "inherits": "chest", "rules": { "store": { "rule": "items:store", "price": { "gold": "item.value * 2" }, "pays": { "gold": "item.value" } } } },
                 { "id": "floor", "body": { "radius": 0.4, "height": 1 } },
                 { "id": "sword", "isItem": true, "takes": { "arm": 1 }, "value": 60 }, { "id": "axe", "isItem": true, "takes": { "arm": 1 } },
                 { "id": "shield", "isItem": true }, { "id": "ring", "isItem": true }, { "id": "gem", "isItem": true }, { "id": "helmet", "isItem": true, "value": 20 },
                 { "id": "arrow", "isItem": true, "stack": 20 }]
                """,
        });
        Grid grid = new();
        setup.Rules.AddItems(new ItemOptions { RoomOf = (world, holder) => _entities!.TryGet(world, holder, out EntityDefinition? kind) && kind.Id.Value == "floor" ? null : grid });
        GameAmounts amounts = setup.AddAmounts();
        _entities = setup.AddEntities(new EntityOptions());
        setup.AddStores();
        setup.Rules.AddRule("narrow", 1, new NarrowRule());
        grid.Entities = _entities;
        _equipment = setup.AddEquipment(_entities);
        _actions = new(_equipment);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems.Select(static problem => problem.Message)));
        _gold = amounts[new("gold")];
        _schema = schema;
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        (_hero, _chest) = (Create("hero"), Create("chest"));
    }

    [TestMethod]
    public void AnItemIsPutOnInTheSetInUseThenWhereNothingComesOffAndThenInExchange()
    {
        _world.ChooseSet(new ChooseSet(_hero, 1));
        (EntityId sword, EntityId axe, EntityId other) = (Give("sword", _hero), Give("axe", _chest), Give("sword", _hero));
        GridCell place = CellOf(other);

        Do(_actions.Equip(_world.View, _hero, _hero, sword), ItemLook.Free);
        Do(_actions.Equip(_world.View, _hero, _hero, axe), ItemLook.Free);
        Assert.AreEqual(("spare", "hand"), (SlotOf(sword), SlotOf(axe)));

        ItemAction exchange = _actions.Equip(_world.View, _hero, _hero, other);
        Assert.AreEqual(sword, exchange.Others.Single().Item);
        Do(exchange, ItemLook.Swap);
        Assert.AreEqual(("spare", place), (SlotOf(other), CellOf(sword)));

        Do(ItemActions.TakeOff(_world.View, _hero, _hero, axe), ItemLook.Free);
        Assert.AreEqual(ItemActionRefusals.AlreadyWorn, _actions.Equip(_world.View, _hero, _hero, other).Why?.Kind, "the hand is free, but it is worn");
        Assert.AreEqual(ItemRefusals.DoesNotFit, _actions.Equip(_world.View, _hero, _hero, Give("ring", _hero)).Why?.Kind);
        Assert.AreEqual(
            ItemActionRefusals.AlreadyWorn, _actions.Equip(_world.View, _hero, _hero, other, _equipment.SlotsOf("spare")).Why?.Kind);
    }

    [TestMethod]
    public void AnItemThatIsPutOnAnotherSwapsWithIt()
    {
        (EntityId ring, EntityId sword) = (Give("ring", _hero), Give("sword", _hero));
        (EntityId shield, EntityId first, EntityId second) = (Give("shield", _chest), Give("ring", _chest), Give("ring", _chest));
        Assert.AreEqual((new GridCell(2, 0), new GridCell(3, 0)), (CellOf(first), CellOf(second)));

        Assert.AreEqual(ItemActionRefusals.Outside, Put(sword, _chest, 0, 1).Why?.Kind);
        Assert.AreEqual(ItemActionRefusals.CoversSeveral, Put(shield, _chest, 2, 0).Why?.Kind);
        Assert.AreEqual(ItemActionRefusals.NoGrid, Put(sword, Create("floor"), 0, 0).Why?.Kind);

        EntityId fallen = _world.Create(_entities.Make(new DefinitionId("ring")) with { Item = new NewItem(new NavigationPlace(default)) });
        _world.Step();
        Assert.AreEqual(ItemActionRefusals.NoSwap, Put(fallen, _chest, 2, 0).Why?.Kind);

        List<GridCell> found = [];
        ItemActions.FindPlaces(_world.View, _hero, sword, _chest, found);
        Assert.AreSequenceEqual([new(0, 0), new(1, 0), new(2, 0), new(3, 0)], found);

        // With an axe beside the sword, the hero has no room for the shield.
        EntityId axe = Give("axe", _hero);
        ItemActions.FindPlaces(_world.View, _hero, sword, _chest, found);
        Assert.AreSequenceEqual([new(2, 0), new(3, 0)], found);
        _world.Remove(axe);
        _world.Step();

        // The shield has no room where the sword lay, and finds another place.
        Do(Put(sword, _chest, 1, 0), ItemLook.Swap);
        Assert.AreEqual((_chest, new GridCell(1, 0)), (HolderOf(sword), CellOf(sword)));
        Assert.AreEqual((_hero, new GridCell(1, 0)), (HolderOf(shield), CellOf(shield)));
        Assert.AreEqual(new GridCell(0, 0), CellOf(ring));
    }

    // Also where a rule of the game refuses single cells, so nothing that is found once for all cells may answer for it.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PlacesAreTheCellsWhereTheItemCanBePut(bool mayWait)
    {
        EntityId smith = Create("smith");
        foreach (string mine in (string[])["shield", "arrow", "ring", "helmet"])
        {
            Give(mine, _hero, mine == "arrow" ? 15 : 1);
        }
        foreach (string theirs in (string[])["sword", "ring", "arrow", "ring"])
        {
            Give(theirs, _chest, theirs == "arrow" ? 10 : 1);
            Give(theirs, smith, theirs == "arrow" ? 10 : 1);
        }
        EntityId fallen = _world.Create(_entities.Make(new DefinitionId("ring")) with { Item = new NewItem(new NavigationPlace(default)) });
        _world.Attach(_chest, new Narrow());
        _world.Step();

        List<EntityId> items = [fallen];
        List<EntityId> held = [];
        foreach (EntityId holder in (EntityId[])[_hero, _chest, smith])
        {
            _world.View.FindHeld(holder, held);
            items.AddRange(held);
        }
        List<GridCell> found = [];
        int all = 0;
        foreach (EntityId item in items)
        {
            foreach (EntityId to in (EntityId[])[_hero, _chest, smith])
            {
                foreach (int? count in (int?[])[null, 3])
                {
                    ItemActions.FindPlaces(_world.View, _hero, item, to, found, count, mayWait);
                    GridCell[] expected = [.. from row in Enumerable.Range(0, 2)
                                              from column in Enumerable.Range(0, 4)
                                              where ItemActions.SendTo(_world.View, _hero, item, to, new(column, row), count: count, mayWait: mayWait).IsPossible
                                              select new GridCell(column, row)];
                    Assert.AreSequenceEqual(expected, found);
                    all += found.Count;
                }
            }
        }
        Assert.IsGreaterThan(items.Count, all);
        ItemActions.FindPlaces(_world.View, _hero, items[1], _chest, found, mayWait: mayWait);
        Assert.IsFalse(found.Exists(static cell => cell.Column == 3));
    }

    [TestMethod]
    public void APileGoesIntoAnotherAndAPartOfItNeverSwaps()
    {
        (EntityId mine, EntityId sword) = (Give("arrow", _hero, 15), Give("sword", _hero));
        EntityId theirs = Give("arrow", _chest, 10);
        Do(Put(mine, _chest, 0, 0), ItemLook.Join);
        Assert.AreEqual((5, 20), (_world.View.GetCount(mine), _world.View.GetCount(theirs)));
        Assert.AreEqual(ItemLook.Swap, Put(mine, _chest, 0, 0).Look);

        Assert.AreEqual(ItemActionRefusals.NoSwap, Put(theirs, _hero, 1, 0, 3).Why?.Kind);
        Assert.AreEqual(ItemActionRefusals.NoSwap, Put(theirs, _chest, 0, 0, 3).Why?.Kind);
        Do(Put(theirs, _hero, 0, 0, 3), ItemLook.Join);
        Do(Put(theirs, _chest, 2, 1, 7), ItemLook.Free);
        Assert.AreEqual((8, 10), (_world.View.GetCount(mine), _world.View.GetCount(theirs)));

        // Without a cell it fills what is there.
        Do(ItemActions.SendTo(_world.View, _hero, theirs, _hero), ItemLook.Free);
        Assert.IsFalse(_world.Exists(theirs));
        Assert.AreEqual(18, _world.View.GetCount(mine));

        Do(ItemActions.Drop(_world.View, _hero, mine, new NavigationPlace(default), 4), ItemLook.Free);
        Assert.AreEqual(14, _world.View.GetCount(mine));
        Assert.AreEqual(new GridCell(1, 0), CellOf(sword));
    }

    [TestMethod]
    public void WhatAStoreHoldsIsBoughtAndNotTaken()
    {
        (EntityId smith, EntityId sword, EntityId axe) = (Create("smith"), Create("sword"), Create("axe"));
        _world.MoveItems(new MoveItems([new(sword, default, smith), new(axe, default, smith)]));
        _world.Step();

        // Everybody begins with 100 gold.
        ItemAction buys = ItemActions.SendTo(_world.View, _hero, sword, _hero);
        Assert.AreEqual((ItemActionNames.Buy, ItemRefusals.NotEnough), (buys.Name, buys.Why?.Kind));
        Assert.AreEqual(new Payment(_hero, default, _gold, 120), Assert.ContainsSingle(buys.Request.Agreed!));
        Assert.AreEqual((ItemActionNames.Buy, ItemRefusals.NotEnough), (_actions.Equip(_world.View, _hero, _hero, sword) is var worn ? worn.Name : "", worn.Why?.Kind));
        Assert.AreEqual(ItemRefusals.NotForSale, ItemActions.SendTo(_world.View, _hero, axe, _hero).Why?.Kind);
        Assert.AreEqual(ItemRefusals.Elsewhere, _actions.Use(_world.View, _hero, sword).Why?.Kind, "what is not paid for is not used");

        _world.MoveItems(new MoveItems([new(sword, smith, _hero)]) { Payments = [new(_hero, default, _gold, 80)] });
        _world.Step();
        ItemAction sells = ItemActions.SendTo(_world.View, _hero, sword, smith);
        Assert.IsTrue(sells.IsPossible);
        _world.MoveItems(sells.Request);
        _world.Step();
        Assert.AreEqual((ItemActionNames.Sell, 80d), (sells.Name, _world.View.Get(_hero, _gold)));
    }

    [TestMethod]
    public void WithAFullPackOneItemIsBoughtOrTakenAndWaits()
    {
        EntityId smith = Create("smith");
        EntityId[] rings = [.. Enumerable.Range(0, 8).Select(_ => Give("ring", _hero))];
        EntityId[] helmets = [.. Enumerable.Range(0, 3).Select(_ => Give("helmet", smith))];
        EntityId arrows = Give("arrow", _chest, 5);

        Assert.AreEqual(ItemRefusals.NoRoom, Buy(helmets[0], mayWait: false).Why?.Kind);
        Do(Buy(helmets[0]), ItemLook.Free);
        Assert.AreEqual((_hero, true, 60d), (HolderOf(helmets[0]), ItemActions.IsWaiting(_world.View, helmets[0]), _world.View.Get(_hero, _gold)));
        Assert.AreEqual(ItemRefusals.NoRoom, Buy(helmets[1]).Why?.Kind);
        for (int index = 0; index < 6; index++)
        {
            Give("ring", smith);
        }
        Assert.AreEqual(ItemRefusals.NoRoom, ItemActions.SendTo(_world.View, _hero, helmets[0], smith, mayWait: true).Why?.Kind, "nothing waits with a store");

        SaveAndLoad();
        Assert.IsTrue(ItemActions.IsWaiting(_world.View, helmets[0]));
        MakeRoom(rings[0]);
        Assert.AreEqual(new GridCell(0, 0), CellOf(helmets[0]));

        Do(ItemActions.SendTo(_world.View, _hero, arrows, _hero, count: 2, mayWait: true), ItemLook.Free);
        List<EntityId> held = [];
        _world.View.FindHeld(_hero, held);
        EntityId part = held.Single(item => ItemActions.IsWaiting(_world.View, item));
        Assert.AreEqual((2, 3), (_world.View.GetCount(part), _world.View.GetCount(arrows)));
        MakeRoom(rings[1]);

        Do(Buy(helmets[1]), ItemLook.Free);
        MakeRoom(rings[2]);
        Assert.AreEqual((ItemRefusals.NotEnough, 20d), (Buy(helmets[2]).Why?.Kind, _world.View.Get(_hero, _gold)));

        ItemAction Buy(EntityId item, bool mayWait = true) => ItemActions.SendTo(_world.View, _hero, item, _hero, mayWait: mayWait);

        void MakeRoom(EntityId ring) => Do(ItemActions.Drop(_world.View, _hero, ring, new NavigationPlace(default)), ItemLook.Free);

        void SaveAndLoad()
        {
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            using MemoryStream json = new();
            using (Utf8JsonWriter writer = new(json))
            {
                snapshot.Write(writer);
            }
            _world = World.Load(_schema, json.ToArray());
        }
    }

    [TestMethod]
    public void ATradeIsPaidAndNeitherSwapsNorGoesIntoAPile()
    {
        (EntityId mine, EntityId theirs) = (Give("arrow", _hero, 5), Give("arrow", _chest, 5));
        Payment price = new(_hero, default, _gold, 30);
        Assert.AreEqual(ItemActionRefusals.NoSwap, ItemActions.SendTo(_world.View, _hero, theirs, _hero, new(0, 0), price).Why?.Kind);

        Do(ItemActions.SendTo(_world.View, _hero, theirs, _hero, new(2, 0), price), ItemLook.Free);
        Assert.AreEqual((70, 5, 5), (_world.View.Get(_hero, _gold), _world.View.GetCount(mine), _world.View.GetCount(theirs)));
    }

    [TestMethod]
    public void WhatTakesNoCellsGoesAnywhere()
    {
        EntityId gem = Give("gem", _hero);
        Do(Put(gem, _chest, 0, 0), ItemLook.Free);
        Assert.AreEqual(_chest, HolderOf(gem));
    }

    // What the action says is what happens.
    private void Do(ItemAction action, ItemLook look)
    {
        Assert.AreEqual((null, look), (action.Why, action.Look));
        _world.MoveItems(action.Request);
        _world.Step();
        foreach (ItemMove move in action.Request.Moves.Where(static move => move is { Count: null, Joins: false } && move.Into == default))
        {
            Assert.AreEqual((move.To, move.Slots), (HolderOf(move.Item), _world.View.GetSlots(move.Item)));
        }
    }

    private ItemAction Put(EntityId item, EntityId to, int column, int row, int? count = null) =>
        ItemActions.SendTo(_world.View, _hero, item, to, new(column, row), count: count);

    private EntityId HolderOf(EntityId item) => _world.View.TryGetHolder(item, out EntityId holder) ? holder : default;

    private GridCell CellOf(EntityId item) => _world.View.TryGetCell(item, out GridCell cell) ? cell : new(-1, -1);

    private string SlotOf(EntityId item) => _equipment.NamesOf(_world.View.GetSlots(item)).Single();

    private EntityId Create(string what)
    {
        EntityId made = _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(default)));
        _world.Step();
        return made;
    }

    private EntityId Give(string what, EntityId holder, int count = 1)
    {
        EntityId item = _world.Create(_entities.Make(new DefinitionId(what)) with { Item = new NewItem(holder) { Count = count } });
        _world.Step();
        return item;
    }
}
