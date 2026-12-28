// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;
using System.Text.Json;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Items;

[TestClass]
public sealed class ItemTests
{
    private static readonly SlotSet MainHand = SlotSet.Of(0);
    private static readonly SlotSet OffHand = SlotSet.Of(1);
    private static readonly SlotSet BothHands = SlotSet.Of(0, 1);

    private sealed record Ears : RuleParameters;

    private sealed class EarsRule(List<string> told, List<EntityId> known)
        : Rule<Ears>, IReactTo<ItemMoved>, IReactTo<ItemsChanged>, IReactInRole<ItemMoved, AsSource>
    {
        private readonly List<string> _told = told;
        private readonly List<EntityId> _known = known;

        protected internal override SleepReasons GetStaysAwakeWhile(Ears parameters) => SleepReasons.NotInUse;

        public void React(RuleContext rule, in ItemMoved happened) =>
            _told.Add($"{_known.IndexOf(rule.Owner)} went from {_known.IndexOf(happened.From)} to {_known.IndexOf(happened.To)}");

        public void React(RuleContext rule, in ItemsChanged happened) => _told.Add($"{_known.IndexOf(rule.Owner)} has other items");

        public void ReactInRole(RuleContext rule, in ItemMoved happened, AsSource role) => _told.Add($"{_known.IndexOf(rule.Owner)} did it");
    }

    private readonly record struct MostGold(EntityId Of);

    private sealed class HundredGold : Value<MostGold>
    {
        protected internal override void Describe(in MostGold question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in MostGold question, WorldView world) => 100;
    }

    private readonly List<string> _told = [];
    private readonly List<EntityId> _known = [];
    private readonly HashSet<EntityId> _cannotWear = [];
    private readonly Amount _gold;
    private readonly RuleSchema _schema;
    private World _world;

    public ItemTests()
    {
        RuleSchemaBuilder rules = new();
        _gold = rules.AddAmount("test:gold", new HundredGold(), who => new MostGold(who));
        rules.AddItems(new ItemOptions
        {
            CanWear = (world, wearer, item, slots) => _cannotWear.Contains(wearer) ? new Refusal("too weak") : null,
        });
        rules.AddRule("ears", 1, new EarsRule(_told, _known));
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
    }

    [TestMethod]
    public void AnItemIsPickedUpAndDroppedAndEverybodyConcernedHears()
    {
        EntityId hero = CreateHolder(new Ears());
        EntityId bag = Create(new NewItem(hero));
        EntityId sword = Create(new NewItem(At(3)), new Ears());
        _world.Step();
        Assert.AreSequenceEqual([sword], FindNear(0, 4));
        long before = _world.View.GetRevision(hero);

        Move(hero, new ItemMove(sword, default, bag));
        // The hero did it, and the bag got it.
        AssertTold("2 went from -1 to 1", "0 did it");
        Assert.IsGreaterThan(before, _world.View.GetRevision(hero));
        Assert.IsEmpty(FindNear(0, 4));

        Move(hero, new ItemMove(sword, bag, hero), new ItemMove(bag, hero, default) { Place = At(1) });
        AssertTold("2 went from 1 to 0", "0 did it", "0 did it", "0 has other items");
        Assert.AreSequenceEqual([bag], FindNear(0, 4));
    }

    [TestMethod]
    public void AStepListsWhatHasComeToTheGroundAndLeftIt()
    {
        EntityId hero = CreateHolder();
        EntityId ring = Create(new NewItem(hero));
        EntityId sword = Create(new NewItem(At(3)));
        AssertGround("2 Created at 3");
        AssertGround("");
        Ask(new ItemMove(sword, default, default) { Place = At(4) });
        Ask(new ItemMove(ring, hero, default) { Place = At(1) });
        AssertGround("2 Moved at 4, 1 LaidDown at 1 0");

        _world.Leave(sword);
        AssertGround("");
        _world.Return(sword);
        AssertGround("");
        Ask(new ItemMove(sword, default, hero));
        _world.Remove(ring);
        AssertGround("2 Taken 0, 1 Removed");
        // From one end of the step to the other it has not been there.
        Ask(new ItemMove(sword, hero, default) { Place = At(2) });
        Ask(new ItemMove(sword, default, hero));
        AssertGround("");

        Ask(new ItemMove(sword, hero, default) { Place = At(2) });
        _world.Step();
        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()));
        Assert.IsEmpty(_world.GroundChanges);
        _world.Remove(hero);
        _world.Remove(sword);
        AssertGround("2 Removed");

        void Ask(ItemMove move) => _world.MoveItems(new MoveItems([move]));

        void AssertGround(string expected)
        {
            _world.Step();
            Assert.AreEqual(expected, string.Join(", ", _world.GroundChanges.Select(change =>
                $"{_known.IndexOf(change.Item)} {change.Kind}{(change.Place is { } place ? $" at {place.Position.X}" : "")}{(change.Who != default ? $" {_known.IndexOf(change.Who)}" : "")}")));
        }
    }

    [TestMethod]
    public void AnItemKeepsHowItIsTurnedAsLongAsItLiesThere()
    {
        EntityId hero = CreateHolder();
        EntityId sword = Create(new NewItem(At(3)) { Facing = 1 });
        _world.Step();
        Assert.AreEqual(1, _world.GroundChanges.Single().Facing);

        Move(default, new ItemMove(sword, default, default) { Place = At(3), Facing = 2 });
        Assert.AreEqual((GroundChangeKind.Moved, 2), (_world.GroundChanges.Single().Kind, _world.GroundChanges.Single().Facing));
        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()));
        Assert.AreEqual(2, _world.View.GetFacing(sword));

        Move(default, new ItemMove(sword, default, hero));
        Move(default, new ItemMove(sword, hero, default) { Place = At(3) });
        Assert.AreEqual(0, _world.View.GetFacing(sword));
    }

    [TestMethod]
    public void WhatIsInTheWayComesOffWithThePlanAndIsRefusedWithoutIt()
    {
        EntityId hero = CreateHolder();
        EntityId sword = Create(new NewItem(hero, MainHand));
        EntityId shield = Create(new NewItem(hero, OffHand));
        EntityId axe = Create(new NewItem(At(1)));
        _world.Step();
        ItemMove axeAlone = new(axe, default, hero) { Slots = BothHands };
        Refusal? refusal = _world.Check(new MoveItems([axeAlone]));
        Assert.AreEqual(ItemRefusals.SlotTaken, refusal?.Kind);
        Assert.AreEqual(sword, refusal?.About);

        List<ItemMove> moves = [];
        _world.View.PlanWear(hero, [new(axe, BothHands)], moves);
        Assert.AreSequenceEqual([axeAlone, new(sword, hero, hero), new(shield, hero, hero)], moves);
        Move(hero, [.. moves]);
        Assert.AreSequenceEqual([axe], FindWorn(hero));
        Assert.AreSequenceEqual([sword, shield, axe], FindHeld(hero));

        // Both hands change what they hold at once.
        _world.View.PlanWear(hero, [new(sword, OffHand), new(shield, MainHand)], moves);
        Move(hero, [.. moves]);
        Assert.AreEqual(OffHand, _world.View.GetSlots(sword));
        Assert.IsTrue(_world.View.GetSlots(axe).IsEmpty);
        _world.View.PlanWear(hero, [new(sword, OffHand)], moves);
        Assert.IsEmpty(moves);
    }

    [TestMethod]
    public void OfTwoWhoGrabTheSameItemTheSecondGetsNothing()
    {
        EntityId first = CreateHolder();
        EntityId second = CreateHolder();
        EntityId sword = Create(new NewItem(At(1)));
        EntityId shield = Create(new NewItem(At(1)));
        _world.Step();
        _world.MoveItems(new([new ItemMove(sword, default, first)]));
        MoveItems late = new([new ItemMove(shield, default, second), new ItemMove(sword, default, second)]);
        _world.MoveItems(late);
        _world.Step();
        CheckAll();
        Assert.AreSequenceEqual([sword], FindHeld(first));
        Assert.IsEmpty(FindHeld(second));
        Assert.AreEqual(ItemRefusals.Elsewhere, _world.Check(late)?.Kind);
    }

    [TestMethod]
    public void ABagIsNeverInsideItselfAndTwoCanChangePlaces()
    {
        EntityId hero = CreateHolder();
        EntityId outer = Create(new NewItem(hero));
        EntityId inner = Create(new NewItem(outer));
        _world.Step();
        Assert.IsNotNull(_world.Check(new MoveItems([new ItemMove(outer, hero, inner)])));
        Assert.IsNotNull(_world.Check(new MoveItems([new ItemMove(outer, hero, inner), new ItemMove(inner, outer, outer)])));
        Move(hero, new ItemMove(outer, hero, inner), new ItemMove(inner, outer, hero));
        Assert.AreSequenceEqual([outer], FindHeld(inner));
    }

    [TestMethod]
    public void ATradeHappensAsAWholeOrNotAtAll()
    {
        EntityId hero = CreateHolder(gold: 50);
        EntityId trader = CreateHolder(gold: 70);
        EntityId sword = Create(new NewItem(trader));
        _world.Step();
        MoveItems trade = new([new ItemMove(sword, trader, hero)]) { By = hero, Cause = new("test:trade") };
        Assert.AreEqual(ItemRefusals.NotEnough, _world.Check(trade with { Payments = [new(hero, trader, _gold, 51)] })?.Kind);
        Assert.AreEqual(ItemRefusals.NoRoom, _world.Check(trade with { Payments = [new(hero, trader, _gold, 31)] })?.Kind);
        _world.MoveItems(trade with { Payments = [new(hero, trader, _gold, 51)] });
        _world.Step();
        Assert.AreSequenceEqual([sword], FindHeld(trader));
        Assert.AreEqual(50, _world.View.Get(hero, _gold));

        _world.MoveItems(trade with { Payments = [new(hero, trader, _gold, 30)] });
        _world.Step();
        Assert.AreSequenceEqual([sword], FindHeld(hero));
        Assert.AreEqual(20, _world.View.Get(hero, _gold));
        Assert.AreEqual(100, _world.View.Get(trader, _gold));
    }

    [TestMethod]
    public void ARequirementCountsOnlyWhenAnItemIsPutOn()
    {
        EntityId hero = CreateHolder();
        EntityId sword = Create(new NewItem(hero, MainHand));
        _world.Step();
        _cannotWear.Add(hero);
        Move(hero, new ItemMove(sword, hero, hero) { Slots = OffHand });
        Move(hero, new ItemMove(sword, hero, hero));
        Refusal? refusal = _world.Check(new MoveItems([new ItemMove(sword, hero, hero) { Slots = MainHand }]));
        Assert.AreEqual(ItemRefusals.Requirement, refusal?.Kind);
        Assert.AreEqual(sword, refusal?.About);
    }

    [TestMethod]
    public void ItemsAreSavedLeaveAndGoWithTheirHolder()
    {
        EntityId hero = CreateHolder();
        EntityId bag = Create(new NewItem(hero, OffHand));
        EntityId gem = Create(new NewItem(bag));
        EntityId sword = Create(new NewItem(At(2)));
        // Its slot is taken, so it never exists.
        EntityId shield = Create(new NewItem(hero, OffHand));
        _world.Step();
        Assert.IsFalse(_world.Exists(shield));

        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()));
        Assert.AreSequenceEqual([bag], FindWorn(hero));
        Assert.AreSequenceEqual([sword], FindNear(0, 4));

        _world.Leave(hero);
        _world.Step();
        Assert.IsTrue(_world.View.IsAway(gem));
        // What somebody away drops is here again, and what they are given is away.
        Move(default, new ItemMove(gem, bag, default) { Place = At(1) }, new ItemMove(sword, default, hero));
        Assert.IsFalse(_world.View.IsAway(gem));
        Assert.IsTrue(_world.View.IsAway(sword));
        Assert.AreSequenceEqual([gem], FindNear(0, 4));

        _world.Remove(hero);
        _world.Step();
        Assert.IsFalse(_world.Exists(sword));
        Assert.IsFalse(_world.Exists(bag));
        Assert.IsTrue(_world.Exists(gem));
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }

    private static NavigationPlace At(float x) => new(new Vector3(x, 0, 0));

    private EntityId CreateHolder(RuleParameters? rule = null, double gold = 0) =>
        Note(_world.Create(new NewEntity { States = [_gold.WithValue(gold)], Rules = rule is null ? [] : [rule] }));

    private EntityId Create(NewItem item, RuleParameters? rule = null) =>
        Note(_world.Create(new NewEntity { Item = item, Rules = rule is null ? [] : [rule] }));

    private EntityId Note(EntityId entity)
    {
        _known.Add(entity);
        return entity;
    }

    [TestMethod]
    [DataRow("step")]
    [DataRow("paused")]
    [DataRow("land")]
    public void WhoCameInTheLastStepHearsOfNewItemsAlsoWhileTheGameIsPaused(string how)
    {
        EntityId hero = CreateHolder();
        _world.Step();
        _world.Events.Deliver();
        int told = 0;
        _world.Events.Listen<ItemsChanged>(_ => told++);
        for (int count = 0; count < 2; count++)
        {
            Create(new NewItem(hero));
            Action pass = how == "step" ? _world.Step : how == "paused" ? _world.StepPaused : _world.Land;
            pass();
            _world.Events.Deliver();
        }
        Assert.AreEqual(2, told);
    }

    private void Move(EntityId by, params ItemMove[] moves)
    {
        Assert.IsNull(_world.Check(new MoveItems(moves) { By = by }));
        _world.MoveItems(new MoveItems(moves) { By = by });
        _world.Step();
        CheckAll();
        foreach (ItemMove move in moves)
        {
            Assert.AreEqual(move.To, _world.View.TryGetHolder(move.Item, out EntityId holder) ? holder : default);
            Assert.AreEqual(move.Slots, _world.View.GetSlots(move.Item));
        }
    }

    // Each item is in one place, and no two are in a slot.
    private void CheckAll()
    {
        foreach (EntityId one in _known.Where(_world.Exists))
        {
            if (_world.View.IsItem(one))
            {
                Assert.AreNotEqual(_world.View.TryGetHolder(one, out _), _world.View.TryGetGround(one, out _));
            }
            ulong taken = 0;
            foreach (EntityId worn in FindWorn(one))
            {
                ulong slots = _world.View.GetSlots(worn).Bits;
                Assert.AreEqual(0UL, taken & slots);
                taken |= slots;
            }
        }
    }

    private List<EntityId> FindHeld(EntityId holder)
    {
        List<EntityId> found = [];
        _world.View.FindHeld(holder, found);
        return found;
    }

    private List<EntityId> FindWorn(EntityId holder)
    {
        List<EntityId> found = [];
        _world.View.FindWorn(holder, found);
        return found;
    }

    private List<EntityId> FindNear(float x, float radius)
    {
        List<EntityId> found = [];
        _world.View.FindItemsNear(At(x).Position, radius, found);
        return found;
    }

    private string Save()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return Encoding.UTF8.GetString(json.ToArray());
    }
}
