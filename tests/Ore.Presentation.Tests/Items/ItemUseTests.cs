// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Characters.Inventories;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Presentation.Items;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Presentation.Tests.Items;

/// <summary>A click on an item in the pack, which is four cells wide and two high.</summary>
[TestClass]
public sealed partial class ItemUseTests
{
    private sealed class Grid : GridRoom
    {
        public EntityDefinitions Entities { get; set; } = null!;

        protected override GridSize GetGridSize(EntityId holder, ReadOnlySpan<HeldItem> items, WorldView world) => new(4, 2);

        protected override GridSize? GetItemSize(EntityId item, WorldView world) =>
            Entities.TryGet(world, item, out EntityDefinition? kind) && kind.Id.Value == "sword" ? new(1, 2) : new(1, 1);
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly World _world;
    private readonly EntityDefinitions _entities;
    private readonly Equipment _equipment;
    private readonly Abilities _abilities;
    private readonly Life _life;
    private readonly GameAmounts _amounts;
    private readonly ItemActions _actions;
    private readonly EntityId _hero;

    public ItemUseTests()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = """
                [{ "id": "sip", "targets": "self", "isImmediate": true, "do": [{ "gives": { "life": "item.offered" }, "to": "user" }] },
                 { "id": "drink", "targets": "self", "isImmediate": true, "do": [{ "gives": { "life": 40 }, "to": "user" }] },
                 { "id": "throw", "targets": "anybody", "range": { "most": 9 }, "do": [{ "gives": { "life": 1 }, "to": "target" }] }]
                """,
            ["equipment/all.json"] = """
                [{ "id": "human", "slots": { "main_hand": "hand", "off_hand": "hand", "belt": "belt", "page": "book", "pocket": "book" } },
                 { "id": "spell_book", "slots": { "first": "rune", "second": "rune" } }]
                """,
            ["entities/all.json"] = """
                [{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "amounts": ["gold"] },
                 { "id": "sword", "isItem": true, "takes": { "hand": 1 } }, { "id": "halberd", "isItem": true, "takes": { "hand": 2 } },
                 { "id": "potion", "isItem": true, "takes": { "belt": 1 }, "use": { "ability": "drink" } }, { "id": "bomb", "isItem": true, "use": { "ability": "throw" } },
                 { "id": "book", "isItem": true, "equipment": "spell_book", "takes": { "book": 1 } }, { "id": "rune", "isItem": true, "takes": { "rune": 1 } },
                 { "id": "phial", "isItem": true, "use": { "ability": "sip", "holds": 40, "pours": "healing" } }, { "id": "flask", "isItem": true, "use": { "ability": "sip", "holds": 100, "pours": "healing" } },
                 { "id": "stone", "isItem": true }, { "id": "arrow", "isItem": true, "stack": 20 },
                 { "id": "dart", "isItem": true, "stack": 20, "takes": { "belt": 1 } },
                 { "id": "coin", "isItem": true, "stack": 20, "becomes": "gold" }]
                """,
            ["amounts/all.json"] = """[{ "id": "gold", "most": 5, "starts": 0 }]""",
        });
        Grid grid = new();
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        rules.AddItems(new ItemOptions { RoomOf = (_, _) => grid });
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
        grid.Entities = _entities;
        _amounts = setup.AddAmounts();
        _equipment = setup.AddEquipment(_entities);
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddHandingOver(new HandOverOptions { Orders = orders, ReachMeters = 1 });
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = orders,
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
            Amounts = new Dictionary<string, Amount> { ["life"] = _life },
        });
        _actions = new(_equipment, _abilities);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems.Select(static problem => problem.Message)));
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _hero = Create();
    }

    [TestMethod]
    public void ABottleOnAnotherIsPouredAsLongAsThatHasRoomAndSwapsOtherwise()
    {
        (EntityId phial, EntityId flask) = (Give("phial"), Give("flask"));
        Assert.AreEqual(ItemLook.Swap, ItemActions.SendTo(_world.View, _hero, phial, _hero, CellOf(flask)).Look);
        _world.Request(_life.SetLife, new SetLife(_hero, 70));
        _world.Step();
        Do(flask, ItemActionNames.Use);

        ItemAction pours = ItemActions.SendTo(_world.View, _hero, phial, _hero, CellOf(flask));
        Assert.AreEqual((ItemActionNames.Pour, ItemLook.Join), (pours.Name, pours.Look));
        Assert.IsNull(pours.Do(_world));
        _world.Step();
        Assert.AreEqual((100.0, 10.0), (_world.View.GetLeft(flask), _world.View.GetLeft(phial)));
    }

    [TestMethod]
    public void AClickUsesSetsInOrPutsOnAndSaysWhichBeforehand()
    {
        (EntityId potion, EntityId sword, EntityId book, EntityId rune, EntityId stone) = (Give("potion"), Give("sword"), Give("book"), Give("rune"), Give("stone"));

        // It has a slot too, and is not put on because nobody needs it.
        Assert.AreEqual((ItemActionNames.Use, ItemRefusals.NothingMissing), Say(potion));
        _world.Request(_life.SetLife, new SetLife(_hero, 50));
        _world.Step();
        Do(potion, ItemActionNames.Use);
        Assert.AreEqual(90, _world.View.Get(_hero, _life));
        Assert.IsFalse(_world.Exists(potion));

        Assert.AreEqual((ItemActionNames.Use, ItemActionRefusals.NoUse), Say(rune), "nobody wears a book yet");
        Do(book, ItemActionNames.Equip);
        Do(rune, ItemActionNames.SetInto);
        Assert.AreEqual((book, "first"), (HolderOf(rune), SlotsOf(rune)));
        Do(sword, ItemActionNames.Equip);
        Assert.AreEqual("main_hand", SlotsOf(sword));

        Assert.AreEqual((ItemActionNames.Use, ItemActionRefusals.AlreadyWorn), Say(sword));
        Assert.AreEqual((ItemActionNames.Use, ItemActionRefusals.NoUse), Say(stone));
        Assert.AreEqual(ItemRefusals.Elsewhere, _actions.Use(_world.View, Create(), stone).Why?.Kind);
        _world.Leave(_hero);
        _world.Step();
        Assert.AreEqual(new DefinitionId("ore:away"), Say(stone).Why);
    }

    [TestMethod]
    public void TheListOfOrdersHasWhatAWindowDoesAndWhatItCannot()
    {
        using PlayerOrders orders = new();
        orders.Begin(_world);
        (EntityId potion, EntityId sword, EntityId stone) = (Give("potion"), Give("sword"), Give("stone"));
        _world.Request(_life.SetLife, new SetLife(_hero, 50));
        _world.Step();
        (string, string, OrderAnswer) Click(EntityId item)
        {
            OrderReply reply = _actions.Give(orders, _hero, _actions.Use(_world.View, _hero, item));
            Assert.IsTrue(orders.TryFind(reply.Number, out OrderEntry entry));
            Assert.AreEqual(reply.Refusal?.Kind ?? default, entry.WhyKind);
            return (entry.Kind.Value, entry.Note.What.Value, entry.Answer);
        }

        Assert.AreEqual(("items:act", ItemActionNames.Equip, OrderAnswer.Taken), Click(sword));
        Assert.AreEqual("main_hand", SlotsOf(sword));
        Assert.AreEqual(("items:act", ItemActionNames.Use, OrderAnswer.Refused), Click(stone));
        Assert.AreEqual(("abilities:use", "drink", OrderAnswer.Taken), Click(potion));
        Step();
        Assert.AreEqual(90, _world.View.Get(_hero, _life));
    }

    [TestMethod]
    public void ARuneGoesIntoTheFirstBookWithAFreeSlotAndPushesNoneOut()
    {
        (EntityId first, EntityId second) = (Give("book"), Give("book"));
        Do(first, ItemActionNames.Equip);
        Do(second, ItemActionNames.Equip);
        EntityId[] runes = [.. Enumerable.Range(0, 5).Select(_ => Give("rune"))];
        foreach (EntityId rune in runes[..4])
        {
            Do(rune, ItemActionNames.SetInto);
        }

        Assert.AreSequenceEqual([first, first, second, second], runes[..4].Select(HolderOf));
        Assert.AreEqual((ItemActionNames.SetInto, ItemRefusals.SlotTaken), Say(runes[4]));
    }

    [TestMethod]
    public void WhatComesOffFitsIntoTheCellsOfAFullPackThatTheNewOneLeaves()
    {
        (EntityId worn, EntityId other) = (Give("sword"), Give("sword"));
        Do(worn, ItemActionNames.Equip);
        Do(other, ItemActionNames.Equip);
        EntityId sword = Give("sword");
        GridCell cell = CellOf(sword);
        for (int index = 0; index < 6; index++)
        {
            Give("stone");
        }

        ItemAction action = Do(sword, ItemActionNames.Equip);
        Assert.AreEqual(ItemLook.Swap, action.Look);
        Assert.AreEqual(("main_hand", "", cell), (SlotsOf(sword), SlotsOf(worn), CellOf(worn)));
    }

    [TestMethod]
    public void AGameCanRefuseThatSeveralPiecesComeOff()
    {
        (EntityId one, EntityId other, EntityId halberd) = (Give("sword"), Give("sword"), Give("halberd"));
        Do(one, ItemActionNames.Equip);
        Do(other, ItemActionNames.Equip);

        Assert.AreEqual(ItemActionRefusals.SeveralComeOff, new ItemActions(_equipment, _abilities) { MostComingOff = 1 }.Use(_world.View, _hero, halberd).Why?.Kind);
        Do(halberd, ItemActionNames.Equip);
        Assert.AreEqual(("main_hand off_hand", "", ""), (SlotsOf(halberd), SlotsOf(one), SlotsOf(other)));
    }

    [TestMethod]
    public void AGameAddsAKindAndOrdersThemOtherwise()
    {
        (EntityId potion, EntityId stone) = (Give("potion"), Give("stone"));
        ItemKind skips = new("skip", (world, _, item) =>
            _entities.TryGet(world, item, out EntityDefinition? kind) && kind.Id.Value == "stone" ? new ItemAction("skip", item, default, null) { Order = static (_, _) => null } : null);
        _actions.Kinds = [skips, .. _actions.Kinds.Reverse()];

        Do(stone, "skip");
        Do(potion, ItemActionNames.Equip);
        Assert.AreEqual("belt", SlotsOf(potion));
    }

    [TestMethod]
    public void WhatHasToBeAimedIsUsedOnceItIs()
    {
        (EntityId bomb, EntityId target) = (Give("bomb"), Create());
        ItemAction action = _actions.Use(_world.View, _hero, bomb);

        Assert.IsTrue(action is { NeedsTarget: true, IsPossible: true });
        Assert.AreEqual(ItemActionRefusals.NeedsTarget, action.Do(_world)?.Kind);
        _world.Request(_life.SetLife, new SetLife(target, 50));
        _world.Step();
        Assert.IsNull(action.Do(_world, new AbilityTarget(target)));
        Step();
        Assert.IsFalse(_world.Exists(bomb));
    }

    private (string Name, DefinitionId? Why) Say(EntityId item)
    {
        ItemAction action = _actions.Use(_world.View, _hero, item);
        return (action.Name, action.Why?.Kind);
    }

    private ItemAction Do(EntityId item, string name)
    {
        ItemAction action = _actions.Use(_world.View, _hero, item);
        Assert.AreEqual((name, null), (action.Name, action.Why));
        Assert.IsNull(action.Do(_world));
        Step();
        return action;
    }

    private void Step()
    {
        for (int step = 0; step < 5; step++)
        {
            _world.Step();
        }
    }

    private EntityId HolderOf(EntityId item) => _world.View.TryGetHolder(item, out EntityId holder) ? holder : default;

    private GridCell CellOf(EntityId item) => _world.View.TryGetCell(item, out GridCell cell) ? cell : new(-1, -1);

    private string SlotsOf(EntityId item) => string.Join(' ', _equipment.NamesOf(_world.View.GetSlots(item)));

    private EntityId Create()
    {
        EntityId made = _world.Create(_entities.Make(new DefinitionId("hero"), new NavigationPlace(default)));
        _world.Step();
        return made;
    }

    private EntityId Give(string what, EntityId? to = null, int count = 1)
    {
        EntityId item = _world.Create(_entities.Make(new DefinitionId(what)) with { Item = new NewItem(to ?? _hero) { Count = count } });
        _world.Step();
        return item;
    }
}
