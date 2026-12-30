// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Navigation;
using Ore.Presentation.Items;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Items;
using Ore.Simulation.Loot;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Presentation.Tests.Items;

public sealed partial class ItemUseTests
{
    [TestMethod]
    public void WhatMakesRoomIsOnThePointerAndTheSameClickDoesNotLayItDown()
    {
        (EntityId sword, EntityId stone) = (Give("sword"), Give("stone"));
        CursorItem cursor = MakeCursor();
        ItemPlace onStone = ItemPlace.InGrid(_hero, CellOf(stone));
        ItemPlace corner = ItemPlace.InGrid(_hero, new(3, 0));

        cursor.Press(_world.View, onStone);
        Assert.IsNull(cursor.Take(_world.View, _hero, sword));
        Assert.IsNull(cursor.Release(_world.View, corner, isDrag: false));
        Assert.AreEqual((sword, new GridCell(0, 0)), (cursor.Item, CellOf(sword)));

        Assert.AreEqual(ItemActionRefusals.Outside, cursor.Press(_world.View, ItemPlace.InGrid(_hero, new(0, 1)))?.Refusal?.Kind);
        Assert.AreEqual(sword, cursor.Item);

        Assert.AreEqual(ItemLook.Swap, cursor.Ask(_world.View, onStone)?.Look);
        Assert.IsNull(cursor.Press(_world.View, onStone)!.Value.Refusal);
        Assert.IsNull(cursor.Release(_world.View, onStone, isDrag: false));
        Assert.AreEqual((stone, new GridCell(1, 0), new GridCell(0, 0)), (cursor.Item, CellOf(sword), CellOf(stone)));

        Assert.IsNull(cursor.Press(_world.View, corner with { Takes = ItemPlaceTakes.OnRelease }));
        Assert.IsNull(cursor.Release(_world.View, corner, isDrag: false)!.Value.Refusal);
        Assert.AreEqual((true, new GridCell(3, 0)), (cursor.IsEmpty, CellOf(stone)));
    }

    [TestMethod]
    [DataRow("let go")]
    [DataRow("take another")]
    [DataRow("die")]
    [DataRow("load")]
    public void WhatFindsNoRoomWaitsOnThePointerAndIsLaidOnTheGroundAtTheEnd(string end)
    {
        EntityId sword = Give("sword");
        EntityId[] stones = [.. Enumerable.Range(0, 6).Select(_ => Give("stone"))];
        EntityId other = Create();
        EntityId gift = Give("stone", other);
        CursorItem cursor = MakeCursor();
        cursor.Take(_world.View, _hero, stones[0]);
        ItemPlace onSword = ItemPlace.InGrid(_hero, CellOf(sword));

        Assert.AreEqual(ItemLook.Swap, cursor.Ask(_world.View, onSword)?.Look);
        Assert.IsNull(cursor.LayDown(_world.View, onSword)!.Value.Refusal);
        cursor.Refresh(_world.View);
        Assert.AreEqual((sword, _hero, new GridCell(-1, -1)), (cursor.Item, HolderOf(sword), CellOf(sword)));
        Assert.IsTrue(_entities.Holds(_world.View, _hero, new("sword")));
        Assert.AreEqual(ItemRefusals.NoRoom, _world.Check(new MoveItems([new ItemMove(gift, other, _hero)]))?.Kind);

        switch (end)
        {
            case "let go":
                cursor.LetGo(_world.View);
                break;
            case "take another":
                Assert.IsNull(cursor.Take(_world.View, _hero, stones[1]));
                break;
            case "die":
                _world.Request(_life.Kill, new Kill(_hero));
                _world.Step();
                cursor.Refresh(_world.View);
                break;
            default:
                cursor = MakeCursor();
                cursor.Settle(_world.View, _hero, _hero);
                break;
        }
        Assert.AreEqual((end == "take another" ? stones[1] : default, default), (cursor.Item, HolderOf(sword)));
        Assert.IsTrue(_world.View.TryGetGround(sword, out NavigationPlace ground));
        Assert.AreEqual(0.45f, Vector3.Distance(_world.View.GetPlace(_hero).Position, ground.Position), 0.05f);
    }

    [TestMethod]
    public void WhatIsLaidDownDoesNotLieOnWhatLiesThere()
    {
        Assert.IsTrue(LootScatter.TryFindFreeBeside(_world.View, _hero, out NavigationPlace first));
        _world.Create(_entities.Make(new DefinitionId("stone"), first));
        _world.Step();

        Assert.IsTrue(LootScatter.TryFindFreeBeside(_world.View, _hero, out NavigationPlace next));
        Assert.IsGreaterThan(0.39f, Vector3.Distance(first.Position, next.Position));
    }

    [TestMethod]
    public void WhatFindsNoRoomInAChestIsLaidBesideTheChest()
    {
        EntityId chest = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new Vector3(1, 1, 1)), new Vector3(5, 0.5f, 0)) });
        _world.Step();
        EntityId sword = Give("sword", chest);
        EntityId[] stones = [.. Enumerable.Range(0, 6).Select(_ => Give("stone", chest))];
        CursorItem cursor = MakeCursor();
        cursor.Take(_world.View, _hero, stones[0]);
        Assert.IsNull(cursor.LayDown(_world.View, ItemPlace.InGrid(chest, CellOf(sword)))!.Value.Refusal);

        cursor.LetGo(_world.View);
        Assert.IsTrue(_world.View.TryGetGround(sword, out NavigationPlace ground));
        Assert.AreEqual(0.55f, Vector3.Distance(new Vector3(5, 0, 0), ground.Position), 0.05f);
    }

    [TestMethod]
    public void WhatComesOffWaitsWithItsWearerAndGetsTheFirstPlaceThatIsFree()
    {
        EntityId other = Create();
        (EntityId worn, EntityId better) = (Give("potion"), Give("potion", other));
        Assert.IsNull(_actions.Equip(_world.View, _hero, _hero, worn).Do(_world));
        _world.Step();
        EntityId[] stones = [.. Enumerable.Range(0, 8).Select(_ => Give("stone"))];
        CursorItem cursor = MakeCursor();
        cursor.Take(_world.View, _hero, better);

        Assert.IsNull(cursor.LayDown(_world.View, ItemPlace.On(_hero))!.Value.Refusal);
        Assert.AreEqual((worn, _hero, "belt", ""), (cursor.Item, HolderOf(worn), SlotsOf(better), SlotsOf(worn)));
        GridCell freed = CellOf(stones[3]);
        _world.MoveItems(new MoveItems([new ItemMove(stones[3], _hero, other)]));
        _world.Step();
        cursor.LetGo(_world.View);
        Assert.AreEqual((_hero, freed), (HolderOf(worn), CellOf(worn)));
    }

    [TestMethod]
    [DataRow(5, 3, 13)]
    [DataRow(null, null, 13)]
    public void WhatAPileHasNoRoomForStaysOnThePointer(int? taken, int? left, int stayed)
    {
        EntityId other = Create();
        (EntityId mine, EntityId theirs) = (Give("arrow", count: 15), Give("arrow", other, 18));
        CursorItem cursor = MakeCursor();
        cursor.Take(_world.View, _hero, mine, taken);

        Assert.IsNull(cursor.LayDown(_world.View, ItemPlace.InGrid(other, CellOf(theirs)))!.Value.Refusal);
        Assert.AreEqual((mine, left), (cursor.Item, cursor.Count));
        Assert.AreEqual((stayed, 20), (_world.View.GetCount(mine), _world.View.GetCount(theirs)));

        cursor.LayDown(_world.View, ItemPlace.InGrid(other, new(3, 1)));
        Assert.IsTrue(cursor.IsEmpty);
    }

    [TestMethod]
    [DataRow(null, null, 15)]
    [DataRow(8, 3, 15)]
    [DataRow(4, null, 16)]
    public void WhatAPurseHasNoRoomForStaysOnThePointer(int? taken, int? left, int stayed)
    {
        EntityId chest = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new Vector3(1, 1, 1)), new Vector3(5, 0.5f, 0)) });
        _world.Step();
        EntityId coins = Give("coin", chest, 20);
        CursorItem cursor = MakeCursor();
        cursor.Take(_world.View, _hero, coins, taken);

        Assert.IsNull(cursor.LayDown(_world.View, ItemPlace.InGrid(_hero, new(0, 0)))!.Value.Refusal);
        Assert.AreEqual((taken == 4 ? default : coins, left), (cursor.Item, cursor.Count));
        Assert.AreEqual((chest, stayed), (HolderOf(coins), _world.View.GetCount(coins)));
    }

    [TestMethod]
    public void OutOfOnesOwnBagOnlyWhatAPurseHasNoRoomForStaysOnThePointer()
    {
        EntityId chest = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new Vector3(1, 1, 1)), new Vector3(5, 0.5f, 0)) });
        _world.Step();
        EntityId bag = Give("book", chest);
        (EntityId coins, EntityId arrows) = (Give("coin", bag, 15), Give("arrow", bag, 15));
        Give("arrow", count: 18);
        _world.ChangeAmount(new ChangeAmount(_hero, _amounts[new("gold")], 5));
        _world.Step();
        _world.MoveItems(new MoveItems([new ItemMove(bag, chest, _hero)]));
        _world.Step();
        _world.ChangeAmount(new ChangeAmount(_hero, _amounts[new("gold")], -3));
        _world.Step();
        CursorItem cursor = MakeCursor();

        cursor.Take(_world.View, _hero, coins);
        Assert.IsNull(cursor.LayDown(_world.View, ItemPlace.With(_hero))!.Value.Refusal);
        Assert.AreEqual((coins, bag, 12), (cursor.Item, HolderOf(coins), _world.View.GetCount(coins)));

        cursor.Take(_world.View, _hero, arrows);
        Assert.IsNull(cursor.LayDown(_world.View, ItemPlace.With(_hero))!.Value.Refusal);
        Assert.AreEqual((true, _hero, 13), (cursor.IsEmpty, HolderOf(arrows), _world.View.GetCount(arrows)));
    }

    [TestMethod]
    public void ItIsLetGoOnceItCannotBeLaidDownAnyMore()
    {
        EntityId other = Create();
        EntityId stone = Give("stone");
        CursorItem cursor = MakeCursor();
        bool IsLetGo(Action happens, EntityId? by = null)
        {
            Assert.IsNull(cursor.Take(_world.View, by ?? _hero, stone));
            happens();
            _world.Step();
            cursor.Refresh(_world.View);
            return cursor.IsEmpty;
        }

        Assert.IsFalse(IsLetGo(() => _world.MoveItems(new MoveItems([new ItemMove(stone, _hero, _hero) { Cell = new(2, 1) }]))));
        Assert.IsTrue(IsLetGo(() => _world.MoveItems(new MoveItems([new ItemMove(stone, _hero, other)]))));
        Assert.IsTrue(IsLetGo(() => _world.Request(_life.Kill, new Kill(other))));
        Assert.IsFalse(IsLetGo(static () => { }), "whoever lies dead can be searched");
        Assert.IsTrue(IsLetGo(() => _world.Leave(_hero)));
        _world.Return(_hero);
        _world.Step();
        _world.MoveItems(new MoveItems([new ItemMove(stone, other, default) { Place = _world.View.GetPlace(_hero) }]));
        _world.Step();
        Assert.IsTrue(IsLetGo(() => _world.Leave(stone)), "its region was left");
        Assert.AreEqual(Refusal.Gone.Kind, cursor.Take(_world.View, _hero, stone)?.Kind);
        _world.Return(stone);
        _world.Step();
        Assert.IsTrue(IsLetGo(() => _world.Remove(stone)));
    }

    [TestMethod]
    public void OfAPileOnlyWhatIsOnThePointerIsPutOn()
    {
        EntityId darts = Give("dart", count: 15);
        CursorItem cursor = MakeCursor();
        cursor.Take(_world.View, _hero, darts, 5);

        Assert.IsNull(cursor.LayDown(_world.View, ItemPlace.On(_hero))!.Value.Refusal);
        List<EntityId> worn = [];
        _world.View.FindWorn(_hero, worn);
        Assert.AreEqual((10, 5), (_world.View.GetCount(darts), _world.View.GetCount(Assert.ContainsSingle(worn))));
    }

    [TestMethod]
    public void ItIsBroughtToAPersonAndStaysWithItsCarrierUntilThen()
    {
        EntityId other = Create();
        EntityId stone = Give("stone");
        CursorItem cursor = MakeCursor();
        cursor.Take(_world.View, _hero, stone);
        Assert.AreEqual(Refusal.Gone.Kind, cursor.LayDown(_world.View, ItemPlace.WalkTo(new EntityId(), 3))?.Refusal?.Kind);
        Assert.AreEqual(stone, cursor.Item);

        Assert.IsNull(cursor.LayDown(_world.View, ItemPlace.WalkTo(other, 3))!.Value.Refusal);
        Assert.AreEqual((true, _hero), (cursor.IsEmpty, HolderOf(stone)));
        Step();
        Assert.AreEqual(other, HolderOf(stone));
    }

    private CursorItem MakeCursor()
    {
        PlayerOrders orders = new();
        orders.Begin(_world);
        return new(_actions, orders);
    }
}
