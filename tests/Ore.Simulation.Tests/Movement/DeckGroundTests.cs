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
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Movement;

/// <summary>Two platforms that a rule of a game moves between a low and a high landing. Their decks are 6 m by 6 m, with a hole of 2 m in the middle, and stand turned by a quarter at
/// the high one. The first begins at the low one, at 0, and the second at the high one, 20 m aside.</summary>
[TestClass]
public sealed class DeckGroundTests
{
    private const int TicksPerSecond = 20;
    private const int RideSteps = 100;

    private static readonly Vector3 High = new(30, 5, 0);
    private static readonly Vector3 Aside = new(0, 0, 20);
    private static readonly Vector3 Up = Vector3.UnitY;
    private static readonly NavigationMeshSettings Settings = new();
    private static readonly IReadOnlyList<NavigationMesh> Regions = NavigationMesh.BuildRegions(
        new Dictionary<string, NavigationGeometry> { ["low"] = Landing(-14, -3, Vector3.Zero, 0), ["high"] = Landing(33, 44, High, MathF.PI / 2) }, Settings);

    private readonly RuleSchema _schema;
    private readonly Life _life;
    private World _world;
    private readonly EntityId _first;
    private readonly EntityId _second;
    private int _step;

    public DeckGroundTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Full());
        rules.AddVolumes(new VolumeOptions());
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
        rules.AddRule("opens", 1, new OpensRule());
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: MakeNavigator(Regions)) { ThrowsOnRuleError = true };
        _first = CreatePlatform(Vector3.Zero, facing: 0);
        _second = CreatePlatform(High + Aside, facing: MathF.PI / 2);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void WhoeverRidesFindsTheGroundOfTheirOwnDeckAndNoOther(bool isLoaded)
    {
        EntityId one = CreateOn(_first, new(2, 0, 0.5f));
        EntityId other = CreateOn(_second, new(-2, 0, -0.5f));
        EntityId bystander = CreateBody(new(-8, 0, 0));
        _world.Step();
        Assert.IsTrue(_world.View.CanWalkTo(one, bystander, 0.1f));

        while (_step < RideSteps - 1)
        {
            Ride(isLoaded);
            foreach ((EntityId rider, EntityId platform) in new[] { (one, _first), (other, _second) })
            {
                Vector3 own = OffsetOf(rider, platform);
                Assert.IsTrue(CanWalkTo(rider, platform, own with { X = -own.X }), "around the hole");
                Assert.IsFalse(CanWalkTo(rider, platform, Vector3.Zero), "the hole");
                Assert.IsFalse(CanWalkTo(rider, platform, new(5, 0, 0)), "beyond the edge");
                Assert.IsFalse(_world.View.CanWalkTo(rider, bystander, 0.1f));
                Assert.IsFalse(_world.View.CanWalkTo(bystander, rider, 0.1f));
                Assert.IsTrue(_world.View.TryFindNearestReachable(rider, new(At(platform, new(0, 0, 0.5f))), 2, out NavigationPlace found));
                Assert.AreEqual(1.5f, _world.View.Keep(found, platform).Place.Position.Z, 0.15f, "beside the hole");
                Vector3 reached = _world.View.Keep(_world.View.MoveAlong(rider, At(platform, own * 3)), platform).Place.Position;
                Assert.AreEqual(2.5f, MathF.Abs(reached.X), 0.15f, "the edge");
            }
            Assert.IsFalse(_world.View.CanWalkTo(one, other, 1));
            Assert.IsTrue(_world.View.CanWalkTo(bystander, new NavigationPlace(new(-5, 0, 3)), 0.1f));
        }
        Ride(isLoaded);

        Assert.IsNull(_world.View.GetPlace(one).Region);
        Assert.IsTrue(_world.View.CanWalkTo(one, new NavigationPlace(High + new Vector3(8, 0, 0)), 0.1f));
        Assert.IsTrue(_world.View.CanWalkTo(other, bystander, 0.1f));
    }

    [TestMethod]
    public void AfterALoadOnTheWayTheOtherStopWillDoForTheGroundOfTheDeck()
    {
        EntityId rider = CreateOn(_first, new(2, 0, 0.5f));
        _world.Step();
        Ride();
        DotRecastNavigator navigator = MakeNavigator([]);

        Load(navigator);
        Ride();
        Assert.IsFalse(CanWalkTo(rider, _first, new(-2, 0, 0.5f)), "no stop is there");
        _world.ChangeGround(() => navigator.Add(Regions.Single(static region => region.Region == "high")));

        Assert.IsTrue(CanWalkTo(rider, _first, new(-2, 0, 0.5f)));
    }

    private bool CanWalkTo(EntityId rider, EntityId platform, Vector3 offset) => _world.View.CanWalkTo(rider, new NavigationPlace(At(platform, offset)), 0.1f);

    // Both leave together, each to where the other kind of landing is.
    private void Ride(bool isLoaded = false)
    {
        _step++;
        float share = _step / (float)RideSteps;
        _world.MovePlatform(new(_first, Up + (High * share), MathF.PI / 2 * share) { HasArrived = share == 1 });
        _world.MovePlatform(new(_second, Up + Aside + (High * (1 - share)), MathF.PI / 2 * (1 - share)) { HasArrived = share == 1 });
        _world.Step();
        _world.Events.Deliver();
        if (isLoaded)
        {
            Load(MakeNavigator(Regions));
        }
    }

    private void Load(INavigator navigator)
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray(), navigator: navigator);
        _world.ThrowsOnRuleError = true;
    }

    // An offset is from the middle of the deck, at the height of its floor.
    private Vector3 At(EntityId platform, Vector3 offset) => PlatformFrame.Of(_world.View.GetVolume(platform)).ToWorld(offset - Up);

    private Vector3 OffsetOf(EntityId rider, EntityId platform) => _world.View.Keep(_world.View.GetPlace(rider), platform).Place.Position + Up;

    private EntityId CreatePlatform(Vector3 at, float facing) => _world.Create(new NewEntity
    {
        Volume = new Volume(VolumeShape.Box(new Vector3(6, 2.2f, 6), facing), at + Up),
        Rules = [new Opens(at.Z == 0 ? 1UL : 2UL, at.Z == 0 ? 3UL : 4UL)],
    });

    private EntityId CreateOn(EntityId platform, Vector3 offset)
    {
        _world.Land();
        return CreateBody(At(platform, offset));
    }

    private EntityId CreateBody(Vector3 at) =>
        _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(at) });

    private static DotRecastNavigator MakeNavigator(IReadOnlyList<NavigationMesh> regions)
    {
        DotRecastNavigator navigator = new(Settings);
        foreach (NavigationMesh region in regions)
        {
            navigator.Add(region);
        }
        return navigator;
    }

    private static NavigationGeometry Landing(float from, float to, Vector3 stop, float yaw)
    {
        List<Vector3> deck = [];
        List<int> triangles = [];
        AddFloor(deck, triangles, new(-3, 0, -3), new(3, 0, -1));
        AddFloor(deck, triangles, new(-3, 0, -1), new(-1, 0, 1));
        AddFloor(deck, triangles, new(1, 0, -1), new(3, 0, 1));
        AddFloor(deck, triangles, new(-3, 0, 1), new(3, 0, 3));
        List<Vector3> landing = [];
        List<int> floor = [];
        AddFloor(landing, floor, new(from, stop.Y, -6), new(to, stop.Y, 26));
        ulong first = stop.Y == 0 ? 1UL : 3UL;
        NavigationStop one = new() { Name = $"first {first}", Vertices = deck, Triangles = triangles, Position = stop, YawRadians = yaw };
        return new()
        {
            Vertices = landing,
            Triangles = floor,
            TriangleLayers = [1, 1],
            Stops = new Dictionary<ulong, NavigationStop> { [first] = one, [first + 1] = one with { Name = $"second {first}", Position = stop + Aside } },
        };
    }

    private static void AddFloor(List<Vector3> vertices, List<int> triangles, Vector3 least, Vector3 most)
    {
        int first = vertices.Count;
        vertices.AddRange([least, least with { Z = most.Z }, most, least with { X = most.X }]);
        triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
    }

    private sealed record Opens(ulong Low, ulong High) : RuleParameters;

    private sealed class OpensRule : Rule<Opens>, IOpenGround
    {
        public ulong? GetOpenGround(RuleAnswer rule) =>
            rule.World.IsOnTheWay(rule.Owner) ? null : rule.World.GetVolume(rule.Owner).Position.Y == Up.Y ? Parameters(rule).Low : Parameters(rule).High;
    }

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 10;
    }
}
