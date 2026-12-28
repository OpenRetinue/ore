// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;
using System.Text.RegularExpressions;
using Ore.Characters.Inventories;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Growth;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Definitions;

[TestClass]
public sealed class ThingRecordTests
{
    private const string Hero = """{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "learns": true, "amounts": ["mana"] }""";
    private const string Chest = """{ "id": "chest", "holds": [{ "item": "sword" }] }""";
    private const string Items = """
        { "id": "sword", "isItem": true, "takes": { "hand": 1 } }, { "id": "ring", "isItem": true, "marks": ["ring"], "takes": { "finger": 1 } },
        { "id": "bag", "isItem": true }, { "id": "arrow", "isItem": true, "stack": 40 }
        """;

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed class Grid(int size) : GridRoom
    {
        protected override GridSize GetGridSize(EntityId holder, ReadOnlySpan<HeldItem> items, WorldView world) => new(size, size);

        protected override GridSize? GetItemSize(EntityId item, WorldView world) => new GridSize(1, 1);
    }

    private sealed record Hunts(IReadOnlyDictionary<DefinitionReference<EntityDefinition>, int> With) : RuleParameters;

    private sealed class HuntsRule : Rule<Hunts>
    {
        protected internal override bool IsLasting(Hunts parameters) => true;
    }

    private sealed record Game(World World, EntityDefinitions Entities, ItemModifiers Modifiers, Life Life, GameAttributes Attributes, GameAmounts Amounts, FactNames Facts)
    {
        public WorldView View => World.View;

        public EntityId Create(string what, Func<NewEntity, NewEntity>? change = null)
        {
            NewEntity made = Entities.Make(new DefinitionId(what), new NavigationPlace(default));
            EntityId id = World.Create(change is null ? made : change(made));
            World.Step();
            return id;
        }

        public EntityId Give(string what, NewItem where) => Create(what, made => made with { Item = where });

        public string Take(EntityId thing) => Encoding.UTF8.GetString(Entities.TakeRecord(View, thing).ToJson());

        public EntityId MakeAgain(string record)
        {
            List<EntityId> told = [];
            using IDisposable listener = World.Events.Listen<ItemsChanged>(happened => told.Add(happened.Event.Holder));
            EntityId id = World.Create(Entities.Make(ThingRecord.FromJson(Encoding.UTF8.GetBytes(record)), new NavigationPlace(default)));
            World.Step();
            World.Events.Deliver();
            Assert.IsEmpty(told, "Whoever comes with their things has not got them.");
            return id;
        }

        // Such as "ring(finger) 3xarrow(0,1)", and what is in something in brackets after it.
        public string Held(EntityId holder)
        {
            List<EntityId> held = [];
            View.FindHeld(holder, held);
            return string.Join(' ', held.Select(Tell).Order(StringComparer.Ordinal));
        }

        private string Tell(EntityId item)
        {
            Assert.IsTrue(Entities.TryGet(View, item, out EntityDefinition? what));
            string where = View.GetSlots(item).IsEmpty ? View.TryGetCell(item, out GridCell cell) ? $"{cell.Column},{cell.Row}" : "" : string.Join('+', View.GetSlotNames(item));
            string inside = Held(item);
            return $"{(View.GetCount(item) is > 1 and int count ? $"{count}x" : "")}{what.Id}({where}){(inside.Length > 0 ? $"[{inside}]" : "")}";
        }
    }

    private static Game Start(int grid = 3, string items = Items, string layout = """{ "id": "human", "slots": { "hand": "hand", "finger": "finger" } }""", bool isRenamed = false)
    {
        string Name(string json) => !isRenamed ? json
            : Regex.Replace(Regex.Replace(json, "\"(hero|sword|ring|bag|arrow|magic|of_the_bear|strength|wins|mana)\"", "\"new_$1\""), "\"id\": \"new_(\\w+)\"", "$0, \"formerIds\": [\"$1\"]");

        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = Name("""[{ "id": "strength", "is": 1, "grows": { "experience": [0, 10, 20] } }]"""),
            ["amounts/all.json"] = Name("""[{ "id": "mana", "most": 50, "starts": 20 }]"""),
            ["facts/all.json"] = Name("""[{ "id": "wins", "type": "number", "of": "actor" }]"""),
            ["entities/all.json"] = Name($"[{Hero}, {Chest}, {items}]"),
            ["equipment/all.json"] = $"[{layout}]",
            ["loot/all.json"] = Name("""[{ "id": "few", "pools": [{ "entries": [{ "item": "arrow", "amount": { "least": 7 } }] }] }]"""),
            ["rarities/all.json"] = Name("""[{ "id": "magic", "rank": 1 }]"""),
            ["modifiers/all.json"] = Name("""
                [{ "id": "of_the_bear", "slot": "suffix", "fits": [["ring"]], "rolls": { "amount": { "least": 1, "most": 9, "whole": true } },
                   "gives": { "strength": { "rule": "attributes:change", "of": "strength", "add": "roll(amount)" } } }]
                """),
        });
        setup.Rules.AddItems(new ItemOptions { RoomOf = (_, _) => grid > 0 ? new Grid(grid) : null });
        Life life = setup.Rules.AddLife(new Hundred());
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [life.WithFull()] });
        GameAttributes attributes = setup.AddAttributes();
        GameAmounts amounts = setup.AddAmounts();
        setup.Rules.AddRule("test:hunts", 1, new HuntsRule());
        setup.AddEquipment(entities);
        ItemModifiers modifiers = setup.AddModifiers();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        return new Game(new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true }, entities, modifiers, life, attributes, amounts, setup.Facts);
    }

    private static (Game Game, EntityId Hero) StartWithThings()
    {
        Game game = Start();
        EntityId hero = game.Create("hero");
        MadeItem made = new(10, new("magic"), [new PickedModifier(new("of_the_bear"), new Dictionary<string, float> { ["amount"] = 7 })]);
        Assert.IsTrue(game.View.TryFindSlots(hero, ["finger"], out Ore.Characters.Equipment.SlotSet finger));
        game.World.Create(game.Modifiers.Make(game.Entities, game.Entities.Find(new("ring"))!, made) with { Item = new NewItem(hero, finger), Name = new("heirloom") });
        EntityId bag = game.Give("bag", new NewItem(hero) { Cell = new(0, 0) });
        game.Give("arrow", new NewItem(bag) { Cell = new(2, 0), Count = 30 });
        game.Give("sword", new NewItem(hero) { Cell = new(2, 2) });
        Assert.AreEqual("bag(0,0)[30xarrow(2,0)] ring(finger) sword(2,2)", game.Held(hero));
        return (game, hero);
    }

    [TestMethod]
    public void WhatSomebodyHasIsWhereItWasInAnotherWorld()
    {
        (Game before, EntityId hero) = StartWithThings();

        Game after = Start();
        EntityId again = after.MakeAgain(before.Take(hero));

        Assert.AreEqual(before.Held(hero), after.Held(again));
        Assert.IsTrue(after.View.TryFind(new("heirloom"), out EntityId ring));
        Assert.IsTrue(ItemModifiers.TryGetMade(after.View, ring, out MadeItem? made));
        Assert.AreEqual(7, Assert.ContainsSingle(made.Modifiers).Values["amount"]);
    }

    [TestMethod]
    public void WhatWaitedForACellTakesNoneFromWhatHadOne()
    {
        Game before = Start(grid: 1);
        (EntityId hero, EntityId other) = (before.Create("hero"), before.Create("hero"));
        EntityId arrow = before.Give("arrow", new NewItem(hero));
        EntityId sword = before.Give("sword", new NewItem(other));
        before.World.MoveItems(new MoveItems([new(sword, other, hero) { Cell = new(0, 0) }, new(arrow, hero, hero) { MayWait = true }]));
        before.World.Step();
        Assert.AreEqual("arrow() sword(0,0)", before.Held(hero));

        Game after = Start(grid: 1);
        Assert.AreEqual("arrow() sword(0,0)", after.Held(after.MakeAgain(before.Take(hero))));
    }

    [TestMethod]
    public void WhatHasAnotherIdTodayComesBackUnderIt()
    {
        (Game before, EntityId hero) = StartWithThings();
        before.World.SetFact(new SetFact(before.Facts["wins"], 3, hero));
        before.World.Request(before.Attributes.Gain, new GainExperience(hero, before.Attributes[new("strength")], 12));
        before.World.ChangeAmount(new ChangeAmount(hero, before.Amounts[new("mana")], -7));
        before.World.Attach(new Attach(hero, new Hunts(new Dictionary<DefinitionReference<EntityDefinition>, int> { [new(before.Entities.Find(new("sword"))!)] = 2 })));
        before.World.Step();

        Game after = Start(isRenamed: true);
        string record = before.Take(hero);
        EntityId again = after.MakeAgain(record);

        Assert.AreEqual("new_bag(0,0)[30xnew_arrow(2,0)] new_ring(finger) new_sword(2,2)", after.Held(again));
        Assert.IsTrue(after.View.TryFind(new("heirloom"), out EntityId ring));
        Assert.IsTrue(ItemModifiers.TryGetMade(after.View, ring, out MadeItem? made));
        Assert.AreEqual("new_magic new_of_the_bear", $"{made.Rarity} {Assert.ContainsSingle(made.Modifiers).Modifier}");
        Assert.AreEqual(3, after.View.GetFact(after.Facts["new_wins"], again));
        Assert.AreEqual(12, after.Attributes.GetProgress(after.View, again, after.Attributes[new("new_strength")]).Experience);
        Assert.AreEqual(2, after.View.FindParameters<Hunts>(again)!.With[new(after.Entities.Find(new("new_sword"))!)]);
        Assert.AreEqual(13, after.View.Get(again, after.Amounts[new("new_mana")]));
        Assert.DoesNotContain("\"sword\"", after.Take(again));

        EntityId both = after.MakeAgain(record.Replace("\"heirloom\"", "\"second\"").Replace("\"amounts:mana\":", "\"amounts:mana\":{\"value\":1},\"amounts:new_mana\":"));
        Assert.AreEqual(13, after.View.Get(both, after.Amounts[new("new_mana")]));
    }

    [TestMethod]
    public void AChestHoldsWhatWasLeftInIt()
    {
        Game game = Start();
        EntityId chest = game.Create("chest");
        Assert.AreEqual("sword(0,0)", game.Held(chest));
        Assert.AreEqual("sword(0,0)", game.Held(game.MakeAgain(game.Take(chest))));

        List<EntityId> held = [];
        game.View.FindHeld(chest, held);
        game.World.Remove(held[0]);
        game.World.Step();

        Assert.AreEqual("", game.Held(game.MakeAgain(game.Take(chest))));
    }

    [TestMethod]
    [DataRow("chest", null)]
    [DataRow("pouch", """{"definition":"pouch","holds":[{"count":7,"definition":"arrow"}]}""")]
    public void WhatNobodyTouchedHasNoRecordUnlessItWasDrawn(string what, string? expected)
    {
        Game game = Start(items: Items + """, { "id": "pouch", "holds": [{ "table": "few" }] }""", grid: 0);
        EntityId thing = game.Create(what);

        Assert.AreEqual(expected is not null, game.Entities.TryTakeRecord(game.View, thing, out ThingRecord? record));
        Assert.AreEqual(expected, record is null ? null : Encoding.UTF8.GetString(record.ToJson()));
    }

    [TestMethod]
    public void WhatIsNoLongerWornThereIsCarriedAndDrivesNothingFromItsPlace()
    {
        (Game before, EntityId hero) = StartWithThings();

        Game after = Start(layout: """{ "id": "human", "slots": { "hand": "hand" } }""", items: Items.Replace("\"finger\": 1", "\"hand\": 1").Replace("\"stack\": 40", "\"stack\": 5"));

        // The larger pile stays one.
        Assert.AreEqual("bag(0,0)[30xarrow(2,0)] ring(1,0) sword(2,2)", after.Held(after.MakeAgain(before.Take(hero))));
    }

    [TestMethod]
    public void WhatHasNoRoomLiesBesideThem()
    {
        (Game before, EntityId hero) = StartWithThings();

        Game after = Start(grid: 1);
        EntityId again = after.MakeAgain(before.Take(hero));

        Assert.AreEqual("bag(0,0)[30xarrow(0,0)] ring(finger)", after.Held(again));
        List<EntityId> near = [];
        after.View.FindItemsNear(default, 3, near);
        Assert.IsTrue(after.Entities.TryGet(after.View, Assert.ContainsSingle(near), out EntityDefinition? sword));
        Assert.AreEqual(new DefinitionId("sword"), sword.Id);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatHasNoRoomWaitsForTheGroundUnderWhoeverStandsNowhere(bool isTakenAgain)
    {
        (Game before, EntityId hero) = StartWithThings();
        List<EntityId> held = [];
        before.View.FindHeld(hero, held);
        EntityId bag = held.Single(item => before.Entities.TryGet(before.View, item, out EntityDefinition? what) && what.Id == new DefinitionId("bag"));
        // In the smaller bag of the other world only one of the two has room.
        before.Give("sword", new NewItem(bag) { Cell = new(2, 1) });
        string record = before.Take(hero);

        Game after = Start(grid: 1);
        EntityId again = MakeNowhere(record);
        if (isTakenAgain)
        {
            string later = after.Take(again);
            after = Start(grid: 1);
            again = MakeNowhere(later);
        }
        Assert.IsEmpty(Near());

        after.World.PutBodies([new BodyPlacement(again, new NavigationPlace(default))]);
        after.World.PutBodies([new BodyPlacement(again, new NavigationPlace(default))]);
        after.World.Step();
        after.World.Step();

        Assert.AreEqual("bag(0,0)[30xarrow(0,0)] ring(finger)", after.Held(again));
        Assert.HasCount(2, Near());

        EntityId MakeNowhere(string from)
        {
            EntityId made = after.World.Create(after.Entities.Make(ThingRecord.FromJson(Encoding.UTF8.GetBytes(from))));
            after.World.Step();
            return made;
        }

        List<EntityId> Near()
        {
            List<EntityId> near = [];
            after.View.FindItemsNear(default, 3, near);
            return near;
        }
    }

    [TestMethod]
    public void AnItemWithoutADefinitionIsReportedAndTheRestIsThere()
    {
        (Game before, EntityId hero) = StartWithThings();

        Game after = Start(items: Items.Replace("\"id\": \"bag\"", "\"id\": \"sack\""));
        after.World.ThrowsOnRuleError = false;
        EntityId again = after.MakeAgain(before.Take(hero));

        Assert.AreEqual("ring(finger) sword(2,2)", after.Held(again));
        Assert.Contains("bag", Assert.ContainsSingle(after.World.Errors).ToString());
    }

    [TestMethod]
    public void TheDeadHaveTheirThings()
    {
        (Game before, EntityId hero) = StartWithThings();
        before.World.Request(before.Life.Kill, new Kill(hero));
        before.World.Step();
        Assert.IsTrue(before.Life.IsDead(before.View, hero));

        Game after = Start();
        EntityId again = after.MakeAgain(before.Take(hero));

        Assert.IsTrue(after.Life.IsDead(after.View, again));
        Assert.AreEqual(before.Held(hero), after.Held(again));
    }
}
