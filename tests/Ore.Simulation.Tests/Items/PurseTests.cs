// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Items;

[TestClass]
public sealed class PurseTests
{
    private const string Entities = """
        [
          { "id": "party", "isGroup": true, "amounts": ["gold"] },
          { "id": "hero", "body": { "radius": 0.4, "height": 1.8 } },
          { "id": "rich", "inherits": "hero", "holds": [{ "item": "coin", "amount": 7 }, { "item": "bag" }] },
          { "id": "stone", "isItem": true },
          { "id": "coin", "isItem": true, "stack": 50, "becomes": "gold" },
          { "id": "bag", "isItem": true, "holds": [{ "item": "coin", "amount": 2 }] }
        ]
        """;

    // Nobody carries more than three things, with what is in their bags.
    private sealed class Room : ItemRoom
    {
        protected internal override Refusal? Find(in RoomChange change, ItemPlacing placing) => change.After.Length > 3 ? new Refusal("it is full") : null;
    }

    private readonly List<ItemBecameAmount> _became = [];
    private GameAmounts _amounts = null!;
    private EntityDefinitions _entities = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;
    private EntityId _party;

    private Amount Gold => _amounts[new("gold")];

    private double Money => _world.View.Get(_party, Gold);

    private string[] Load(double gold = 90, string entities = Entities)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/a.json"] = "[]",
            ["amounts/a.json"] = $$"""[{ "id": "gold", "most": 100, "starts": {{gold}} }]""",
            ["entities/a.json"] = entities,
        });
        _entities = setup.AddEntities();
        setup.AddAttributes();
        _amounts = setup.AddAmounts();
        setup.Rules.AddItems(new ItemOptions { RoomOf = static (_, _) => new Room() });
        setup.Rules.AddGroups(new GroupOptions());
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _schema = schema;
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true, ChecksKeptValues = true };
        _world.Events.Listen<ItemBecameAmount>(told => _became.Add(told.Event));
        _party = _world.Create(_entities.Make(new DefinitionId("party")));
        return [];
    }

    private EntityId Join(string what = "hero")
    {
        EntityId who = Make(what);
        _world.Attach(who, new Member(_party));
        Step();
        return who;
    }

    private EntityId Make(string what) => _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(default)));

    private EntityId Lay(int count) => Give(new NewItem(new NavigationPlace(Vector3.UnitX)) { Count = count });

    private EntityId Give(NewItem item) => _world.Create(_entities.Make(new DefinitionId("coin")) with { Item = item });

    private void Step()
    {
        _world.Step();
        _world.Events.Deliver();
    }

    private int CountHeld(EntityId who)
    {
        List<EntityId> held = [];
        _world.View.FindHeld(who, held);
        return held.Count;
    }

    [TestMethod]
    [DataRow(90, 5, 95, 0)]
    [DataRow(90, 20, 100, 10)]
    public void AsMuchAsFitsBecomesTheAmountOfTheGroup(int before, int lying, int after, int left)
    {
        Assert.IsEmpty(Load(before));
        EntityId hero = Join();
        // Money needs no room in the pack.
        for (int index = 0; index < 3; index++)
        {
            _world.Create(_entities.Make(new DefinitionId("stone")) with { Item = new NewItem(hero) });
        }
        EntityId coins = Lay(lying);
        Step();
        Assert.AreEqual(lying - left, _world.View.CountThatFits(coins, hero, hero));

        _world.MoveItems(new MoveItems([new ItemMove(coins, default, hero) { Joins = true }]) { By = hero });
        Step();

        Assert.AreEqual((after, left > 0, 3), ((int)Money, _world.Exists(coins), CountHeld(hero)));
        Assert.AreEqual((_party, lying - left, left, hero), Assert.ContainsSingle(_became) is var one ? (one.Of, one.Count, one.Left, one.By) : default);
        if (left > 0)
        {
            Assert.AreEqual((left, true), (_world.View.GetCount(coins), _world.View.TryGetGround(coins, out _)));
            Assert.AreEqual(ItemRefusals.AmountFull, _world.Check(new MoveItems([new ItemMove(coins, default, hero)]))?.Kind);
        }
    }

    [TestMethod]
    public void ABagThatHasTheAmountKeepsItsName()
    {
        Assert.IsEmpty(Load(10, Entities.Replace("""{ "id": "bag", "isItem": true,""", """{ "id": "bag", "isItem": true, "amounts": ["gold"],""", StringComparison.Ordinal)));
        EntityId bag = _world.Create(_entities.Make(new DefinitionId("bag"), new NavigationPlace(default)) with { Name = new("savings") });
        EntityId coins = Lay(5);
        Step();

        _world.MoveItems(new MoveItems([new ItemMove(coins, default, bag)]));
        Step();

        Assert.AreEqual((17, true), ((int)_world.View.Get(bag, Gold), _world.View.TryFind(new("savings"), out _)));
    }

    [TestMethod]
    public void WhatIsMadeForAMemberSaysHowMuchIsLeft()
    {
        Assert.IsEmpty(Load(95));
        EntityId hero = Join();

        EntityId reward = Give(new NewItem(hero) { Count = 30 });
        Step();

        Assert.AreEqual((100, 0, false), ((int)Money, CountHeld(hero), _world.Exists(reward)));
        Assert.AreEqual((5, 25), Assert.ContainsSingle(_became) is var one ? (one.Count, one.Left) : default);
    }

    [TestMethod]
    public void MoneyOfWhoeverJoinsBecomesThatOfTheGroupAndStaysThere()
    {
        Assert.IsEmpty(Load(10));
        EntityId rich = Make("rich");
        Step();
        Assert.AreEqual((10, 2), ((int)Money, CountHeld(rich)));

        _world.Attach(rich, new Member(_party));
        Join();
        // Seven of their own and two in the bag.
        Assert.AreEqual((19, 1), ((int)Money, CountHeld(rich)));

        _world.Remove(rich);
        Step();
        Assert.AreEqual(19, Money);
        _world = World.Load(_schema, Save());
        Assert.AreEqual(19, Money);
    }

    [TestMethod]
    public void WhoeverIsMadeAgainBringsNoMoneyTwice()
    {
        Assert.IsEmpty(Load(10));
        // A group without members would be gone.
        Join();
        EntityId rich = Join("rich");
        Assert.AreEqual(19, Money);

        ThingRecord record = ThingRecord.FromJson(_entities.TakeRecord(_world.View, rich).ToJson());
        _world.Remove(rich);
        Step();
        EntityId again = _world.Create(_entities.Make(record, new NavigationPlace(default)));
        _world.Attach(again, new Member(_party));
        Step();
        Step();

        Assert.AreEqual((19, 1), ((int)Money, CountHeld(again)));
    }

    // Three more fit when they come back, and the other coins must not be lost.
    [TestMethod]
    public void WhatIsGivenBackAndDoesNotFitIsNotLost()
    {
        Assert.IsEmpty(Load(100));
        Join();
        EntityId rich = Join("rich");
        ThingRecord record = _entities.TakeRecord(_world.View, rich);
        _world.Remove(rich);
        _world.ChangeAmount(new ChangeAmount(_party, Gold, -3));
        Step();

        NewEntity back = _entities.Make(record, new NavigationPlace(default));
        EntityId again = _world.Create(back with { Rules = [new Member(_party), .. back.Rules] });
        Step();
        Step();

        List<EntityId> held = [];
        _world.View.FindHeld(again, held);
        int coins = held.Where(one => _entities.TryGet(_world.View, one, out EntityDefinition? what) && what.Id == new DefinitionId("coin")).Sum(_world.View.GetCount);
        Assert.AreEqual(97 + 7, (int)Money + coins);
    }

    [TestMethod]
    public void TwoWhoTakeInTheSameStepLoseNothing()
    {
        Assert.IsEmpty(Load());
        (EntityId one, EntityId other) = (Join(), Join());
        (EntityId first, EntityId second) = (Lay(8), Lay(8));
        Step();

        _world.MoveItems(new MoveItems([new ItemMove(first, default, one)]));
        _world.MoveItems(new MoveItems([new ItemMove(second, default, other)]));
        Step();

        Assert.AreEqual((100, false, 6), ((int)Money, _world.Exists(first), _world.View.GetCount(second)));
    }

    [TestMethod]
    public void PaymentOfTheSameRequestMakesRoom()
    {
        Assert.IsEmpty(Load(100));
        EntityId hero = Join();
        EntityId coins = Lay(20);
        Step();

        _world.MoveItems(new MoveItems([new ItemMove(coins, default, hero)]) { Payments = [new Payment(_party, default, Gold, 15)] });
        Step();

        Assert.AreEqual((100, 5), ((int)Money, _world.View.GetCount(coins)));
    }

    [TestMethod]
    public void OnlyAPlainItemBecomesAnAmount() =>
        Assert.StartsWith("$[4].becomes ", Assert.ContainsSingle(Load(entities: Entities.Replace("\"stack\": 50", "\"holds\": [{ \"item\": \"stone\" }]", StringComparison.Ordinal)).Where(static one => one.Contains("becomes", StringComparison.Ordinal))));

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
