// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Movement;

/// <summary>A deck of 3 m by 3 m between two landings, with no ground below it on the way.</summary>
[TestClass]
public sealed class PlatformTests
{
    private const int TicksPerSecond = 20;
    private const float DeckHeight = 2;

    private static readonly Vector3 Middle = new(0, DeckHeight / 2, 0);
    private static readonly NavigationMesh Landings = MakeLandings();

    private readonly RuleSchema _schema;
    private readonly Life _life;
    private readonly List<string> _crossed = [];
    private readonly List<RideEnded> _ended = [];
    private World _world;
    private EntityId _platform;

    public PlatformTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Full());
        rules.AddVolumes(new VolumeOptions());
        rules.AddItems(new ItemOptions());
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 1,
                BlockedSeconds = 1,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        _schema = rules.Build(new ContentReader());
        _world = Open(new World(_schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(Landings)));
        _platform = CreateVolume(VolumeShape.Box(new Vector3(3, DeckHeight + 0.2f, 3)), Vector3.Zero + Middle);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void RidersKeepTheirPlaceAndFacingOnADeckThatTurns(bool isLoaded)
    {
        EntityId rider = CreateBody(new(1, 0, 0.5f));
        EntityId dead = CreateBody(new(-1, 0, -1));
        EntityId bystander = CreateBody(new(3, 0, 0));
        _world.Request(_life.Kill, new Kill(dead));
        _world.Step();

        for (int step = 1; step <= 40; step++)
        {
            BodyChange change = Ride(step / 40f, turn: MathF.PI / 2 * step / 40, isLoaded).Single(one => one.Body == rider);
            Assert.AreEqual(BodyChangeCauses.Riding, change.Causes);
            Assert.AreEqual(Vector3.Zero, change.Velocity);
            Assert.AreEqual(step < 40, _world.View.TryGetPlatform(dead, out _));
        }

        // A quarter turn takes the Z axis to the X axis.
        AssertAt(new(30.5f, 5, -1), rider);
        AssertAt(new(29, 5, 1), dead);
        AssertAt(new(3, 0, 0), bystander);
        Assert.AreEqual(MathF.PI / 2, _world.View.GetFacing(rider), 1e-4f);
    }

    [TestMethod]
    public void TheSpeedOfAPlatformIsThatOfTheDeckBelowEachRider()
    {
        EntityId rider = CreateBody(new(1, 0, 0));
        EntityId bystander = CreateBody(new(3, 0, 0));
        _world.Step();
        const float Turn = 0.01f;

        Ride(0.02f, Turn, isLoaded: true);

        // 0.6 m and 0.1 m up in a step of 0.05 s. A turn from the Z axis to the X axis takes whoever is on the X axis towards -Z.
        Assert.AreEqual(0, Vector3.Distance(new(12, 2, -Turn * TicksPerSecond), _world.View.GetPlatformVelocity(rider)), 2e-3f);
        Assert.AreEqual(Vector3.Zero, _world.View.GetVelocity(rider));
        Assert.AreEqual(Vector3.Zero, _world.View.GetPlatformVelocity(bystander));
        Ride(0.98f, Turn);
        Ride(1, 2 * Turn, isLoaded: true);
        Assert.IsFalse(_world.View.TryGetPlatform(rider, out _));
        Assert.AreEqual(0, Vector3.Distance(new(12, 2, -Turn * TicksPerSecond), _world.View.GetPlatformVelocity(rider)), 5e-3f, "it has moved them in the step in which it arrives");
        _world.Step();
        Assert.AreEqual(Vector3.Zero, _world.View.GetPlatformVelocity(rider));
    }

    // 0.6 m aside and 0.1 m up in a step of 0.05 s, and at 1 m from the middle 0.01 m by the turn.
    [TestMethod]
    [DataRow("arrives")]
    [DataRow("jumps off")]
    [DataRow("is put elsewhere")]
    [DataRow("loses the platform")]
    public void TheEndOfARideTellsHowFastThePlatformCarriedThem(string how)
    {
        const float Turn = 0.01f;
        EntityId rider = CreateBody(new(1, 0, 0));
        _world.Step();
        Ride(0.96f);
        Ride(0.98f, Turn, isLoaded: true);
        Assert.IsEmpty(_ended);

        switch (how)
        {
            case "arrives":
                Ride(1, 2 * Turn);
                break;
            case "jumps off":
                _world.Attach(rider, new Jump(new NavigationPlace(new(36, 5, 0)), seconds: 0.5f, height: 1));
                Step();
                break;
            case "is put elsewhere":
                _world.PutBodies([new(rider, new NavigationPlace(new(-8, 0, 4)))]);
                Step();
                break;
            default:
                _world.Remove(_platform);
                Step();
                break;
        }

        RideEnded ended = Assert.ContainsSingle(_ended);
        Assert.AreEqual(how == "arrives", ended.HasArrived);
        Assert.AreEqual(0, Vector3.Distance(new(12, 2, -Turn * TicksPerSecond), ended.Velocity), 5e-3f, $"{ended.Velocity}");
    }

    // Out there the turn of one step is less than a place can say.
    [TestMethod]
    public void ALongTurnFarFromTheOriginDoesNotShiftTheRiders()
    {
        const int Steps = 1200;
        Vector3 from = new(8000, 0, 0);
        _platform = CreateVolume(VolumeShape.Box(new Vector3(3, DeckHeight + 0.2f, 3)), from + Middle);
        EntityId rider = CreateBody(from + new Vector3(1, 0, 1));
        EntityId moved = CreateBody(from + new Vector3(-1, 0, -1));
        Vector3 landed = default;
        _world.Step();

        for (int step = 1; step <= Steps; step++)
        {
            float share = step / (float)Steps;
            _world.MovePlatform(new(_platform, from + Middle + new Vector3(200 * share, 0, 0), MathF.PI / 2 * share));
            if (step == 100)
            {
                _world.PutBodies([new(moved, new NavigationPlace(_world.View.GetPlace(moved).Position + new Vector3(1.5f, 0, 0)))]);
            }
            _world.Step();
            landed = step == 100 ? GetPlaceOnDeck(moved) : landed;
        }

        AssertAt(from + new Vector3(201, 0, -1), rider);
        Assert.IsGreaterThan(0.9f, Vector3.Distance(new(-1, -Middle.Y, -1), landed));
        Assert.AreEqual(0, Vector3.Distance(landed, GetPlaceOnDeck(moved)), 2e-3f);
    }

    [TestMethod]
    public void AWalkWaitsForTheEndOfTheRide()
    {
        EntityId rider = CreateBody(new(1, 0, 0));
        _world.Step();
        Ride(0.01f);
        EntityId order = _world.Attach(rider, new MoveTo(new Walk(new NavigationPlace(new(36, 5, 0)), 3)));

        for (int step = 2; step < 100; step++)
        {
            Ride(step / 100f);
        }
        Assert.IsTrue(_world.View.TryGetWalk(rider, out CurrentWalk walk));
        Assert.AreEqual(WalkWait.Ride, walk.WaitsFor);
        AssertAt(new(30.7f, 4.95f, 0), rider);
        Ride(1);
        for (int step = 0; step < 60; step++)
        {
            Step();
        }

        Assert.IsFalse(_world.Exists(order));
        AssertAt(new(36, 5, 0), rider, within: 0.1f);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void AWalkOnADeckWithoutGroundGoesOnThereAfterTheArrival(bool isLoaded)
    {
        EntityId rider = CreateBody(new(1, 0, 0.5f));
        EntityId order = _world.Attach(rider, new MoveTo(new Walk(new NavigationPlace(new(-1, 0, 0.5f)), 3)));
        Step();

        for (int step = 1; step <= 40; step++)
        {
            Ride(step / 40f, turn: 0, isLoaded);
            Assert.AreEqual(step < 40, _world.View.TryGetWalk(rider, out CurrentWalk walk) && walk.WaitsFor == WalkWait.Ride);
        }
        for (int step = 0; step < 20; step++)
        {
            Step();
        }

        Assert.IsFalse(_world.Exists(order));
        AssertAt(new(29, 5, 0.5f), rider, within: 0.1f);
    }

    [TestMethod]
    public void NobodyIsThrownAlongADeckWithoutGround()
    {
        EntityId rider = CreateBody(new(0, 0, 0));
        _world.Step();
        Ride(0.12f);
        // To the landing, which is 0.6 m lower there.
        _world.Attach(rider, new Fling(direction: -MathF.PI / 2, distance: 6, seconds: 0.5f) { FallsOverEdges = true });

        for (int step = 13; step <= 40; step++)
        {
            Ride(step / 100f);
        }

        AssertAt(new(12, 2, 0), rider);
    }

    [TestMethod]
    public void AFireOnTheDeckRidesAndNobodyRunsThroughIt()
    {
        EntityId fire = CreateVolume(VolumeShape.Box(new Vector3(1, 2, 1)), new(-0.8f, 0.5f, 0));
        EntityId post = CreateVolume(VolumeShape.Sphere(1), new(15, 2.5f, 0));
        CreateBody(new(1, 0, 0));
        Step();
        _crossed.Clear();

        for (int step = 1; step <= 20; step++)
        {
            Ride(step / 20f, turn: MathF.PI * step / 20);
        }

        Assert.AreSequenceEqual([$"in {post}", $"out {post}"], _crossed);
        Volume burns = _world.View.GetVolume(fire);
        Assert.AreEqual(0, Vector3.Distance(new(30.8f, 5.5f, 0), burns.Position), 1e-3f);
        Assert.AreEqual(MathF.PI, MathF.Abs(burns.Shape.Facing), 1e-3f);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "Along the deck")]
    [DataRow(false, DisplayName = "Across the deck")]
    public void OnlyAVolumeThatFitsOnATurnedDeckRides(bool isAlong)
    {
        const float Turn = MathF.PI / 2;
        _platform = CreateVolume(VolumeShape.Box(new Vector3(8, DeckHeight + 0.2f, 2), Turn), Middle);
        EntityId fire = CreateVolume(VolumeShape.Box(new Vector3(6, 1, 1), isAlong ? Turn : 0), Middle);
        Step();

        Ride(0.5f, Turn);

        Assert.AreEqual(isAlong ? 15 : 0, _world.View.GetVolume(fire).Position.X, 1e-3f);
    }

    [TestMethod]
    public void WhoComesOnTheWayRidesAndWhoIsPutElsewhereStays()
    {
        EntityId leaves = CreateBody(new(0, 0, 0));
        _world.Request(_life.Kill, new Kill(leaves));
        _world.Step();
        Ride(0.1f);
        EntityId comes = CreateBody(new(3, 0.5f, 1));
        _world.PutBodies([new(leaves, new NavigationPlace(new(-5, 0, 0)))]);
        Ride(0.2f);
        List<EntityId> riders = [];
        _world.View.FindRiders(_platform, riders);
        Assert.AreSequenceEqual([comes], riders);

        Ride(0.5f);
        AssertAt(new(15, 2.5f, 1), comes);
        AssertAt(new(-5, 0, 0), leaves);

        _world.Remove(_platform);
        _world.Step();
        Assert.IsFalse(_world.View.TryGetPlatform(comes, out _));
    }

    [TestMethod]
    public void APlaceIsNotKeptOnAPlatformThatWasRemovedInTheSameStep()
    {
        EntityId rider = CreateBody(new(1, 0, 0));
        Ride(0.5f);
        KeptPlace kept = default;
        _world.Events.Listen<RideEnded>(_ => kept = _world.View.Keep(_world.View.GetPlace(rider)));

        _world.Remove(_platform);
        Step();
        Step();

        Assert.IsTrue(_world.View.TryGetKeptPlace(kept, out NavigationPlace place));
        Assert.AreEqual(_world.View.GetPlace(rider).Position, place.Position);
    }

    [TestMethod]
    public void WhatLiesOnTheDeckRidesUntilItIsTaken()
    {
        EntityId rider = CreateBody(new(0, 0, 0));
        EntityId lies = _world.Create(new NewEntity { Item = new NewItem(new NavigationPlace(new(1, 0, 1))) });
        EntityId taken = _world.Create(new NewEntity { Item = new NewItem(new NavigationPlace(new(-1, 0, 1))) });
        EntityId dropped = _world.Create(new NewEntity { Item = new NewItem(rider) });
        _world.Step();
        Ride(0.5f, turn: MathF.PI / 4);
        Assert.AreSequenceEqual([lies, taken], _world.GroundChanges.Select(change => change.Item).OrderBy(item => item.Serial));
        Assert.IsTrue(_world.GroundChanges.All(change => change.Kind == GroundChangeKind.Moved));

        _world.MoveItems(new MoveItems([new(taken, default, rider), new(dropped, rider, default) { Place = _world.View.GetPlace(rider) }]) { By = rider });
        Ride(0.5f, turn: MathF.PI / 4);
        List<EntityId> found = [];
        _world.View.FindRiders(_platform, found);
        Assert.AreSequenceEqual([rider, lies, dropped], found);
        Ride(1, turn: MathF.PI / 2);

        _world.View.FindItemsNear(new(30, 5, 0), 0.01f, found);
        Assert.AreSequenceEqual([dropped], found);
        _world.View.FindItemsNear(new(31, 5, -1), 0.01f, found);
        Assert.AreSequenceEqual([lies], found);
        Assert.AreEqual(MathF.PI / 2, _world.View.GetFacing(lies), 1e-4f);
        _world.View.FindRiders(_platform, found);
        Assert.IsEmpty(found);
    }

    [TestMethod]
    public void WhoJumpsIsNotCarriedInTheAir()
    {
        EntityId rider = CreateBody(new(-1, 0, 0));
        _world.Step();
        Ride(0.001f);
        _world.Attach(rider, new Jump(new NavigationPlace(new(-4, 0, 0)), seconds: 0.5f, height: 1));

        for (int step = 2; step <= 30; step++)
        {
            BodyChange[] changes = Ride(step / 1000f);
            Assert.IsTrue(step > 8 || !changes.Any(change => change.Causes.HasFlag(BodyChangeCauses.Riding)));
        }

        AssertAt(new(-4, 0, 0), rider, within: 0.05f);
        Assert.IsFalse(_world.View.TryGetPlatform(rider, out _));
    }

    // The share of the way from the first landing to the second one, which is 30 m farther and 5 m higher.
    private BodyChange[] Ride(float share, float turn = 0, bool isLoaded = false)
    {
        _world.MovePlatform(new(_platform, Middle + (new Vector3(30, 5, 0) * share), turn) { HasArrived = share == 1 });
        Step();
        BodyChange[] changes = [.. _world.BodyChanges];
        if (isLoaded)
        {
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            using MemoryStream json = new();
            using (Utf8JsonWriter writer = new(json))
            {
                snapshot.Write(writer);
            }
            _world = Open(World.Load(_schema, json.ToArray(), navigator: new DotRecastNavigator(Landings)));
        }
        return changes;
    }

    private void Step()
    {
        _world.Step();
        _world.Events.Deliver();
    }

    private World Open(World world)
    {
        world.ThrowsOnRuleError = true;
        world.Events.Listen<EnteredVolume>(told => _crossed.Add($"in {told.Event.Volume}"));
        world.Events.Listen<LeftVolume>(told => _crossed.Add($"out {told.Event.Volume}"));
        world.Events.Listen<RideEnded>(told => _ended.Add(told.Event));
        return world;
    }

    private EntityId CreateBody(Vector3 at) => _world.Create(new NewEntity
    {
        States = [_life.WithValue(10)],
        Body = new CylinderShape(0.4f, 1.8f),
        Place = new NavigationPlace(at),
    });

    private EntityId CreateVolume(VolumeShape shape, Vector3 at) => _world.Create(new NewEntity { Volume = new Volume(shape, at) });

    private void AssertAt(Vector3 expected, EntityId body, float within = 1e-3f)
    {
        Vector3 at = _world.View.GetPlace(body).Position;
        Assert.AreEqual(0, Vector3.Distance(expected, at), within, $"{at}");
    }

    private Vector3 GetPlaceOnDeck(EntityId body)
    {
        Volume deck = _world.View.GetVolume(_platform);
        return Vector3.Transform(_world.View.GetPlace(body).Position - deck.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -deck.Shape.Facing));
    }

    private static NavigationMesh MakeLandings()
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        // The far one goes on below the deck where it stops.
        foreach ((float from, float to, float height) in new[] { (-10f, 4f, 0f), (28f, 40f, 5f) })
        {
            int first = vertices.Count;
            vertices.AddRange([new(from, height, -5), new(from, height, 5), new(to, height, 5), new(to, height, -5)]);
            triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
        return NavigationMesh.Build(
            new NavigationGeometry { Vertices = vertices, Triangles = triangles, TriangleLayers = [.. Enumerable.Repeat(1u, triangles.Count / 3)] },
            new NavigationMeshSettings());
    }

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 10;
    }
}
