// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Characters.Equipment;
using Ore.Characters.Inventories;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Items;

[TestClass]
public sealed partial class ItemRoomTests
{
    private static readonly SlotSet Back = SlotSet.Of(0);

    private sealed record Kind(GridSize Size, double Weight = 0)
    {
        // The grid inside it, for a chest or a bag.
        public GridSize? Grid { get; init; }

        // The rows that it adds to the grid of its wearer.
        public int AddsRows { get; init; }

        public int? RowsPerPage { get; init; }

        public int Stack { get; init; } = 1;

        public string Name { get; init; } = "";
    }

    private sealed class Grid(Dictionary<EntityId, Kind> kinds) : GridRoom
    {
        private readonly Dictionary<EntityId, Kind> _kinds = kinds;

        public bool Packs { get; set; }

        protected override bool PacksAnew => Packs;

        protected override GridSize GetGridSize(EntityId holder, ReadOnlySpan<HeldItem> items, WorldView world)
        {
            GridSize size = _kinds[holder].Grid!.Value;
            foreach (HeldItem held in items)
            {
                if (held.Holder == holder && !held.Slots.IsEmpty)
                {
                    size = new(size.Width, size.Height + _kinds[held.Item].AddsRows);
                }
            }
            return size;
        }

        protected override int? GetRowsPerPage(EntityId holder, ReadOnlySpan<HeldItem> items, WorldView world) => _kinds[holder].RowsPerPage;

        protected override GridSize? GetItemSize(EntityId item, WorldView world) => _kinds[item].Size is { Width: > 0 } size ? size : null;
    }

    private readonly record struct MostWeight(EntityId Of);

    private sealed class WeightLimit : Value<MostWeight>
    {
        protected internal override void Describe(in MostWeight question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in MostWeight question, WorldView world) => 10;
    }

    // Refuses what is too heavy. Whoever gets nothing new is never refused.
    private sealed class HardLimit(Dictionary<EntityId, Kind> kinds, WeightLimit limit) : ItemRoom
    {
        private readonly Dictionary<EntityId, Kind> _kinds = kinds;
        private readonly WeightLimit _limit = limit;

        protected internal override Refusal? Find(in RoomChange change, ItemPlacing placing)
        {
            double weight = 0;
            bool getsMore = false;
            foreach (HeldItem held in change.After)
            {
                weight += _kinds[held.Item].Weight;
                getsMore |= change.IsNew(held.Item);
            }
            return getsMore && weight > change.World.Get(_limit, new MostWeight(change.Holder)) ? new Refusal("it is too heavy") : null;
        }
    }

    private sealed record Strong(double By) : RuleParameters;

    private sealed class StrongRule : Rule<Strong>, IContribute<MostWeight>
    {
        public void Contribute(RuleAnswer rule, in MostWeight question, Role role, Contributions contributions) =>
            contributions.Add(Parameters(rule).By);
    }

    private sealed record Encumbered : RuleParameters;

    private sealed class EncumberedRule : Rule<Encumbered>;

    private sealed record Burden : RuleParameters;

    private readonly record struct BurdenState(WeakId Encumbered);

    [JsonSerializable(typeof(BurdenState))]
    private sealed partial class RoomForms : JsonSerializerContext;

    // Nothing is refused, but whoever has too much is encumbered. Nobody tells that a limit has changed, so it looks at each step.
    private sealed class BurdenRule(Dictionary<EntityId, Kind> kinds, WeightLimit limit) : Rule<Burden, BurdenState>, IRunEachStep
    {
        private readonly Dictionary<EntityId, Kind> _kinds = kinds;
        private readonly WeightLimit _limit = limit;

        public StepPhase Phase => StepPhase.Decisions;

        public void Run(RuleContext rule)
        {
            bool isOver = Weigh(rule.World, rule.Owner) > rule.World.Get(_limit, new MostWeight(rule.Owner));
            bool wasOver = rule.World.TryResolve(State(rule).Encumbered, out EntityId encumbered);
            if (isOver && !wasOver)
            {
                SetState(rule, new(new WeakId(rule.Attach(rule.Owner, new Encumbered(), Lasts.WithRule))));
            }
            else if (!isOver && wasOver)
            {
                rule.End(encumbered);
                SetState(rule, default);
            }
        }

        private double Weigh(WorldView world, EntityId holder)
        {
            List<EntityId> held = [];
            world.FindHeld(holder, held);
            return held.Sum(item => _kinds[item].Weight + Weigh(world, item));
        }
    }

    private readonly Dictionary<EntityId, Kind> _kinds = [];
    private readonly HashSet<EntityId> _hasHardLimit = [];
    private readonly Grid _grid;
    private readonly RuleSchema _schema;
    private World _world;

    public ItemRoomTests()
    {
        _grid = new(_kinds);
        WeightLimit limit = new();
        HardLimit hard = new(_kinds, limit);
        RuleSchemaBuilder rules = new();
        rules.AddItems(new ItemOptions
        {
            RoomOf = (world, holder) => _hasHardLimit.Contains(holder) ? hard : _kinds[holder].Grid is null ? null : _grid,
        });
        rules.FindMostInPile = (_, item) => _kinds.TryGetValue(item, out Kind? kind) ? kind.Stack : 1;
        rules.GoesBy = (_, item, name) => _kinds[item].Name == name.Value;
        rules.AddRule("strong", 1, new StrongRule());
        rules.AddRule("encumbered", 1, new EncumberedRule());
        rules.AddRule("burden", 1, new BurdenRule(_kinds, limit), RoomForms.Default.BurdenState);
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
    }

    [TestMethod]
    public void AGridTakesWhatFitsInTheCellsThatWereAskedFor()
    {
        EntityId chest = CreateHolder(new(new(1, 1)) { Grid = new(3, 2) });
        EntityId barrel = CreateHolder(new(new(1, 1)) { Grid = new(1, 1) });
        EntityId sword = Create(new(new(1, 2)), new NewItem(chest));
        EntityId shield = Create(new(new(2, 2)), new NewItem(chest));
        EntityId gem = Create(new(new(1, 1)), new NewItem(At(0)));
        EntityId tooMuch = Create(new(new(1, 1)), new NewItem(chest));
        _world.Step();
        Assert.IsFalse(_world.Exists(tooMuch));
        AssertCell(sword, 0, 0);
        AssertCell(shield, 1, 0);
        AssertNoRoom(gem, new ItemMove(gem, default, chest));
        // Outside, and where something stays.
        AssertNoRoom(shield, new ItemMove(shield, chest, chest) { Cell = new(2, 0) });
        AssertNoRoom(sword, new ItemMove(sword, chest, chest) { Cell = new(1, 0) });

        Move(new(shield, chest, chest) { Cell = new(0, 0) }, new(sword, chest, chest) { Cell = new(2, 0) });
        AssertCell(shield, 0, 0);
        AssertCell(sword, 2, 0);
        Move(new ItemMove(gem, default, barrel));

        _world = World.Load(_schema, Save());
        AssertCell(sword, 2, 0);
        Move(new(gem, barrel, chest), new(sword, chest, default) { Place = At(1) });
        AssertCell(gem, 2, 0);
        Assert.IsFalse(_world.View.TryGetCell(sword, out _));
    }

    [TestMethod]
    public void WhatFitsOnlyColumnByColumnIsPackedSo()
    {
        _grid.Packs = true;
        EntityId chest = CreateHolder(new(new(1, 1)) { Grid = new(5, 5) });
        GridSize[] sizes = [new(3, 3), new(2, 2), new(1, 2), new(1, 4)];
        EntityId[] items = [.. sizes.Select(size => Create(new(size), new NewItem(At(0))))];
        _world.Step();

        Move([.. items.Select(item => new ItemMove(item, default, chest))]);

        AssertCell(items[0], 0, 0);
        AssertCell(items[1], 0, 3);
        AssertCell(items[2], 2, 3);
        AssertCell(items[3], 3, 0);
    }

    [TestMethod]
    public void WhatTakesNoCellsAlwaysHasRoom()
    {
        EntityId chest = CreateHolder(new(new(1, 1)) { Grid = new(1, 1) });
        EntityId gem = Create(new(new(1, 1)), new NewItem(chest));
        EntityId money = Create(new(default), new NewItem(At(0)));
        EntityId other = Create(new(new(1, 1)), new NewItem(At(0)));
        _world.Step();
        Move(new ItemMove(money, default, chest));
        Assert.IsFalse(_world.View.TryGetCell(money, out _));

        // What takes none any more gives its cell to others.
        _kinds[gem] = new(default);
        Move(new ItemMove(other, default, chest));
        Assert.IsFalse(_world.View.TryGetCell(gem, out _));
        AssertCell(other, 0, 0);
    }

    [TestMethod]
    public void AGridThatIsFullOnlyInPiecesIsPackedAnew()
    {
        EntityId chest = CreateHolder(new(new(1, 1)) { Grid = new(3, 2) });
        EntityId left = Create(new(new(1, 1)), new NewItem(chest));
        EntityId right = Create(new(new(1, 1)), new NewItem(chest));
        EntityId shield = Create(new(new(2, 2)), new NewItem(At(0)));
        EntityId gem = Create(new(new(1, 1)), new NewItem(At(0)));
        _world.Step();
        Move(new ItemMove(right, chest, chest) { Cell = new(1, 1) });
        ItemMove arrives = new(shield, default, chest);
        AssertNoRoom(shield, arrives);

        _grid.Packs = true;
        AssertNoRoom(shield, arrives with { Cell = new(1, 0) });
        Move(arrives);
        AssertCell(shield, 0, 0);
        AssertCell(left, 2, 0);
        AssertCell(right, 2, 1);

        AssertNoRoom(gem, new ItemMove(gem, default, chest));
        _world.MoveItems(new([new ItemMove(gem, default, chest)]));
        _world.Step();
        AssertCell(shield, 0, 0);
        AssertCell(left, 2, 0);
        AssertCell(right, 2, 1);
    }

    [TestMethod]
    public void ItemsKeepToThePagesOfAGridAndMoveWhenAPageGoes()
    {
        EntityId donkey = CreateHolder(new(new(1, 1)) { Grid = new(2, 2), RowsPerPage = 2 });
        EntityId bags = Create(new(new(1, 1)) { AddsRows = 2 }, new NewItem(donkey, Back));
        EntityId bar = Create(new(new(2, 1)), new NewItem(donkey));
        EntityId sword = Create(new(new(1, 2)), new NewItem(At(0)));
        _world.Step();
        Assert.AreEqual(new ItemGrid(2, 4, 2), _world.View.GetGrid(donkey));

        AssertNoRoom(sword, new ItemMove(sword, default, donkey) { Cell = new(0, 1) });
        Move(new ItemMove(sword, default, donkey));
        AssertCell(sword, 0, 2);

        ItemMove takeOff = new(bags, donkey, default) { Place = At(0) };
        AssertNoRoom(sword, takeOff);
        _grid.Packs = true;
        Move(new ItemMove(bar, donkey, donkey) { Cell = new(0, 1) });
        AssertNoRoom(sword, takeOff);
        Move(takeOff, new(bar, donkey, default) { Place = At(0) });
        AssertCell(sword, 0, 0);
    }

    [TestMethod]
    public void PartOfAPileTakesAPlaceOfItsOwnAndIsAwayWithItsHolder()
    {
        Kind coin = new(new(1, 1)) { Stack = 10 };
        EntityId chest = CreateHolder(new(new(1, 1)) { Grid = new(2, 1) });
        EntityId barrel = CreateHolder(new(new(1, 1)) { Grid = new(1, 1) });
        (EntityId coins, EntityId more) = (Create(coin, new NewItem(chest) { Count = 9 }), Create(coin, new NewItem(At(0)) { Count = 3 }));
        _world.Leave(barrel);
        _world.Step();

        EntityId part = Divide(new(coins, chest, chest) { Count = 4, Cell = new(1, 0) });
        AssertCell(coins, 0, 0);
        AssertCell(part, 1, 0);
        AssertNoRoom(more, new ItemMove(more, default, chest) { Count = 2 });
        byte[] before = Save();
        _world.MoveItems(new([new ItemMove(more, default, chest) { Count = 2 }]));
        _world.Step();
        // The part that was not made leaves nothing behind.
        Assert.AreEqual(EntitiesIn(before), EntitiesIn(Save()));

        _world.MoveItems(new([new ItemMove(more, default, chest) { Joins = true }]));
        _world.Step();
        Assert.AreEqual("8, 4", $"{_world.View.GetCount(coins)}, {_world.View.GetCount(part)}");
        Assert.IsTrue(_world.View.IsAway(Divide(new(coins, chest, barrel) { Count = 1 })));

        EntityId Divide(ItemMove move)
        {
            _world.MoveItems(new([move]));
            _world.Step();
            List<EntityId> held = [];
            _world.View.FindHeld(move.To, held);
            _kinds.Add(held[^1], coin);
            return held[^1];
        }

        static string EntitiesIn(byte[] save) => JsonDocument.Parse(save).RootElement.GetProperty("entities").GetRawText();
    }

    [TestMethod]
    public void ABackpackEnlargesTheGridOfItsWearerAsLongAsItIsWorn()
    {
        EntityId hero = CreateHolder(new(new(1, 1)) { Grid = new(2, 1) });
        EntityId pack = Create(new(new(1, 1)) { AddsRows = 2 }, new NewItem(At(0)));
        EntityId better = Create(new(new(1, 1)) { AddsRows = 3 }, new NewItem(At(0)));
        EntityId gem = Create(new(new(1, 1)), new NewItem(At(0)));
        EntityId bar = Create(new(new(2, 1)), new NewItem(At(0)));
        _world.Step();
        // The room counts that is there afterwards.
        Move(
            new(pack, default, hero) { Slots = Back },
            new(gem, default, hero) { Cell = new(0, 0) },
            new(bar, default, hero) { Cell = new(0, 2) });
        Move(new(pack, hero, default) { Place = At(0) }, new(better, default, hero) { Slots = Back });
        AssertCell(bar, 0, 2);
        Assert.AreEqual<(ItemGrid?, GridSize?)>((new ItemGrid(2, 4), new GridSize(2, 1)), (_world.View.GetGrid(hero), _world.View.GetSizeInGrid(bar, hero)));

        ItemMove takeOff = new(better, hero, default) { Place = At(0) };
        AssertNoRoom(bar, takeOff);
        // Once there is room, what lay in the lost cells gets others.
        Move(takeOff, new(gem, hero, default) { Place = At(0) });
        AssertCell(bar, 0, 0);
    }

    [TestMethod]
    public void WhatIsUsedUpChangesTheRoomOfItsHolderAsWhatMovesDoes()
    {
        EntityId hero = CreateHolder(new(new(1, 1)) { Grid = new(1, 1) });
        EntityId pack = Create(new(new(1, 1)) { AddsRows = 1, Name = "pack" }, new NewItem(hero, Back));
        (EntityId gem, EntityId other) = (Create(new(new(1, 1)) { Name = "gem" }, new NewItem(hero)), Create(new(new(1, 1)), new NewItem(hero)));
        EntityId waits = Create(new(new(1, 1)), new NewItem(At(0)));
        _world.Step();
        _world.MoveItems(new MoveItems([new ItemMove(waits, default, hero) { MayWait = true }]));
        _world.Step();
        Assert.IsFalse(_world.View.TryGetCell(waits, out _));

        Refusal? refusal = _world.Check(new MoveItems([]) { Takes = [new(new("pack"), 1, hero) { TakesWorn = true }] });
        Assert.AreEqual((ItemRefusals.NoRoom, other), (refusal?.Kind, refusal?.About));

        _world.MoveItems(new MoveItems([]) { Takes = [new(new("gem"), 1, hero)] });
        _world.Step();
        Assert.AreEqual((true, false), (_world.Exists(pack), _world.Exists(gem)));
        AssertCell(waits, 0, 0);
    }

    [TestMethod]
    public void WhoeverLosesRoomKeepsEverythingButGetsNothingMore()
    {
        EntityId hero = CreateHolder(new(new(1, 1)) { Grid = new(2, 1) });
        EntityId pack = Create(new(new(1, 1)) { AddsRows = 1 }, new NewItem(hero, Back));
        EntityId gem = Create(new(new(1, 1)), new NewItem(hero));
        EntityId bar = Create(new(new(2, 1)), new NewItem(hero));
        EntityId other = Create(new(new(1, 1)), new NewItem(At(0)));
        _world.Step();
        _world.Remove(pack);
        _world.Step();
        AssertNoRoom(other, new ItemMove(other, default, hero));
        _world.MoveItems(new MoveItems([new(gem, hero, hero) { Cell = new(1, 0) }]));
        _world.Step();
        AssertCell(gem, 1, 0);
        Move(new ItemMove(gem, hero, default) { Place = At(0) });
        AssertCell(bar, 0, 0);
    }

    [TestMethod]
    public void OneItemWaitsWithoutACellAndTheNextCanWaitInItsPlace()
    {
        EntityId hero = CreateHolder(new(new(1, 1)) { Grid = new(2, 1) });
        EntityId chest = CreateHolder(new(new(1, 1)) { Grid = new(2, 1) });
        (EntityId first, EntityId second) = (Create(new(new(1, 1)), new NewItem(hero)), Create(new(new(1, 1)), new NewItem(hero)));
        (EntityId gem, EntityId other) = (Create(new(new(1, 1)), new NewItem(chest)), Create(new(new(1, 1)), new NewItem(chest)));
        _world.Step();

        Swap(new(gem, chest, hero) { Cell = new(0, 0) }, new(first, hero, hero) { MayWait = true });
        AssertCell(gem, 0, 0);
        AssertWaits(first);
        AssertNoRoom(other, new(other, chest, hero) { Cell = new(1, 0) }, new(second, hero, hero) { MayWait = true });
        AssertNoRoom(other, new ItemMove(other, chest, hero));

        Swap(new(first, hero, hero) { Cell = new(1, 0) }, new(second, hero, hero) { MayWait = true });
        AssertCell(first, 1, 0);
        AssertWaits(second);

        _world = World.Load(_schema, Save());
        AssertWaits(second);
        Move(new ItemMove(gem, hero, default) { Place = At(0) });
        AssertCell(second, 0, 0);

        void Swap(params ItemMove[] moves)
        {
            Assert.IsNull(_world.Check(new MoveItems(moves)));
            _world.MoveItems(new MoveItems(moves));
            _world.Step();
        }

        void AssertWaits(EntityId item) =>
            Assert.AreEqual((true, hero, false), (_world.View.TryGetHolder(item, out EntityId holder), holder, _world.View.TryGetCell(item, out _)));
    }

    [TestMethod]
    public void OneItemFromElsewhereWaitsWithoutACellIfItMay()
    {
        EntityId hero = CreateHolder(new(new(1, 1)) { Grid = new(1, 1) });
        EntityId chest = CreateHolder(new(new(1, 1)) { Grid = new(2, 1) });
        EntityId gem = Create(new(new(1, 1)), new NewItem(hero));
        (EntityId first, EntityId second) = (Create(new(new(1, 1)), new NewItem(chest)), Create(new(new(1, 1)), new NewItem(chest)));
        EntityId found = Create(new(new(1, 1)), new NewItem(At(0)));
        _world.Step();
        ItemMove takes = new(first, chest, hero) { MayWait = true };

        AssertNoRoom(first, takes with { MayWait = false });
        AssertNoRoom(second, takes, new(second, chest, hero) { MayWait = true });
        Assert.IsTrue(_world.Check(new MoveItems([takes with { To = default, Place = At(0) }]))?.IsMistake);
        _world.MoveItems(new MoveItems([takes]));
        _world.Step();
        Assert.AreEqual((true, hero, false), (_world.View.TryGetHolder(first, out EntityId holder), holder, _world.View.TryGetCell(first, out _)));

        AssertNoRoom(second, new ItemMove(second, chest, hero) { MayWait = true });
        AssertNoRoom(found, new ItemMove(found, default, hero) { MayWait = true });
        Move(new ItemMove(gem, hero, default) { Place = At(0) });
        AssertCell(first, 0, 0);
    }

    [TestMethod]
    public void WhoeverGetsANewItemHearsOfIt()
    {
        EntityId chest = CreateHolder(new(new(1, 1)) { Grid = new(1, 1) });
        _world.Step();
        List<EntityId> told = [];
        _world.Events.Listen<ItemsChanged>(happened => told.Add(happened.Event.Holder));

        Create(new(new(1, 1)), new NewItem(chest));
        // It has no room, so nothing changes.
        Create(new(new(1, 1)), new NewItem(chest));
        _world.Step();
        _world.Events.Deliver();

        CollectionAssert.AreEqual(new[] { chest }, told);
    }

    [TestMethod]
    public void WhoeverCarriesTheBagHearsThatTheirItemsHaveOtherCells()
    {
        EntityId hero = CreateHolder(new(new(1, 1)) { Grid = new(1, 1) });
        EntityId pack = Create(new(new(1, 1)) { Grid = new(1, 1) }, new NewItem(hero, Back));
        EntityId gem = Create(new(new(1, 1)), new NewItem(hero));
        EntityId other = Create(new(new(1, 1)), new NewItem(At(0)));
        List<EntityId> told = [];
        _world.Events.Listen<ItemsChanged>(happened => told.Add(happened.Event.Holder));
        _world.Step();
        // It takes no cell any more, which the next change finds.
        _kinds[gem] = new(default);

        Move(new ItemMove(other, default, pack));
        _world.Events.Deliver();

        Assert.IsFalse(_world.View.TryGetCell(gem, out _));
        Assert.AreSequenceEqual([pack, hero], told);
    }

    [TestMethod]
    public void ABackpackWithItsOwnGridKeepsWhatIsInIt()
    {
        EntityId hero = CreateHolder(new(new(1, 1)) { Grid = new(1, 1) });
        EntityId pack = Create(new(new(1, 1)) { Grid = new(2, 1) }, new NewItem(hero, Back));
        EntityId[] gems = [.. Enumerable.Range(0, 4).Select(_ => Create(new(new(1, 1)), new NewItem(At(0))))];
        _world.Step();
        foreach (EntityId expected in new[] { hero, pack, pack })
        {
            EntityId gem = gems.First(one => !_world.View.TryGetHolder(one, out _));
            Assert.IsTrue(_world.View.TryFindRoom(gem, [hero, pack], out EntityId holder));
            Assert.AreEqual(expected, holder);
            Move(new ItemMove(gem, default, holder));
        }
        Assert.IsFalse(_world.View.TryFindRoom(gems[3], [hero, pack], out _));
        Move(new ItemMove(pack, hero, default) { Place = At(0) });
        Assert.IsTrue(_world.View.TryGetHolder(gems[2], out EntityId still));
        Assert.AreEqual(pack, still);
    }

    [TestMethod]
    public void WhatIsPutIntoABagWeighsOnWhoeverCarriesTheBag()
    {
        EntityId hero = CreateHolder(new(new(1, 1)));
        _hasHardLimit.Add(hero);
        EntityId bag = Create(new(new(1, 1), Weight: 1), new NewItem(hero));
        EntityId iron = Create(new(new(1, 1), Weight: 8), new NewItem(At(0)));
        EntityId stone = Create(new(new(1, 1), Weight: 2), new NewItem(At(0)));
        EntityId potion = _world.Attach(hero, new Strong(5));
        _world.Step();
        Move(new ItemMove(iron, default, bag));
        _world.End(potion);
        _world.Step();
        Assert.AreEqual(ItemRefusals.NoRoom, _world.Check(new MoveItems([new(stone, default, bag)]))?.Kind);
        Move(new(iron, bag, default) { Place = At(0) }, new(stone, default, bag));
    }

    [TestMethod]
    public void WhoeverCarriesTooMuchIsEncumberedUntilTheLoadOrTheLimitChanges()
    {
        EntityId hero = CreateHolder(new(new(1, 1)), new Burden());
        EntityId bag = Create(new(new(1, 1), Weight: 1), new NewItem(hero));
        EntityId iron = Create(new(new(1, 1), Weight: 12), new NewItem(At(0)));
        _world.Step();
        Move(new ItemMove(iron, default, bag));
        AssertEncumbered(true);
        EntityId potion = _world.Attach(hero, new Strong(5));
        _world.Step();
        AssertEncumbered(false);
        _world.End(potion);
        _world.Step();
        AssertEncumbered(true);
        Move(new ItemMove(iron, bag, default) { Place = At(0) });
        AssertEncumbered(false);

        void AssertEncumbered(bool expected)
        {
            _world.Step();
            List<EntityId> rules = [];
            _world.View.FindRules(hero, rules);
            Assert.AreEqual(expected, rules.Exists(rule => _world.View.GetParameters(rule) is Encumbered));
        }
    }

    private static NavigationPlace At(float x) => new(new Vector3(x, 0, 0));

    private EntityId CreateHolder(Kind kind, params RuleParameters[] rules)
    {
        EntityId holder = _world.Create(new NewEntity { Rules = rules });
        _kinds.Add(holder, kind);
        return holder;
    }

    private EntityId Create(Kind kind, NewItem where)
    {
        EntityId item = _world.Create(new NewEntity { Item = where });
        _kinds.Add(item, kind);
        return item;
    }

    private void Move(params ItemMove[] moves)
    {
        Assert.IsNull(_world.Check(new MoveItems(moves)));
        _world.MoveItems(new MoveItems(moves));
        _world.Step();
        foreach (ItemMove move in moves)
        {
            Assert.AreEqual(move.To, _world.View.TryGetHolder(move.Item, out EntityId holder) ? holder : default);
        }
        CheckCells();
    }

    // Everything that is carried in a grid has cells of its own.
    private void CheckCells()
    {
        foreach (EntityId holder in _kinds.Keys.Where(one => _kinds[one].Grid is not null))
        {
            List<EntityId> held = [];
            _world.View.FindHeld(holder, held);
            List<GridArea> taken = [];
            foreach (EntityId item in held.Where(item => _world.View.GetSlots(item).IsEmpty))
            {
                Assert.AreEqual(_kinds[item].Size != default, _world.View.TryGetCell(item, out GridCell cell));
                if (_kinds[item].Size == default)
                {
                    continue;
                }
                GridArea area = new(cell.Column, cell.Row, _kinds[item].Size);
                Assert.IsFalse(taken.Exists(area.Overlaps));
                taken.Add(area);
            }
        }
    }

    private void AssertNoRoom(EntityId about, params ItemMove[] moves)
    {
        Refusal? refusal = _world.Check(new MoveItems(moves));
        Assert.AreEqual(ItemRefusals.NoRoom, refusal?.Kind);
        Assert.AreEqual(about, refusal?.About);
    }

    private void AssertCell(EntityId item, int column, int row)
    {
        Assert.IsTrue(_world.View.TryGetCell(item, out GridCell cell));
        Assert.AreEqual(new GridCell(column, row), cell);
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
}
