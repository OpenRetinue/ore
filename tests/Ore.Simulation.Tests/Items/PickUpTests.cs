// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Numerics;
using System.Text.Json;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Items;

[TestClass]
public sealed class PickUpTests
{
    // A limit by number.
    private sealed class Room(int most) : ItemRoom
    {
        private readonly int _most = most;

        protected internal override Refusal? Find(in RoomChange change, ItemPlacing placing)
        {
            int count = 0;
            foreach (HeldItem held in change.After)
            {
                count += held.Count;
            }
            return count > _most ? new Refusal("it is full") : null;
        }
    }

    // Nobody but one may move it.
    private sealed record Stays(EntityId For = default) : RuleParameters;

    private sealed class StaysRule : Rule<Stays>, IRefuse<MoveItems>
    {
        protected internal override SleepReasons GetStaysAwakeWhile(Stays parameters) => SleepReasons.NotInUse;

        public Refusal? Refuse(RuleAnswer rule, in MoveItems request, Role role) =>
            request.By != default && request.By == Parameters(rule).For ? null : new("it belongs here") { Kind = new("test:stays") };
    }

    private sealed record Hears : RuleParameters;

    private sealed class HearsRule(List<string> told) : Rule<Hears>, IReactTo<HandingOver>, IReactTo<HandedOver>, IReactTo<HandOverRefused>
    {
        private readonly List<string> _told = told;

        protected internal override Lifetime? GetLifetime(Hears parameters) => Lifetime.UntilRemoved;

        public void React(RuleContext rule, in HandingOver happened) => _told.Add($"{rule.Owner} hears of the hand");

        public void React(RuleContext rule, in HandedOver happened) => _told.Add($"{rule.Owner} hears of {happened.Count}, {happened.Stayed} stayed");

        public void React(RuleContext rule, in HandOverRefused happened) => _told.Add($"{rule.Owner} hears {happened.Why.Kind}");
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed record Stands : RuleParameters;

    private sealed class StandsRule : Rule<Stands>, IBlock
    {
        protected internal override Lifetime? GetLifetime(Stands parameters) => Lifetime.UntilRemoved;

        public Blocking GetBlocking(RuleAnswer rule) => Blocking.Ground;
    }

    // Hides what lies behind it, and lets everybody through.
    private sealed class Curtain(float z, SolidFor stops = SolidFor.Everything) : ISolidGround
    {
        private readonly float _z = z;
        private readonly SolidFor _stops = stops;

        public bool TryFindGround(Vector3 point, float reach, out GroundHit ground)
        {
            ground = default;
            return false;
        }

        public bool IsClear(Vector3 start, Vector3 target) => start.Z < _z == target.Z < _z;

        public bool IsClear(Vector3 start, Vector3 target, SolidFor what) => (what & _stops) == SolidFor.None || IsClear(start, target);

        public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit)
        {
            hit = default;
            return false;
        }
    }

    private const float Reach = 1;

    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices = [new(-12, 0, -12), new(-12, 0, 12), new(12, 0, 12), new(12, 0, -12)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1, 1],
        },
        new NavigationMeshSettings());

    private readonly List<string> _told = [];
    private readonly HashSet<EntityId> _bodies = [];
    private readonly RuleSchema _schema;
    private readonly Life _life;
    private World _world;
    private int _room = 99;
    private float? _reach;
    private WorldPhysics? _physics;

    public PickUpTests()
    {
        RuleSchemaBuilder rules = new();
        rules.AddItems(new ItemOptions { RoomOf = (_, _) => new Room(_room) });
        rules.FindMostInPile = (_, item) => _bodies.Contains(item) ? 1 : 20;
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
            AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddPickingUp(new PickUpOptions { Orders = orders, ReachMeters = Reach, GetReach = (_, _) => _reach, Seconds = 0.5f });
        rules.AddHandingOver(new HandOverOptions { Orders = orders, ReachMeters = Reach, Seconds = 0.5f });
        rules.AddVolumes(new VolumeOptions());
        _life = rules.AddLife(new Hundred());
        rules.AddRule("stays", 1, new StaysRule());
        rules.AddRule("stands", 1, new StandsRule());
        rules.AddRule("hears", 1, new HearsRule(_told));
        _schema = rules.Build(new ContentReader());
        _world = Listen(new World(_schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(Floor)));
    }

    private World Listen(World world)
    {
        world.ThrowsOnRuleError = true;
        world.Events.Listen<PickingUp>(told => _told.Add($"{told.Event.Who} closes the hand"));
        world.Events.Listen<PickedUp>(told => _told.Add($"{told.Event.Who} has {told.Event.Count}, {told.Event.Stayed} stayed"));
        world.Events.Listen<PickUpRefused>(told => _told.Add($"{told.Event.Who} refused {told.Event.Why.Kind}"));
        return world;
    }

    // Each step goes on in a world that a save was loaded into.
    private void Run(int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            _world.Step();
            _world.Events.Deliver();
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            ArrayBufferWriter<byte> save = new();
            using (Utf8JsonWriter writer = new(save))
            {
                snapshot.Write(writer);
            }
            _world = Listen(World.Load(_schema, save.WrittenSpan, navigator: new DotRecastNavigator(Floor), physics: _physics));
        }
    }

    private EntityId CreateBody(float z)
    {
        EntityId body = _world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new(new(0, 0, z)) });
        _bodies.Add(body);
        return body;
    }

    private EntityId Lay(int count, params RuleParameters[] rules) =>
        _world.Create(new NewEntity { Item = new NewItem(new NavigationPlace(Vector3.Zero)) { Count = count }, Rules = rules });

    [TestMethod]
    [DataRow(null)]
    [DataRow(2.5f)]
    public void TheyWalkUpTurnAndTakeWhatFindsRoomIntoTheirPiles(float? reach)
    {
        _reach = reach;
        _room = 10;
        EntityId who = CreateBody(z: 4);
        EntityId had = _world.Create(new NewEntity { Item = new NewItem(who) { Count = 3 } });
        EntityId pile = Lay(12);
        _world.Step();
        Assert.AreEqual(7, _world.View.CountThatFits(pile, who));

        _world.Attach(who, new PickUp(pile, 2));
        Run(5);
        Assert.AreEqual("", string.Join("; ", _told));
        Run(45);

        Assert.AreEqual(string.Join("; ", new[] { $"{who} closes the hand", $"{who} has 7, 5 stayed" }), string.Join("; ", _told));
        Assert.AreEqual((10, 5), (_world.View.GetCount(had), _world.View.GetCount(pile)));
        Assert.AreEqual(reach ?? Reach, _world.View.GetPlace(who).Position.Z, 0.25f);
        Assert.AreEqual(MathF.PI, MathF.Abs(_world.View.GetFacing(who)), 0.1f);
    }

    [TestMethod]
    public void AnOrderOfAPlayerPicksUpAndGivesAway()
    {
        EntityId who = CreateBody(z: 1.5f);
        EntityId friend = CreateBody(z: -3);
        EntityId item = Lay(3);
        _world.Step();
        using PlayerOrders orders = new();
        orders.Begin(_world);

        long number = orders.Give(ItemOrders.PickUp, who, new PickUpOrder(item, 2)).Number;
        for (int step = 0; step < 40; step++)
        {
            _world.Step();
            _world.Events.Deliver();
        }
        Assert.IsTrue(orders.TryFind(number, out OrderEntry entry));
        Assert.AreEqual((item, EndReason.Finished), (entry.Note.Target, entry.End));

        MoveItems gives = new([new ItemMove(item, who, friend)]);
        number = orders.Give(ItemOrders.Move, who, gives).Number;
        Assert.IsTrue(_world.View.TryGetHolder(item, out EntityId holder));
        Assert.AreEqual(friend, holder);
        Assert.IsTrue(orders.TryFind(number, out entry));
        Assert.EndsWith($" items:move at {item} for {friend}: taken", entry.ToString());
        Assert.AreEqual(ItemRefusals.Elsewhere, orders.Give(ItemOrders.Move, who, gives).Refusal?.Kind);
    }

    [TestMethod]
    public void TheSlowerOneStopsAsSoonAsSomebodyElseHasIt()
    {
        EntityId first = CreateBody(z: 1.5f);
        EntityId second = CreateBody(z: -9);
        EntityId item = Lay(1);
        _world.Step();

        _world.Attach(first, new PickUp(item, 2));
        _world.Attach(second, new PickUp(item, 1));
        Run(40);

        Assert.AreEqual(string.Join("; ", new[] { $"{first} closes the hand", $"{first} has 1, 0 stayed", $"{second} refused ore:elsewhere" }), string.Join("; ", _told));
        Assert.IsLessThan(-5, _world.View.GetPlace(second).Position.Z);
    }

    [TestMethod]
    public void WithoutRoomTheyDoNotSetOutAndFullOnArrivalTheyTakeNothing()
    {
        EntityId who = CreateBody(z: 3);
        EntityId item = Lay(1);
        _world.Step();
        _room = 0;
        _world.Attach(who, new PickUp(item, 2));
        Run(5);
        Assert.AreEqual(3, _world.View.GetPlace(who).Position.Z);

        _room = 1;
        _world.Attach(who, new PickUp(item, 2));
        Run(3);
        _room = 0;
        Run(30);

        Assert.AreEqual(string.Join("; ", new[] { $"{who} refused ore:no-room", $"{who} refused ore:no-room" }), string.Join("; ", _told));
        Assert.IsTrue(_world.View.TryGetGround(item, out _));
    }

    [TestMethod]
    public void AnotherOrderBeforeTheHandHasClosedLeavesItThere()
    {
        EntityId who = CreateBody(z: 0.8f);
        EntityId item = Lay(1);
        _world.Step();
        _world.Attach(who, new PickUp(item, 2));
        while (_told.Count == 0)
        {
            Run(1);
        }
        // They had their back to it.
        Assert.AreEqual(MathF.PI, MathF.Abs(_world.View.GetFacing(who)), 0.1f);
        Run(2);

        _world.Attach(who, new MoveTo(new Walk([new(new(0, 0, 3))], 2)));
        Run(30);

        Assert.AreEqual(string.Join("; ", new[] { $"{who} closes the hand" }), string.Join("; ", _told));
        Assert.IsTrue(_world.View.TryGetGround(item, out _));
    }

    [TestMethod]
    public void APileThatGoesIntoAnotherIsTakenFromTheGroundAndAPartOfItIsNot()
    {
        EntityId who = CreateBody(z: 3);
        EntityId had = _world.Create(new NewEntity { Item = new NewItem(who) { Count = 3 } });
        EntityId pile = Lay(4);
        _world.Step();

        _world.MoveItems(new([new ItemMove(pile, default, who) { Joins = true, Count = 1 }]));
        _world.Step();
        Assert.IsEmpty(_world.GroundChanges);

        _world.MoveItems(new([new ItemMove(pile, default, who) { Joins = true }]));
        _world.Step();
        Assert.AreEqual(new GroundChange(pile, GroundChangeKind.Taken, null, 0, who), _world.GroundChanges.Single());

        _world.MoveItems(new([new ItemMove(had, who, default) { Place = new(Vector3.Zero), Count = 2 }]));
        _world.Step();
        Assert.AreEqual((GroundChangeKind.LaidDown, who), (_world.GroundChanges.Single().Kind, _world.GroundChanges.Single().Who));
    }

    [TestMethod]
    public void WhatVanishesOnTheWayEndsTheOrder()
    {
        EntityId who = CreateBody(z: 9);
        EntityId item = Lay(1);
        _world.Step();
        _world.Attach(who, new PickUp(item, 2));
        Run(3);

        _world.Remove(item);
        Run(2);

        Assert.AreEqual($"{who} refused {Refusal.Gone.Kind}", string.Join("; ", _told));
    }

    [TestMethod]
    [DataRow(SolidFor.Everything, false, DisplayName = "wall")]
    [DataRow(SolidFor.Shots, false, DisplayName = "glass")]
    [DataRow(SolidFor.Sight, true, DisplayName = "smoke")]
    public void NothingIsTakenThroughAWall(SolidFor stops, bool isTakenFromThere)
    {
        _physics = new(new Curtain(0.6f, stops));
        EntityId who = CreateBody(z: 0.9f);
        EntityId item = Lay(1);
        Run(1);

        _world.Attach(who, new PickUp(item, 2));
        Run(40);

        Assert.IsTrue(_world.View.TryGetHolder(item, out _));
        Assert.AreEqual(isTakenFromThere, _world.View.GetPlace(who).Position.Z > 0.6f);
    }

    [TestMethod]
    public void WhatIsPutElsewhereIsFollowed()
    {
        EntityId who = CreateBody(z: 3);
        EntityId item = Lay(1);
        _world.Step();
        _world.Attach(who, new PickUp(item, 2));
        Run(3);

        _world.MoveItems(new([new ItemMove(item, default, default) { Place = new(new(0, 0, 8)) }]));
        Run(50);

        Assert.IsTrue(_world.View.TryGetHolder(item, out EntityId holder) && holder == who);
        Assert.AreEqual(7, _world.View.GetPlace(who).Position.Z, 0.25f);
    }

    [TestMethod]
    public void ARuleOfTheItemKeepsItFromAnOrderAndFromAnyOtherMove()
    {
        EntityId who = CreateBody(z: 3);
        EntityId item = Lay(1, new Stays());
        _world.Step();

        _world.Attach(who, new PickUp(item, 2));
        Run(2);

        Assert.AreEqual(string.Join("; ", new[] { $"{who} refused test:stays" }), string.Join("; ", _told));
        Assert.AreEqual("test:stays", _world.View.Check(new MoveItems([new ItemMove(item, default, who)]))?.Kind.ToString());
        Assert.AreEqual(0, _world.View.CountThatFits(item, who));

        EntityId allowed = Lay(1, new Stays(For: who));
        _world.Attach(who, new PickUp(allowed, 2));
        Run(40);
        Assert.IsTrue(_world.View.TryGetHolder(allowed, out _));
    }


    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnItemIsGivenOnlyOnceTheyHaveWalkedUpAndStaysIfTheyAreToldToGoElsewhere(bool isBrokenOff)
    {
        EntityId who = CreateBody(z: 5);
        EntityId friend = CreateBody(z: -5);
        EntityId sword = _world.Create(new NewEntity { Item = new NewItem(who, SlotSet.Of(0)) });
        _world.Attach(friend, new Hears());
        _world.Step();

        _world.Attach(who, new HandOver(sword, friend, 2));
        Run(20);
        Assert.IsTrue(_world.View.TryGetHolder(sword, out EntityId holder) && holder == who);
        Assert.AreEqual(SlotSet.Of(0), _world.View.GetSlots(sword));
        if (isBrokenOff)
        {
            _world.Attach(who, new MoveTo(new Walk([new(new(0, 0, 5))], 2)));
        }
        Run(40);

        Assert.AreEqual(isBrokenOff ? who : friend, _world.View.TryGetHolder(sword, out holder) ? holder : default);
        Assert.AreEqual(isBrokenOff ? "" : $"{friend} hears of the hand; {friend} hears of 1, 0 stayed", string.Join("; ", _told));
        // A meter between their sides, each 0.4 from its middle.
        Assert.AreEqual(isBrokenOff ? 5 : -3.2f, _world.View.GetPlace(who).Position.Z, 0.35f);
    }

    [TestMethod]
    public void APartGoesToSomebodyWhoWalksOnAndAsManyAsFindRoom()
    {
        EntityId who = CreateBody(z: 1);
        EntityId friend = CreateBody(z: -2);
        EntityId pile = _world.Create(new NewEntity { Item = new NewItem(who) { Count = 7 } });
        EntityId had = _world.Create(new NewEntity { Item = new NewItem(friend) { Count = 3 } });
        _world.Attach(who, new Hears());
        _world.Step();

        _world.Attach(friend, new MoveTo(new Walk([new(new(0, 0, -9))], 1.5f)));
        _world.Attach(who, new HandOver(pile, friend, 3) { Count = 5 });
        Run(3);
        _room = 7;
        Run(80);

        Assert.AreEqual($"{who} hears of 4, 3 stayed", _told[^1]);
        Assert.AreEqual((3, 7), (_world.View.GetCount(pile), _world.View.GetCount(had)));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "volume")]
    [DataRow(true, DisplayName = "body that closes the ground")]
    public void AThingIsReachedAtItsSide(bool isBody)
    {
        EntityId who = CreateBody(z: 6);
        EntityId chest = _world.Create(isBody
            ? new NewEntity { Body = new CylinderShape(2, 1), Place = new(default(Vector3)), Rules = [new Stands()], States = [_life.WithFull()] }
            : new NewEntity { Volume = new Volume(VolumeShape.Box(new Vector3(2, 1, 4)), new Vector3(0, 0.5f, 0)), States = [_life.WithFull()] });
        _bodies.Add(chest);
        EntityId item = _world.Create(new NewEntity { Item = new NewItem(who) });
        _world.Step();

        _world.Attach(who, new HandOver(item, chest, 2));
        Run(40);
        Assert.IsTrue(_world.View.TryGetHolder(item, out EntityId holder) && holder == chest);
        Assert.AreEqual(3.4f, _world.View.GetPlace(who).Position.Z, 0.35f);
    }

    [TestMethod]
    public void NothingIsGivenToTheDeadWithoutRoomOrBySomebodyWhoDoesNotHaveIt()
    {
        EntityId who = CreateBody(z: 5);
        EntityId friend = _world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new(new(0, 0, -5)), States = [_life.WithFull()] });
        _bodies.Add(friend);
        EntityId item = _world.Create(new NewEntity { Item = new NewItem(who) });
        _world.Attach(who, new Hears());
        _world.Step();
        _room = 0;
        Assert.AreEqual("ore:no-room", WhyNot(who, friend));
        _room = 9;
        Assert.AreEqual("ore:elsewhere", WhyNot(friend, who));

        _world.Attach(who, new HandOver(item, friend, 2));
        Run(5);
        _world.Request(_life.Kill, new Kill(friend));
        Run(5);

        Assert.AreEqual($"{who} hears ore:dead", string.Join("; ", _told));
        Assert.AreEqual("ore:dead", WhyNot(who, friend));

        string? WhyNot(EntityId from, EntityId to) => _world.Check(new Attach(from, new HandOver(item, to, 2)))?.Kind.ToString();
    }
}
