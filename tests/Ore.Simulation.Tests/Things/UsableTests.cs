// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Loot;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Things;

// A floor of 10 m by 10 m, which a door at z = 0 can divide.
[TestClass]
public sealed class UsableTests
{
    private static readonly NavigationGeometry Geometry = new()
    {
        Vertices = [new(-5, 0, -5), new(-5, 0, 5), new(5, 0, 5), new(5, 0, -5)],
        Triangles = [0, 1, 2, 0, 2, 3],
        TriangleLayers = [1, 1],
    };

    private static readonly NavigationMesh Floor = NavigationMesh.Build(Geometry, new NavigationMeshSettings());

    private static readonly NavigationMesh PreparedFloor = NavigationMesh.Build(
        Geometry with { PreparedObstacles = new Dictionary<ulong, NavigationObstacle> { [1] = new(new(0, 1, 0), new(10, 2, 0.4f), 0) } },
        new NavigationMeshSettings());

    private static readonly NavigationAgentType WalkerType = new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 };

    private sealed record Hurries : RuleParameters;

    private sealed class HurriesRule : Rule<Hurries>, IContribute<CooldownSeconds>
    {
        public void Contribute(RuleAnswer rule, in CooldownSeconds question, Role role, Contributions contributions) =>
            contributions.Multiply(0.5);
    }

    private sealed record Boss(EntityId Door, string? Position, float Speed) : RuleParameters;

    // Gives its owner the order, and notes how that went.
    private sealed class BossRule(List<string> told) : Rule<Boss>, IReactTo<Attached>, IReactTo<StartedRuleEnded>
    {
        private readonly List<string> _told = told;

        public void React(RuleContext rule, in Attached happened) =>
            rule.Attach(new Attach(rule.Owner, new Use(Parameters(rule).Door, Parameters(rule).Position, Parameters(rule).Speed)), out _)
                .IfRefused((rule, why) => _told.Add($"not begun: {why.Kind}"));

        public void React(RuleContext rule, in StartedRuleEnded happened)
        {
            _told.Add($"{happened.Reason} {happened.Why?.Kind}".Trim());
            rule.End();
        }
    }

    private sealed record Stays : RuleParameters;

    private sealed class StaysRule : Rule<Stays>, IRefuse<MoveItems>
    {
        protected internal override Lifetime? GetLifetime(Stays parameters) => Lifetime.UntilRemoved;

        protected internal override SleepReasons GetStaysAwakeWhile(Stays parameters) => SleepReasons.NotInUse;

        public Refusal? Refuse(RuleAnswer rule, in MoveItems request, Role role) => new("it stays where it is");
    }

    private sealed record Listens : RuleParameters;

    private sealed class ListensRule(List<string> told) : Rule<Listens>, IReactInRole<Used, AsPlace>, IReactInRole<UseRefused, AsPlace>, IReactTo<LootDropped>
    {
        private readonly List<string> _told = told;

        protected internal override Lifetime? GetLifetime(Listens parameters) => Lifetime.UntilRemoved;

        public void ReactInRole(RuleContext rule, in Used happened, AsPlace role) => _told.Add($"used {happened.Times}");

        public void ReactInRole(RuleContext rule, in UseRefused happened, AsPlace role) => _told.Add($"refused {happened.Why.Kind}");

        public void React(RuleContext rule, in LootDropped happened) => _told.Add($"{happened.For} {string.Join(' ', happened.Items)}");
    }

    private sealed record Watches(EntityId What, EntityId At) : RuleParameters;

    // Notes whether its owner sees somebody once what it watches is removed.
    private sealed class WatchesRule(List<string> told) : Rule<Watches>, IReactTo<Attached>, IReactToWatched<Removed>
    {
        private readonly List<string> _told = told;

        protected internal override Lifetime? GetLifetime(Watches parameters) => Lifetime.UntilRemoved;

        public void React(RuleContext rule, in Attached happened) => rule.Watch(Parameters(rule).What);

        public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened) =>
            _told.Add($"sees {rule.World.IsClear(rule.Owner, Parameters(rule).At, SolidFor.Sight)}");
    }

    private sealed class NothingSolid : ISolidGround
    {
        public bool TryFindGround(Vector3 point, float reach, out GroundHit ground)
        {
            ground = default;
            return false;
        }

        public bool IsClear(Vector3 start, Vector3 target) => true;

        public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit)
        {
            hit = default;
            return false;
        }
    }

    private static readonly Vector3 Front = new(0, 1, -3);
    private static readonly Vector3 Behind = new(0, 1, 3);

    private sealed record Level(World World, DotRecastNavigator Navigator, SolidObstacles Ground, int Walker)
    {
        public string Describe(EntityId door, Mechanisms mechanisms)
        {
            mechanisms.TryGet(World.View, door, out MechanismStatus status);
            Assert.AreEqual(World.View.IsClear(Front, Behind), Navigator.CanReach(Walker, new(new(0, 0, -3)), new(new(0, 0, 3)), 0));
            return $"{status.Position ?? $"{status.From} to {status.To}"}{(World.View.IsClear(Front, Behind) ? "" : ", no way")}";
        }
    }

    private readonly List<string> _told = [];
    private NavigationMesh _floor = Floor;
    private FactNames _names = null!;
    private Mechanisms _mechanisms = null!;
    private Usables _usables = null!;
    private RuleSchema _schema = null!;
    private Level _level = null!;
    private EntityId _door;

    private World World => _level.World;

    [TestInitialize]
    public void Start()
    {
        GameSetup setup = new(new MemoryContentFiles());
        _names = setup.Facts;
        _names.Add(new(new("has_key"), FactType.Flag));
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        rules.AddItems(new ItemOptions());
        BodyMovement movement = rules.AddMovement(new MovementOptions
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
            AgentTypes = [WalkerType],
        });
        setup.AddHiding(movement);
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        _mechanisms = setup.AddMechanisms();
        setup.AddClocks();
        rules.AddRule("hurries", 1, new HurriesRule());
        _usables = setup.AddUsables(new UsableOptions
        {
            Mechanisms = _mechanisms,
            Movement = movement,
            Orders = orders,
        });
        rules.AddRule("boss", 1, new BossRule(_told));
        rules.AddRule("stays", 1, new StaysRule());
        rules.AddRule("listens", 1, new ListensRule(_told));
        rules.AddRule("watches", 1, new WatchesRule(_told));
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out _));
        _schema = schema;
        _level = Create((navigator, ground) => new World(_schema, ticksPerSecond: 10, seed: 1, navigator: navigator, physics: new(ground)));
    }

    private Level Create(Func<DotRecastNavigator, SolidObstacles, World> create)
    {
        DotRecastNavigator navigator = new(_floor);
        SolidObstacles ground = new(new NothingSolid());
        World world = create(navigator, ground);
        world.ThrowsOnRuleError = true;
        return new(world, navigator, ground, navigator.AddAgentType(WalkerType));
    }

    private void CreateDoor(float? returnsAfter = null, Usable? usable = null)
    {
        _door = World.Create(new NewEntity
        {
            Volume = new Volume(VolumeShape.Box(new Vector3(10, 2, 0.4f)), new Vector3(0, 1, 0)),
            Rules = [new Mechanism(["closed", "open"], seconds: 0.3f, returnsAfter: returnsAfter), new Blocks(["closed"]), .. usable is null ? (RuleParameters[])[] : [usable]],
        });
        World.Step();
    }

    private EntityId CreateBody(float z) => World.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new(new(0, 0, z)) });

    private bool IsOpenAt(float x, float z) => _level.Navigator.CanStand(_level.Walker, new(new(x, 0, z)), 0);

    private Vector3 PlaceOf(EntityId body) => World.View.GetPlace(body).Position with { Y = 0 };

    private void CreateChest(params RuleParameters[] rules)
    {
        _door = World.Create(new NewEntity
        {
            Body = new CylinderShape(0.4f, 0.8f),
            Place = new(new(0, 0, 0)),
            Rules = [new Mechanism(["closed", "open"], seconds: 0.3f), .. rules],
        });
        World.Step();
    }

    // Lists what changes, and checks after each step that the door is the same in a level that a save is loaded into.
    private string Run(int steps)
    {
        List<string> seen = [_level.Describe(_door, _mechanisms)];
        for (int step = 0; step < steps; step++)
        {
            World.Step();
            string now = _level.Describe(_door, _mechanisms);
            StateSnapshot snapshot = World.CreateSnapshot();
            World.CopyTo(snapshot);
            Level loaded = Create((navigator, ground) => World.Load(_schema, snapshot.ToJson(), navigator: navigator, physics: new(ground)));
            Assert.AreEqual(now, loaded.Describe(_door, _mechanisms));
            _level = loaded;
            if (now != seen[^1])
            {
                seen.Add(now);
            }
        }
        return string.Join("; ", seen);
    }

    private void Send(string position) => World.Request(_mechanisms.Move, new(_door, position));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheWayIsFreeFromTheBeginningOfOpeningToTheEndOfClosing(bool isPrepared)
    {
        if (isPrepared)
        {
            _floor = PreparedFloor;
            Start();
        }
        CreateDoor();
        Send("open");
        Assert.AreEqual("closed, no way; closed to open; open", Run(6));
        Send("closed");
        Assert.AreEqual("open; open to closed; closed, no way", Run(6));

        World.Leave(_door);
        World.Step();
        Assert.AreEqual("closed", _level.Describe(_door, _mechanisms));
        World.Return(_door);
        World.Step();
        Assert.AreEqual("closed, no way", _level.Describe(_door, _mechanisms));
        World.Remove(_door);
        World.Step();
        Assert.IsTrue(World.View.IsClear(Front, Behind));
    }

    [TestMethod]
    public void TheWayIsFreeWhileItIsHiddenInNobodysWayAndClosesOnWhoeverStandsInIt()
    {
        CreateDoor();
        World.Attach(new Attach(_door, new Hidden()) { IsLasting = true });
        Assert.AreEqual("closed, no way", Run(2));
        World.Attach(new Attach(_door, new Hidden { InTheWay = false }) { IsLasting = true });
        Assert.AreEqual("closed, no way; closed", Run(2));
        World.Leave(_door);
        Run(2);
        World.Attach(_door, new Show());
        Run(2);
        Assert.IsFalse(World.View.IsHidden(_door));
        World.Attach(new Attach(_door, new Hidden { InTheWay = false }) { IsLasting = true });
        Run(2);
        World.Return(_door);
        EntityId body = CreateBody(z: 0);
        Assert.AreEqual("closed", Run(2));

        World.Attach(_door, new Show());
        Assert.AreEqual("closed; closed, no way", Run(2));
        Assert.AreEqual(Vector3.Zero, World.View.GetPlace(body).Position with { Y = 0 });
        World.Attach(body, new MoveTo(new Walk(new NavigationPlace(new(0, 0, 3)), 2)));
        Run(30);
        Assert.AreEqual(3, World.View.GetPlace(body).Position.Z, 0.1f);
    }

    [TestMethod]
    public void ItWaitsForWhoeverStandsInItAndOpensAgainForWhoeverStepsIn()
    {
        CreateDoor(returnsAfter: 0.5f);
        // Beside the door, but not by the whole width of the body.
        EntityId body = CreateBody(z: 0.5f);
        Send("open");
        Assert.AreEqual("closed, no way; closed to open; open", Run(30));

        World.PutBodies([new BodyPlacement(body, new(new(0, 0, 0.7f)))]);
        Assert.AreEqual("open; open to closed", Run(2));
        World.PutBodies([new BodyPlacement(body, new(new(0, 0, 0)))]);
        Assert.AreEqual("open to closed; closed to open; open", Run(20));
        World.PutBodies([new BodyPlacement(body, new(new(0, 0, 3)))]);
        Assert.AreEqual("open; open to closed; closed, no way", Run(20));
    }

    [TestMethod]
    [DataRow(true, false, "open; open to closed; closed, no way", DisplayName = "crate")]
    [DataRow(true, true, "open", DisplayName = "crate with a person beside it")]
    [DataRow(false, false, "open", DisplayName = "crate that leaves the ground open")]
    public void ItClosesAroundACrateOnlyIfThatClosesTheGroundAndNobodyElseIsThere(bool closesGround, bool hasPerson, string expected)
    {
        CreateDoor();
        Send("open");
        Run(6);
        World.Create(new NewEntity { Body = new CylinderShape(0.4f, 1), Place = new(new(0, 0, 0)), Rules = [new Blocks { Ground = closesGround }] });
        if (hasPerson)
        {
            World.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new(new(2, 0, 0)) });
        }
        World.Step();
        Send("closed");
        Assert.AreEqual(expected, Run(6));

        Send("open");
        Run(6);
        Assert.AreEqual("open", _level.Describe(_door, _mechanisms));
        Assert.AreEqual(!closesGround, IsOpenAt(0, 0));
        Assert.IsTrue(IsOpenAt(-3, 0));
    }

    [TestMethod]
    public void ItClosesOnWhoeverIsInNobodysWayAndTheyWalkOutOnceTheyAreInTheWayAgain()
    {
        CreateDoor();
        Send("open");
        Run(6);
        EntityId body = CreateBody(z: 0);
        World.Attach(new Attach(body, new Hidden { InTheWay = false }) { IsLasting = true });
        World.Step();
        Send("closed");
        Assert.AreEqual("open; open to closed; closed, no way", Run(6));

        World.Attach(body, new Show());
        Assert.AreEqual("closed, no way", Run(2));
        World.Attach(body, new MoveTo(new Walk(new NavigationPlace(new(0, 0, 3)), 2)));
        Run(30);
        Assert.AreEqual(3, World.View.GetPlace(body).Position.Z, 0.1f);
    }

    [TestMethod]
    public void SentWhileItIsAwayItStandsOpenWhenItIsBackButClosesOnlyThenAndWaitsForWhoeverStandsInIt()
    {
        CreateDoor();
        EntityId body = CreateBody(z: 3);
        World.Leave(_door);
        World.Leave(body);
        Run(2);
        Send("open");
        Assert.AreEqual("closed; closed to open; open", Run(10));
        World.Return(_door);
        World.Return(body);
        Assert.AreEqual("open", Run(10));
        World.PutBodies([new BodyPlacement(body, new(new(0, 0, 0)))]);
        Run(1);

        World.Leave(_door);
        World.Leave(body);
        Run(2);
        Send("closed");
        Assert.AreEqual("open", Run(10));
        World.Return(body);
        World.Return(_door);
        Assert.AreEqual("open", Run(10));
        World.PutBodies([new BodyPlacement(body, new(new(0, 0, 3)))]);
        Assert.AreEqual("open; open to closed; closed, no way", Run(10));
    }

    [TestMethod]
    public void WhereItIsSentWhileSomebodyStandsInItIsNotForgottenWhenItWouldReturn()
    {
        _door = World.Create(new NewEntity
        {
            Volume = new Volume(VolumeShape.Box(new Vector3(10, 2, 0.4f)), new Vector3(0, 1, 0)),
            Rules = [new Mechanism(["closed", "open", "barred"], seconds: 0.3f, returnsAfter: 1), new Blocks(["closed", "barred"])],
        });
        EntityId body = CreateBody(z: 0);
        Send("open");
        Run(6);
        Send("barred");
        Run(20);
        World.PutBodies([new BodyPlacement(body, new(new(0, 0, 3)))]);
        Assert.AreEqual("open; open to barred; barred, no way", Run(6));
    }

    [TestMethod]
    public void ItClosesByItselfAlsoIfItWasSentBackWhileItWaited()
    {
        CreateDoor(returnsAfter: 0.5f);
        EntityId body = CreateBody(z: 0);
        Send("open");
        Run(15);
        Send("open");
        Run(2);
        World.PutBodies([new BodyPlacement(body, new(new(0, 0, 3)))]);
        Assert.AreEqual("open; open to closed; closed, no way", Run(20));
    }

    [TestMethod]
    public void ItDoesNotGoOnToAnotherClosedPositionOnSomebody()
    {
        _door = World.Create(new NewEntity
        {
            Volume = new Volume(VolumeShape.Box(new Vector3(10, 2, 0.4f)), new Vector3(0, 1, 0)),
            Rules = [new Mechanism(["open", "half", "closed"], seconds: 0.3f), new Blocks(["half", "closed"])],
        });
        World.Step();
        Send("half");
        Run(1);
        Send("closed");
        CreateBody(z: 0);
        Assert.AreEqual("open to half; half to open; open", Run(20));
    }

    [TestMethod]
    public void AnotherWorldOnTheSameGroundFindsNothingClosedByTheFirst()
    {
        CreateDoor();
        DotRecastNavigator navigator = _level.Navigator;
        Assert.IsFalse(World.View.IsClear(Front, Behind));

        World other = new(_schema, ticksPerSecond: 10, seed: 1, navigator: navigator, physics: new(_level.Ground));
        _level = _level with { World = other };
        World.Step();
        Assert.IsTrue(World.View.IsClear(Front, Behind));
        Assert.IsTrue(navigator.IsClear(_level.Walker, [new(Front with { Y = 0 }), new(Behind with { Y = 0 })]));
    }

    [TestMethod]
    public void AnOrderOfAPlayerUsesTheThingOnceAndSaysThatItWasLocked()
    {
        CreateDoor(usable: new Usable());
        EntityId body = CreateBody(z: -4);
        World.Step();
        using PlayerOrders orders = new();
        orders.Begin(World);
        OrderReply Click() => orders.Give(_usables.UseOrder, body, new UseThingOrder(_door, 2));
        OrderEntry Wait(long number)
        {
            for (int step = 0; step < 30; step++)
            {
                World.Step();
                World.Events.Deliver();
            }
            Assert.IsTrue(orders.TryFind(number, out OrderEntry entry));
            return entry;
        }

        long opens = Click().Number;
        World.Step();
        Assert.AreEqual((opens, true), (Click().Number, Click().IsRepeated));
        OrderEntry entry = Wait(opens);
        Assert.AreEqual((_door, "open", EndReason.Finished), (entry.Note.Target, entry.Note.What.Value, entry.End));
        Assert.AreEqual("open", _level.Describe(_door, _mechanisms));

        World.Request(_usables.Lock, new SetLock(_door, true));
        World.Step();
        OrderReply closes = Click();
        Assert.IsNull(closes.Refusal);
        entry = Wait(closes.Number);
        Assert.AreEqual(("closed", EndReason.Failed, "things:locked"), (entry.Note.What.Value, entry.End, entry.WhyKind.Value));

        World.Remove(_door);
        World.Step();
        Assert.AreEqual(Refusal.Gone.Kind, Click().Refusal?.Kind);
    }

    private void Order(EntityId who, string? position, float speed = 2) => World.Attach(who, new Boss(_door, position, speed));

    [TestMethod]
    public void WhoeverUsesItWalksUpAndTheLaterOneFindsItDone()
    {
        CreateDoor(usable: new Usable { Reach = 0.5f, Seconds = 0.3f });
        World.Attach(World.Entity, new Listens());
        EntityId first = CreateBody(z: -2);
        EntityId second = CreateBody(z: -4);
        Order(first, "open");
        Order(second, "open");

        Assert.AreEqual("closed, no way; closed to open; open", Run(40));
        Assert.AreEqual("used 1, Finished, Finished", string.Join(", ", _told));
        float place = World.View.GetPlace(first).Position.Z;
        Assert.IsTrue(place is < -0.6f and > -1.2f, $"{place}");
        Assert.AreEqual(0, World.View.GetFacing(first), 0.5f);
    }

    [TestMethod]
    [DataRow(null, false, false, DisplayName = "On closed ground")]
    [DataRow(null, true, false, DisplayName = "On closed ground, behind a wall")]
    [DataRow(null, true, true, DisplayName = "On closed ground, from a place that it names")]
    [DataRow(-0.9f, false, false, DisplayName = "Above other ground")]
    [DataRow(0.9f, false, false, DisplayName = "Below other ground")]
    public void AWideThingThatNobodyCanStandUnderIsUsedFromItsEdge(float? otherGround, bool hasWall, bool hasStands)
    {
        List<Vector3> vertices = [];
        AddGround(-15, -15, 15, otherGround is null ? 15 : -4.5f, 0);
        if (otherGround is { } height)
        {
            AddGround(-15, 4.5f, 15, 15, 0);
            AddGround(-15, -4.5f, -4.5f, 4.5f, 0);
            AddGround(4.5f, -4.5f, 15, 4.5f, 0);
            AddGround(-4.5f, -4.5f, 4.5f, 4.5f, height);
        }
        _floor = NavigationMesh.Build(
            new()
            {
                Vertices = vertices,
                Triangles = [.. Enumerable.Range(0, vertices.Count / 4).SelectMany(static index => (int[])[0, 1, 2, 0, 2, 3], static (index, corner) => (4 * index) + corner)],
                TriangleLayers = [.. Enumerable.Repeat(1u, vertices.Count / 2)],
            },
            new NavigationMeshSettings());
        Start();
        if (otherGround is null)
        {
            _level.Navigator.SetObstacle(1, new(new(0, 1, 0), new(9, 2, 9), 0));
        }
        if (hasWall)
        {
            _level.Navigator.SetObstacle(2, new(new(0, 1, -6.4f), new(14, 2, 0.4f), 0));
            _level.Ground.Set(99, new BoxShape(new(14, 4, 0.4f), Quaternion.Identity), new(0, 2, -6.4f));
        }
        _door = World.Create(new NewEntity
        {
            Volume = new Volume(VolumeShape.Box(new Vector3(10, 1, 10)), new Vector3(0, 0.5f, 0)),
            Rules = [new Usable { Reach = 2, Stands = hasStands ? [new(6, 0, 0)] : [] }],
        });
        World.Attach(World.Entity, new Listens());
        EntityId user = CreateBody(z: -12);
        World.Step();
        Order(user, null, speed: 4);
        for (int step = 0; step < 100; step++)
        {
            World.Step();
        }

        Assert.AreEqual("used 1, Finished", string.Join(", ", _told));
        Vector3 place = World.View.GetPlace(user).Position;
        Assert.AreEqual(0, place.Y, 0.2f);
        Assert.IsTrue(Math.Max(Math.Abs(place.X), Math.Abs(place.Z)) is > 4.8f and < 7.5f && !(hasWall && place.Z < -6), $"{place}");

        void AddGround(float x, float z, float toX, float toZ, float y) => vertices.AddRange([new(x, y, z), new(x, y, toZ), new(toX, y, toZ), new(toX, y, z)]);
    }

    private Condition Read(string condition)
    {
        JsonSerializerOptions options = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };
        foreach (JsonConverter converter in _names.CreateConverters())
        {
            options.Converters.Add(converter);
        }
        return JsonSerializer.Deserialize<Condition>($"\"{condition}\"", options)!;
    }

    [TestMethod]
    [DataRow(1, "Failed ore:stuck")]
    [DataRow(0, "Failed")]
    public void WhoeverIsStuckBeforeAThingThatNobodyCanUseAnyMoreHearsThat(int hasKey, string told)
    {
        World.SetFact(new SetFact(_names["has_key"], 1));
        CreateDoor(usable: new Usable { Stands = [new(0, 0, -2)], While = Read("has_key") });
        Order(CreateBody(z: -4.4f), "open");
        Run(2);

        CreateBody(z: -2);
        World.SetFact(new SetFact(_names["has_key"], hasKey));
        for (int step = 0; step < 150 && _told.Count == 0; step++)
        {
            Run(1);
        }
        Run(10);

        Assert.AreEqual(told, _told.Single());
    }

    [TestMethod]
    public void WhatIsMissingIsToldAndOneWithTheKeyUnlocksItForGood()
    {
        Condition hasKey = Read("has_key");
        CreateDoor(usable: new Usable { StartsLocked = true, Needs = [new UseNeed(hasKey, new("needs-key"))] });
        World.Attach(World.Entity, new Listens());
        EntityId user = CreateBody(z: -1);
        Order(user, "open");
        Assert.AreEqual("closed, no way", Run(10));

        World.SetFact(new SetFact(_names["has_key"], 1));
        Order(user, "open");
        Run(20);
        World.SetFact(new SetFact(_names["has_key"], 0));
        Order(user, "closed");
        Run(20);
        World.Request(_usables.Lock, new SetLock(_door, true));
        Order(user, "open");
        Assert.AreEqual("closed, no way", Run(20));
        Assert.AreEqual(
            "refused needs-key, Failed needs-key, used 1, Finished, used 2, Finished, refused needs-key, Failed needs-key",
            string.Join(", ", _told));
    }

    [TestMethod]
    public void ThingCanBeRemovedAtAnyMomentOfItsUse()
    {
        for (int steps = 1; steps < 15; steps++)
        {
            CreateDoor(usable: new Usable { Reach = 0.5f, Seconds = 0.3f });
            EntityId user = CreateBody(z: -1.3f);
            Order(user, "open");
            for (int step = 0; step < steps; step++)
            {
                World.Step();
            }
            World.Remove(_door);
            World.Step();
            World.Remove(user);
            World.Step();
        }
    }

    [TestMethod]
    public void WhatCanNoLongerBeUsedEndsTheOrderOnTheWay()
    {
        CreateDoor(returnsAfter: 0.2f, usable: new Usable { Times = 1 });
        EntityId first = CreateBody(z: -1);
        EntityId second = CreateBody(z: -4);
        Order(second, "closed", speed: 0.1f);
        Order(first, "open");
        Run(5);
        Order(second, "open", speed: 0.1f);
        Run(5);
        Assert.AreEqual("Finished, Finished, not begun: things:used-up", string.Join(", ", _told));
    }

    [TestMethod]
    public void ItIsNotClosedByHandOnSomebody()
    {
        CreateDoor(usable: new Usable());
        World.Attach(World.Entity, new Listens());
        EntityId user = CreateBody(z: -1);
        CreateBody(z: 0.2f);
        Send("open");
        Run(10);
        Order(user, "closed");
        Assert.AreEqual("open", Run(10));
        Assert.AreEqual("refused things:in-the-way, Failed things:in-the-way", string.Join(", ", _told));
    }

    [TestMethod]
    public void WhoeverStandsInSmokeOpensTheChestBesideThem()
    {
        CreateChest(new Usable());
        EntityId user = CreateBody(z: -1);
        _level.Ground.Set(99, new BoxShape(new(8, 3, 8), Quaternion.Identity), new(0, 1.5f, 0), stops: SolidFor.Sight);
        World.Attach(user, new Use(_door, "open", 2));
        for (int step = 0; step < 20; step++)
        {
            World.Step();
        }
        Assert.IsTrue(_mechanisms.TryGet(World.View, _door, out MechanismStatus status));
        Assert.AreEqual("open", status.Position);
    }

    [TestMethod]
    public void AChestThatClosesTheGroundIsUsedAsAnyOtherAndStaysWhereItIsPut()
    {
        CreateChest(new Usable { Reach = 0.3f }, new Blocks());
        Assert.IsFalse(IsOpenAt(0, 0));
        World.PutBodies([new BodyPlacement(_door, new(default(Vector3)), 0.4f)], within: 2);
        EntityId user = CreateBody(z: 4);
        Order(user, "open");
        Assert.AreEqual("closed; closed to open; open", Run(40));

        Assert.AreEqual(Vector3.Zero, PlaceOf(_door));
        Assert.AreEqual(1, PlaceOf(user).Z, 0.35f);
        Assert.IsFalse(IsOpenAt(0, 0));
    }

    [TestMethod]
    public void WhoeverStandsCloseBesideAChestThatReturnsAndClosesTheGroundWalksAway()
    {
        CreateChest(new Blocks { Size = new(3, 1, 1) });
        Assert.IsFalse(IsOpenAt(1.6f, 0));
        World.Leave(_door);
        EntityId body = CreateBody(z: 0.7f);
        Run(1);
        Assert.IsTrue(IsOpenAt(0, 0));

        World.Return(_door);
        Run(1);
        Assert.AreEqual((Vector3.Zero, false), (PlaceOf(_door), IsOpenAt(0, 0.7f)));
        World.Attach(body, new MoveTo(new Walk(new NavigationPlace(new(0, 0, -4)), 2)));
        Run(60);
        Assert.AreEqual(-4, PlaceOf(body).Z, 0.1f);

        World.Remove(_door);
        World.PutBodies([new BodyPlacement(body, new(default(Vector3)))], within: 2);
        World.Step();
        Assert.AreEqual(Vector3.Zero, PlaceOf(body), "the ground is open in the same step");
    }

    [TestMethod]
    public void TheGroundIsOpenWhileAChestIsInTheAirOrWalksAndClosedWhereItComesToRest()
    {
        CreateChest(new Blocks());
        World.Attach(_door, new Fling(direction: 0, distance: 2, seconds: 0.5f));
        Run(2);
        Assert.IsTrue(IsOpenAt(0, 0));
        Run(8);
        Assert.AreEqual(2, PlaceOf(_door).Z, 0.1f);
        Assert.AreEqual((true, false), (IsOpenAt(0, 0), IsOpenAt(0, 2)));

        World.ThrowsOnRuleError = false;
        World.Attach(_door, new MoveTo(new Walk(new NavigationPlace(new(0, 0, -2)), 2)));
        List<RuleError> errors = [];
        for (int step = 0; step < 10; step++)
        {
            World.Step();
            errors.AddRange(World.Errors);
        }
        Assert.IsTrue(IsOpenAt(0, 2));
        Assert.Contains("it walks", Assert.ContainsSingle(errors).Exception.Message);
        World.ThrowsOnRuleError = true;
        for (int step = 0; step < 30; step++)
        {
            World.Step();
        }
        Assert.AreEqual((true, false), (IsOpenAt(0, 2), IsOpenAt(0, -2)));
    }

    // Its hitbox stands behind its box, so whoever looks at it from the front looks through the box.
    [TestMethod]
    public void AChestHidesWhatIsBehindItButNotItselfNorAnythingFromWhoeverStandsInItsBox()
    {
        _door = World.Create(new NewEntity
        {
            Body = new CylinderShape(0.4f, 0.8f),
            Hitbox = new Hitbox(0.2f, 0.5f) { Offset = new BodyOffset { Ahead = 1.5f, Up = 0.7f } },
            Place = new(new(0, 0, 0)),
            Rules = [new Blocks { Sight = true, Size = new(2, 2, 1) }],
        });
        (EntityId front, EntityId inside, EntityId behind) = (CreateBody(z: -3), CreateBody(z: 0.1f), CreateBody(z: 3));
        World.Attach(front, new Watches(_door, behind));
        World.Step();

        Assert.IsFalse(World.View.IsClear(front, behind, SolidFor.Sight));
        Assert.IsTrue(World.View.IsClear(front, behind, SolidFor.Shots));
        Assert.IsTrue(World.View.IsClear(front, _door, SolidFor.Sight));
        Assert.IsTrue(World.View.IsClear(inside, behind, SolidFor.Sight));

        World.Remove(_door);
        World.Step();
        Assert.AreEqual("sees True", Assert.ContainsSingle(_told), "in the same step");
    }

    [TestMethod]
    public void WhoeverStandsInSmokeSeesNothing()
    {
        World.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new Vector3(2, 2, 1)), new Vector3(0, 1, 0)), Rules = [new Blocks { Ground = false, Shots = false }] });
        (EntityId inside, EntityId behind) = (CreateBody(z: 0), CreateBody(z: 3));
        World.Step();
        Assert.IsFalse(World.View.IsClear(inside, behind, SolidFor.Sight));
    }

    [TestMethod]
    public void TwoCratesThatFillACorridorAreWalkedAround()
    {
        // A corridor 2 m wide, and another one beyond a block of 2 m by 6 m.
        Vector3[] corners = [new(-1, 0, -5), new(5, 0, -3), new(-1, 0, 3), new(5, 0, 5), new(-1, 0, -3), new(1, 0, 3), new(3, 0, -3), new(5, 0, 3)];
        _floor = NavigationMesh.Build(
            new()
            {
                Vertices = [.. corners.Chunk(2).SelectMany(static two => (Vector3[])[two[0], new(two[0].X, 0, two[1].Z), two[1], new(two[1].X, 0, two[0].Z)])],
                Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7, 8, 9, 10, 8, 10, 11, 12, 13, 14, 12, 14, 15],
                TriangleLayers = [1, 1, 1, 1, 1, 1, 1, 1],
            },
            new NavigationMeshSettings());
        Start();
        foreach (float x in (float[])[-0.5f, 0.5f])
        {
            World.Create(new NewEntity { Body = new CylinderShape(0.5f, 1), Place = new(new(x, 0, 0)), Rules = [new Blocks()] });
        }
        EntityId body = CreateBody(z: -4);
        World.Step();
        World.Attach(body, new MoveTo(new Walk(new NavigationPlace(new(0, 0, 4)), 2)));
        float farthest = 0;
        for (int step = 0; step < 100; step++)
        {
            World.Step();
            farthest = Math.Max(farthest, PlaceOf(body).X);
        }
        Assert.AreEqual(4, PlaceOf(body).Z, 0.1f);
        Assert.IsGreaterThan(3, farthest);
    }

    [TestMethod]
    public void OnlyOneChoosesFromAChestAndItClosesWhenTheyGo()
    {
        CreateChest(new Usable { StaysWithUser = true });
        EntityId first = CreateBody(z: -1);
        EntityId second = CreateBody(z: 1.2f);
        Order(first, "open");
        Assert.AreEqual("closed; closed to open; open", Run(20));
        Assert.IsTrue(Usables.TryGetUser(World.View, _door, out EntityId user));
        Assert.AreEqual(first, user);

        Order(second, "open");
        Run(5);
        World.PutBodies([new BodyPlacement(first, new(new(0, 0, -4)))]);
        Assert.AreEqual("open; open to closed; closed", Run(20));
        Order(second, "open");
        Run(20);
        World.Attach(second, new MoveTo(new Walk(new NavigationPlace(new(0, 0, 4)), 2)));
        Assert.AreEqual("open; open to closed; closed", Run(20));
        Assert.AreEqual("Failed things:in-use, Finished, Replaced", string.Join(", ", _told));
    }

    [TestMethod]
    public void WhatFallsOutLiesBesideWhatIsThereAlready()
    {
        CreateChest(new Usable { Times = 1 }, new Spills("open"));
        for (int item = 0; item < 5; item++)
        {
            World.Create(new NewEntity { Item = new NewItem(_door) });
        }
        // So much that nothing is free near the chest.
        int laid = 0;
        for (float x = -1.5f; x <= 1.5f; x += 0.25f)
        {
            for (float z = -1.5f; z <= 1.5f; z += 0.25f)
            {
                World.Create(new NewEntity { Item = new NewItem(new NavigationPlace(new(x, 0, z))) });
                laid++;
            }
        }
        Order(CreateBody(z: -1.3f), "open");
        Run(20);

        List<EntityId> found = [];
        World.View.FindHeld(_door, found);
        Assert.IsEmpty(found);
        World.View.FindItemsNear(default, 4, found);
        Assert.HasCount(laid + 5, found);
        Vector3[] places = [.. found.Select(item => World.View.TryGetGround(item, out NavigationPlace place) ? place.Position : default)];
        float least = places.SelectMany((one, index) => places.Skip(index + 1).Select(other => Vector3.Distance(one, other))).Min();
        Assert.IsGreaterThan(0.19f, least);
    }

    [TestMethod]
    public void WhatStaysInAChestDoesNotKeepTheRestFromFallingOut()
    {
        CreateChest(new Usable { Times = 1 }, new Spills("open"));
        EntityId bound = World.Create(new NewEntity { Item = new NewItem(_door), Rules = [new Stays()] });
        World.Create(new NewEntity { Item = new NewItem(_door) });
        World.Create(new NewEntity { Item = new NewItem(_door) });
        Order(CreateBody(z: -1.3f), "open");
        Run(20);

        List<EntityId> found = [];
        World.View.FindHeld(_door, found);
        Assert.AreEqual(bound, Assert.ContainsSingle(found));
    }

    [TestMethod]
    public void WhatFallsOutIsToldForWhoeverOpenedIt()
    {
        CreateChest(new Usable(), new Spills("open"), new Listens());
        World.Create(new NewEntity { Item = new NewItem(_door), Rules = [new Stays()] });
        EntityId falls = World.Create(new NewEntity { Item = new NewItem(_door) });
        EntityId user = CreateBody(z: -1.3f);

        Order(user, "open");
        Run(20);
        World.Request(_mechanisms.Move, new(_door, "closed"));
        Run(5);
        EntityId later = World.Create(new NewEntity { Item = new NewItem(_door) });
        // As a trigger does.
        World.Request(_mechanisms.Move, new(_door, "open"));
        Run(5);
        World.Request(_mechanisms.Move, new(_door, "closed"));
        Run(5);
        // Only what stays is in it now.
        World.Request(_mechanisms.Move, new(_door, "open"));
        Run(5);

        Assert.AreSequenceEqual(["Finished", $"{user} {falls}", $"{default(EntityId)} {later}"], _told);
    }

    [TestMethod]
    public void FountainIsReadyAgainAfterItsCooldownUntilItIsUsedUp()
    {
        _door = World.Create(new NewEntity
        {
            Body = new CylinderShape(0.5f, 0.8f),
            Place = new(new(0, 0, 0)),
            Rules = [new Usable { Cooldown = 2, Times = 2 }, new Hurries()],
        });
        World.Attach(World.Entity, new Listens());
        EntityId first = CreateBody(z: -1);
        EntityId second = CreateBody(z: -4);
        World.Request(_usables.Use, new UseThing(first, _door, null));
        World.Request(_usables.Use, new UseThing(second, _door, null));
        World.Step();
        Assert.IsTrue(Cooldowns.TryGet(World.View, _door, Usables.UseCooldown, out CooldownLeft left));
        Assert.AreEqual(1, left.Of);

        World.Leave(_door);
        for (int step = 0; step < 11; step++)
        {
            World.Step();
        }
        World.Return(_door);
        World.Step();
        Order(second, null, speed: 0.1f);
        World.Step();
        Order(first, null);
        for (int step = 0; step < 10; step++)
        {
            World.Step();
        }
        Assert.AreEqual("used 1, used 2, Finished, Failed things:used-up", string.Join(", ", _told));
    }
}
