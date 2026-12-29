// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Characters.Equipment;
using Ore.Characters.Inventories;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Simulation.Attributes;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Items.Modifiers;

[TestClass]
public sealed class ChangedItemTests
{
    private const string Rarities = """
        [{ "id": "normal", "rank": 0 }, { "id": "magic", "rank": 1, "counts": [{ "count": 1, "weight": 1 }] },
         { "id": "rare", "rank": 2, "leastItemLevel": 5, "counts": [{ "count": 1, "weight": 1000 }, { "count": 2, "weight": 1 }] },
         { "id": "unique", "rank": 3, "onlyNamed": true }]
        """;

    private const string Modifiers = """
        [{ "id": "of_beasts", "slot": "suffix", "rolls": { "amount": { "least": 10, "most": 25, "whole": true } },
           "gives": { "life": { "rule": "attributes:change", "of": "max_life", "add": "roll(amount)" } } },
         { "id": "strong", "slot": "prefix", "rarities": ["rare"], "gives": { "strength": { "rule": "attributes:change", "of": "strength", "add": 1 } } }]
        """;

    private static readonly SlotSet Finger = SlotSet.Of(1);
    private static readonly MadeItem Magic = new(10, new("magic"), [new PickedModifier(new("of_beasts"), new Dictionary<string, float> { ["amount"] = 17 })]);

    private sealed record Upgrades(string Item, int Times = 1) : RuleParameters;

    // Gives the command as a talk does.
    private sealed class UpgradesRule(ChangedItemTests test) : Rule<Upgrades>, IReactTo<Attached>, ICommandGiver
    {
        private readonly ChangedItemTests _test = test;

        public void React(RuleContext rule, in Attached happened)
        {
            Assert.IsTrue(_test._setup.Commands.TryRead("upgrade_item", ["user", Parameters(rule).Item], out PreparedCommand? command, out string? problem), problem);
            for (int time = 0; time < Parameters(rule).Times; time++)
            {
                command.Start(rule, new FactScope(_test._setup.Facts, rule.World, ("user", rule.Owner)), this);
            }
        }

        public void Follow<TOutcome>(Request<TOutcome> request)
            where TOutcome : struct =>
            request.Then((_, _) => _test._answers.Add("done")).IfRefused((_, why) => _test._answers.Add($"{why.Kind}"));

        public void FollowRule(RuleContext rule, in Attach attach) => throw new NotSupportedException();
    }

    // What is rare takes two cells.
    private sealed class Grid(int columns) : GridRoom
    {
        private readonly int _columns = columns;

        protected override GridSize GetGridSize(EntityId holder, ReadOnlySpan<HeldItem> items, WorldView world) => new(_columns, 1);

        protected override GridSize? GetItemSize(EntityId item, WorldView world) => new(IsRare(world, item) ? 2 : 1, 1);
    }

    private readonly List<string> _answers = [];
    private GameSetup _setup = null!;
    private RuleSchema _schema = null!;
    private GameAttributes _attributes = null!;
    private ItemModifiers _modifiers = null!;
    private EntityDefinitions _entities = null!;
    private World _world = null!;
    private EntityId _hero;
    private int _columns = 6;
    private bool _wearsRare = true;

    [TestInitialize]
    public void Start()
    {
        _setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 100 }, { "id": "strength", "is": 10 }]""",
            ["entities/all.json"] = """[{ "id": "hero" }, { "id": "ring", "isItem": true, "marks": ["jewel"] }, { "id": "arrow", "isItem": true, "stack": 9, "marks": ["jewel"] }]""",
            ["rarities/all.json"] = Rarities,
            ["modifiers/all.json"] = Modifiers,
        });
        _setup.Facts.AddRole("user");
        _setup.Rules.AddItems(new ItemOptions
        {
            RoomOf = (_, _) => new Grid(_columns),
            CanWear = (world, _, item, _) => _wearsRare || !IsRare(world, item) ? null : new Refusal("it is too fine"),
        });
        _entities = _setup.AddEntities();
        _attributes = _setup.AddAttributes();
        _modifiers = _setup.AddModifiers();
        _setup.Rules.AddRule("test:upgrades", 1, new UpgradesRule(this));
        Assert.IsTrue(_setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
        _world = new(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true, ChecksKeptValues = true };
        _hero = _world.Create(_entities.Make(new DefinitionId("hero")));
        _world.Step();
    }

    [TestMethod]
    public void AWornItemIsRaisedInPlaceAndGoesBackAgain()
    {
        EntityId ring = Give(new NewItem(_hero, Finger), Magic, "heirloom");
        Assert.AreEqual("117 10", Values());

        Assert.AreEqual("done", Upgrade());

        Assert.AreEqual("117 11", Values());
        Assert.AreEqual("rare: of_beasts strong", Describe(ring));
        Assert.AreEqual(Finger, _world.View.GetSlots(ring));
        Assert.IsTrue(_world.View.TryFind(new("heirloom"), out EntityId named));
        Assert.AreEqual(ring, named);

        Reload();
        Assert.AreEqual("117 11", Values());
        EntityId again = _world.Create(_entities.Make(_entities.TakeRecord(_world.View, _hero)) with { Name = null });
        _world.Step();
        Assert.AreEqual("117 11", Values(again));

        Assert.IsTrue(_world.TryRequest(_modifiers.Change, new ChangeMadeItem(ring, Magic with { Modifiers = [] }), out _, out Refusal? refusal), refusal?.Reason);
        Assert.AreEqual("100 10", Values());
    }

    [TestMethod]
    public void ACarriedItemWithoutModifiersGetsTheFirstRarityThatAddsSome()
    {
        EntityId ring = Give(new NewItem(_hero), made: null);

        Assert.AreEqual("done", Upgrade("jewel"));

        Assert.AreEqual("magic: of_beasts", Describe(ring));
        Assert.AreEqual("100 10", Values());
    }

    [TestMethod]
    public void AnItemThatGrowsKeepsItsCellOrGetsAnotherOrIsRefused()
    {
        EntityId first = Give(new NewItem(_hero) { Cell = new(0, 0) }, Magic);
        EntityId second = Give(new NewItem(_hero) { Cell = new(3, 0) }, Magic);
        EntityId third = Give(new NewItem(_hero) { Cell = new(5, 0) }, Magic);

        Assert.AreEqual("done", Upgrade());
        Assert.AreEqual("done", Upgrade());
        Assert.AreEqual((new GridCell(0, 0), new GridCell(3, 0)), (CellOf(first), CellOf(second)));
        Assert.AreEqual("ore:no-room", Upgrade());
        Assert.AreEqual("magic: of_beasts", Describe(third));

        _columns = 7;
        Give(new NewItem(_hero) { Cell = new(6, 0) }, new MadeItem(1, Rarity: null, []));
        Assert.AreEqual("ore:no-room", Upgrade());
        _columns = 9;
        Assert.AreEqual("done", Upgrade());
        Assert.AreEqual(new GridCell(7, 0), CellOf(third));
    }

    [TestMethod]
    public void AWornItemThatItsWearerCouldNotPutOnIsRefused()
    {
        EntityId ring = Give(new NewItem(_hero, Finger), Magic);
        _wearsRare = false;

        Assert.AreEqual("ore:requirement", Upgrade());

        Assert.AreEqual("magic: of_beasts", Describe(ring));
        Assert.AreEqual("117 10", Values());
    }

    [TestMethod]
    [DataRow("rare", 10, "ore:no-higher-rarity")]
    [DataRow("magic", 4, "ore:item-level-too-low")]
    [DataRow(null, 0, "ore:elsewhere")]
    public void WhatCannotBeRaisedSaysWhy(string? rarity, int level, string kind)
    {
        if (rarity is not null)
        {
            Give(new NewItem(_hero), new MadeItem(level, new(rarity), []));
        }

        Assert.AreEqual(kind, Upgrade());
    }

    [TestMethod]
    public void AnItemIsNotRaisedFromWhatItWasBefore()
    {
        EntityId ring = Give(new NewItem(_hero), made: null);

        Assert.AreEqual("done, ore:item-changed", Upgrade(times: 2));

        Assert.AreEqual("magic: of_beasts", Describe(ring));
    }

    private static bool IsRare(WorldView world, EntityId item) => ItemModifiers.TryGetMade(world, item, out MadeItem? made) && made.Rarity == new DefinitionId("rare");

    private EntityId Give(NewItem place, MadeItem? made, string? name = null)
    {
        EntityDefinition ring = _entities.Find(new("ring"))!;
        NewEntity item = made is null ? _entities.Make(ring) : _modifiers.Make(_entities, ring, made);
        EntityId given = _world.Create(item with { Item = place, Name = name is null ? null : new DefinitionId(name) });
        _world.Step();
        return given;
    }

    private string Upgrade(string item = "ring", int times = 1)
    {
        _answers.Clear();
        _world.Attach(_hero, new Upgrades(item, times));
        _world.Step();
        _world.Step();
        return string.Join(", ", _answers);
    }

    private void Reload()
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
        _world.Step();
    }

    private GridCell CellOf(EntityId item) => _world.View.TryGetCell(item, out GridCell cell) ? cell : throw new AssertFailedException("It has no cell.");

    private string Values(EntityId who = default) =>
        $"{_attributes.Get(_world.View, who == default ? _hero : who, _attributes[new("max_life")])} {_attributes.Get(_world.View, who == default ? _hero : who, _attributes[new("strength")])}";

    private string Describe(EntityId item) =>
        ItemModifiers.TryGetMade(_world.View, item, out MadeItem? made) ? $"{made.Rarity}: {string.Join(' ', made.Modifiers.Select(static one => one.Modifier))}" : "nothing";
}
