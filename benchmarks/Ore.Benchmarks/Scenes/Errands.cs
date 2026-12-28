// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Characters.Inventories;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics.Bepu;
using Ore.Simulation;
using Ore.Simulation.Amounts;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Trade;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>A market where people do errands without end: they pick up what lies about, also two at once for the same thing, give things to others who walk, put them on and take them off, open
/// chests that spill, and buy and sell in a store whose stock is filled anew. Their packs are small, so that some of it finds no room.</summary>
public sealed class Errands : IScene
{
    private const float Speed = 4;
    private const float HalfSizeMeters = 14;
    private const float CounterMeters = 3;
    private const int Chests = 4;
    private const int LeastOnGround = 15;
    private const int MostOnGround = 40;
    private const int MostSold = 20;

    private const string Entities = """
        [
          { "id": "porter", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "porter", "amounts": ["gold"], "holds": [{ "item": "coat", "worn": true }, { "item": "nail", "amount": 12 }] },
          { "id": "smith", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "store": { "rule": "items:store",
            "price": { "gold": "item.traded_for > 0 ? item.traded_for : item.value * 1.5" }, "pays": { "gold": "item.traded_for > 0 ? item.traded_for : item.value * 0.8" },
            "stock": { "blades": { "table": "blades", "restocks": 2 }, "nails": { "table": "nails", "restocks": 2 }, "other": { "takesRest": true } } } } },
          { "id": "chest", "body": { "radius": 0.5, "height": 0.8 }, "holds": [{ "table": "chest" }], "rules": {
            "lid": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 0.3 },
            "use": { "rule": "things:usable", "seconds": 0.2 },
            "spill": { "rule": "things:spills", "in": "open" } } },
          { "id": "nail", "isItem": true, "stack": 20, "value": 1 },
          { "id": "sword", "isItem": true, "takes": { "hand": 1 }, "value": 12 },
          { "id": "halberd", "isItem": true, "takes": { "hand": 2 }, "value": 20 },
          { "id": "coat", "isItem": true, "takes": { "chest": 1 }, "value": 8 }
        ]
        """;

    private const string Loot = """
        [
          { "id": "blades", "pools": [{ "times": { "least": 3, "most": 3 }, "entries": [{ "item": "sword" }, { "item": "halberd" }] }] },
          { "id": "nails", "pools": [{ "entries": [{ "item": "nail", "amount": { "least": 20, "most": 20 }, "endless": true }] }, { "entries": [{ "item": "nail", "amount": { "least": 15, "most": 15 } }] }] },
          { "id": "chest", "pools": [{ "times": { "least": 4, "most": 4 }, "entries": [{ "item": "nail", "amount": { "least": 3, "most": 9 } }, { "item": "sword" }, { "item": "coat" }] }] }
        ]
        """;

    private static readonly DefinitionId[] Drawn = [new("blades"), new("nails")];
    private static readonly DefinitionId Sold = new("other");
    private static readonly DefinitionId[] Kinds = [new("nail"), new("nail"), new("sword"), new("halberd"), new("coat")];
    private static readonly DefinitionId Porter = new("porter");

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly Random _random;
    private readonly EntityDefinitions _definitions;
    private readonly Stores _stores;
    private readonly StackId _line;
    private readonly List<EntityId> _people = [];
    private readonly HashSet<EntityId> _toStore = [];
    private readonly List<EntityId> _chests = [];
    private readonly List<EntityId> _found = [];
    private readonly EntityId _smith;
    private EntityId _wanted;

    private Errands(World world, BepuSpatialIndexProvider indexes, EntityDefinitions definitions, Stores stores, StackId line, int people, int seed)
    {
        (World, _indexes, _definitions, _stores, _line, _random) = (world, indexes, definitions, stores, line, new Random(seed));
        _smith = world.Create(definitions.Make(new DefinitionId("smith"), new NavigationPlace(default)));
        for (int count = 0; count < people; count++)
        {
            _people.Add(world.Create(definitions.Make(Porter, Somewhere())));
        }
        for (int count = 0; count < Chests; count++)
        {
            _chests.Add(NewChest());
        }
        world.Land();
    }

    public World World { get; }

    public static Errands Create(int people, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["amounts/all.json"] = """[{ "id": "gold", "most": 500, "starts": 100 }]""",
            ["entities/all.json"] = Entities,
            ["equipment/all.json"] = """[{ "id": "porter", "slots": { "right": "hand", "left": "hand", "body": "chest" } }]""",
            ["loot/all.json"] = Loot,
        });
        RuleSchemaBuilder rules = setup.Rules;
        EntityDefinitions definitions = setup.AddEntities();
        setup.AddAmounts();
        Stores stores = setup.AddStores();
        setup.AddEquipment(definitions);
        SmallPack pack = new();
        rules.AddItems(new ItemOptions { RoomOf = (world, holder) => definitions.TryGet(world, holder, out EntityDefinition? definition) && definition.Id == Porter ? pack : null });
        rules.AddVolumes(new VolumeOptions());
        BodyMovement movement = rules.AddMovement(SceneParts.Movement);
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddPickingUp(new PickUpOptions { Orders = orders, ReachMeters = 1, Seconds = 0.3f });
        rules.AddHandingOver(new HandOverOptions { Orders = orders, ReachMeters = 1.5f, Seconds = 0.3f });
        Mechanisms mechanisms = setup.AddMechanisms();
        setup.AddUsables(new UsableOptions { Mechanisms = mechanisms, Movement = movement, Orders = orders });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the errands has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes);
        return new Errands(world, indexes, definitions, stores, orders.Line, people, seed);
    }

    public void Dispose() => _indexes.Dispose();

    public void Replenish()
    {
        World.Land();
        WorldView view = World.View;
        for (int index = 0; index < _chests.Count; index++)
        {
            view.FindHeld(_chests[index], _found);
            if (_found.Count == 0)
            {
                World.Remove(_chests[index]);
                _chests[index] = NewChest();
            }
        }
        view.FindItemsNear(default, HalfSizeMeters * 2, _found);
        for (int count = _found.Count; count < LeastOnGround; count++)
        {
            World.Create(_definitions.Make(OneOf(Kinds), Somewhere()) with { Item = new NewItem(Somewhere()) });
        }
        RemoveAbove(MostOnGround);
        _stores.GetGoods(view, _smith, Sold, _found);
        RemoveAbove(MostSold);
        World.Land();

        bool isServing = false;
        foreach (EntityId who in _people)
        {
            view.FindStack(who, _line, _found);
            if (_found.Count > 0)
            {
                continue;
            }
            if (_toStore.Contains(who) && Vector3.Distance(view.GetPlace(who).Position, view.GetPlace(_smith).Position) < CounterMeters)
            {
                // The smith serves one after the other.
                if (isServing)
                {
                    continue;
                }
                isServing = true;
                Trade(who);
            }
            _toStore.Remove(who);
            BeginErrand(who);
        }
        World.Land();
    }

    private void RemoveAbove(int most)
    {
        for (int count = _found.Count; count > most; count--)
        {
            int index = _random.Next(count);
            World.Remove(_found[index]);
            _found.RemoveAt(index);
        }
    }

    private void BeginErrand(EntityId who)
    {
        switch (_random.Next(8))
        {
            case 0 or 1:
                PickUp(who);
                break;
            case 2:
                HandOver(who);
                break;
            case 3:
                Change(who);
                break;
            case 4:
                World.Attach(who, new Use(OneOf(_chests), "open", Speed));
                break;
            case 5:
                Drop(who);
                break;
            case 6:
                World.Attach(who, new MoveTo(new Walk(Somewhere(), Speed / 2)));
                break;
            default:
                _toStore.Add(who);
                float angle = _random.NextSingle() * MathF.Tau;
                World.Attach(who, new MoveTo(new Walk(new NavigationPlace(new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) * (CounterMeters - 1)), Speed)));
                break;
        }
    }

    // Every other time it is what somebody else goes for already.
    private void PickUp(EntityId who)
    {
        if (_random.Next(2) == 0 || !World.Exists(_wanted) || !World.View.TryGetGround(_wanted, out _))
        {
            World.View.FindItemsNear(default, HalfSizeMeters * 2, _found);
            if (_found.Count == 0)
            {
                return;
            }
            _wanted = OneOf(_found);
        }
        World.Attach(who, new PickUp(_wanted, Speed));
    }

    private void HandOver(EntityId who)
    {
        EntityId other = OneOf(_people);
        if (other != who && TryFindCarried(who, out EntityId item))
        {
            int count = World.View.GetCount(item);
            World.Attach(who, new HandOver(item, other, Speed) { Count = count > 1 ? _random.Next(1, count + 1) : null });
        }
    }

    private void Change(EntityId who)
    {
        World.View.FindHeld(who, _found);
        if (_found.Count > 0)
        {
            EntityId item = OneOf(_found);
            TryMove(new MoveItems([new ItemMove(item, who, who) { Wear = World.View.GetSlots(item).IsEmpty }]) { By = who });
        }
    }

    private void Drop(EntityId who)
    {
        if (TryFindCarried(who, out EntityId item))
        {
            TryMove(new MoveItems([new ItemMove(item, who, default) { Place = World.View.GetPlace(who) }]) { By = who });
        }
    }

    private void Trade(EntityId who)
    {
        DefinitionId group = OneOf(Drawn);
        Attach looks = new(_smith, new DrawStock(group, new WeakId(who)));
        if (World.Check(looks) is null)
        {
            World.Attach(looks);
            World.Land();
        }
        for (int sales = 0; sales < 2 && TryFindCarried(who, out EntityId item); sales++)
        {
            TryMove(new MoveItems([new ItemMove(item, who, _smith) { Joins = true }]) { By = who, PaymentBy = _smith });
        }
        _stores.GetGoods(World.View, _smith, _random.Next(4) == 0 ? Sold : group, _found);
        if (_found.Count > 0)
        {
            EntityId goods = OneOf(_found);
            int count = World.View.GetCount(goods);
            TryMove(new MoveItems([new ItemMove(goods, _smith, who) { Joins = true, Count = count > 1 ? _random.Next(1, count + 1) : null }]) { By = who, PaymentBy = _smith });
        }
    }

    private void TryMove(in MoveItems moves)
    {
        if (World.Check(moves) is null)
        {
            World.MoveItems(moves);
            World.Land();
        }
    }

    private bool TryFindCarried(EntityId who, out EntityId item)
    {
        World.View.FindHeld(who, _found);
        _found.RemoveAll(one => !World.View.GetSlots(one).IsEmpty);
        item = _found.Count > 0 ? OneOf(_found) : default;
        return _found.Count > 0;
    }

    private EntityId NewChest() => World.Create(_definitions.Make(new DefinitionId("chest"), Somewhere()));

    // Not where the smith stands.
    private NavigationPlace Somewhere()
    {
        float angle = _random.NextSingle() * MathF.Tau;
        float distance = CounterMeters + 1 + (_random.NextSingle() * (HalfSizeMeters - CounterMeters - 1));
        return new(new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) * distance);
    }

    private T OneOf<T>(IReadOnlyList<T> all) => all[_random.Next(all.Count)];

    private sealed class SmallPack : GridRoom
    {
        protected override GridSize GetGridSize(EntityId holder, ReadOnlySpan<HeldItem> items, WorldView world) => new(3, 1);

        protected override GridSize? GetItemSize(EntityId item, WorldView world) => new(1, 1);
    }
}
