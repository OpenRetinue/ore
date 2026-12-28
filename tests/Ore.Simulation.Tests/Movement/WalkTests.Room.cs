// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Movement;

/// <content>Bodies that are put where there is room.</content>
public sealed partial class WalkTests
{
    [TestMethod]
    public void BodiesThatArePutInOnePlaceFindRoomBesideEachOtherOnTheSameSideOfAWall()
    {
        EntityId standing = CreateAt(0);
        EntityId aside = CreateAt(0.9f);
        _world.Attach(aside, new BlockerParameters(BodyBlocking.MayBeMoved));
        _world.Attach(CreateAt(-0.5f), new BlockerParameters(BodyBlocking.NotInTheWay));
        EntityId[] arriving = [.. Enumerable.Range(0, 6).Select(index => CreateAt(20 + index))];
        _ground.Walls = new(1, 0, 0.5f);
        _world.StepPaused();

        _world.PutBodies([.. arriving.Select(body => new BodyPlacement(body, At(0)))], within: 2);
        _world.StepPaused();

        EntityId[] all = [standing, aside, .. arriving];
        Assert.IsTrue(arriving.All(body => Position(body) is { X: <= 1, Z: <= 0.5f }));
        Assert.IsTrue(arriving.All(body => Position(body).Length() < 2.001f));
        Assert.IsTrue(all.All(one => all.All(other =>
            one == other || Vector3.Distance(Position(one), Position(other)) > Touching - 2e-3f)));
        Assert.AreEqual(Vector3.Zero, Position(standing));
        Assert.AreEqual(0.9f, Position(aside).X);
    }

    [TestMethod]
    public void BodiesThatArePutInOnePlaceOfASlopeFindRoomBesideEachOther()
    {
        DotRecastNavigator navigator = new(NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = [new(-12, -10.8f, -3), new(-12, -10.8f, 3), new(12, 10.8f, 3), new(12, 10.8f, -3)],
                Triangles = [0, 1, 2, 0, 2, 3],
                TriangleLayers = [1, 1],
            },
            new NavigationMeshSettings { AgentRadius = Large.Radius, AgentHeight = Large.Height }));
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: navigator);
        EntityId[] arriving = [.. Enumerable.Range(0, 20).Select(index => CreateAt(new NavigationPlace(new Vector3(1, 0.9f, 0) * (index - 10))))];
        _world.StepPaused();

        _world.PutBodies([.. arriving.Select(body => new BodyPlacement(body, At(0)))], within: 6);
        _world.StepPaused();

        Assert.IsTrue(arriving.All(body => Position(body).Length() < 9));
        Assert.IsTrue(arriving.All(one => arriving.All(other =>
            one == other || Vector2.Distance(OnTheMap(one), OnTheMap(other)) > Touching - 2e-3f || Math.Abs(Position(one).Y - Position(other).Y) >= 1.8f)));

        Vector2 OnTheMap(EntityId body) => new(Position(body).X, Position(body).Z);
    }

    [TestMethod]
    public void WhoeverStandsOnGroundThatClosesFindsRoomBesideItHoweverWideItIs()
    {
        DotRecastNavigator navigator = new(NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = [new(-12, 0, -1.5f), new(-12, 0, 1.5f), new(12, 0, 1.5f), new(12, 0, -1.5f)],
                Triangles = [0, 1, 2, 0, 2, 3],
                TriangleLayers = [1, 1],
            },
            new NavigationMeshSettings { AgentRadius = Large.Radius, AgentHeight = Large.Height }));
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: navigator);
        EntityId body = CreateAt(0);
        _world.StepPaused();
        for (float length = 1; length < 12; length += 0.1f)
        {
            navigator.SetObstacle(1, new(new(0, 1, 0), new(length, 2, 4), 0));

            Assert.IsTrue(_world.View.TryFindRoom(body, At(0), 9, out NavigationPlace room), $"{length} m are closed");
            Assert.IsInRange(length / 2, (length / 2) + 2, Math.Abs(room.Position.X));
        }
    }

    private sealed record Crate : RuleParameters;

    private sealed class CrateRule : Rule<Crate>, IBlock
    {
        public Blocking GetBlocking(RuleAnswer rule) => Blocking.Ground;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "The game fails to answer")]
    public void AQuestionForRoomForWhatClosesTheGroundLeavesTheGroundAsItWas(bool fails)
    {
        DotRecastNavigator navigator = new(NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = [new(-12, 0, -12), new(-12, 0, 12), new(12, 0, 12), new(12, 0, -12)],
                Triangles = [0, 1, 2, 0, 2, 3],
                TriangleLayers = [1, 1],
            },
            new NavigationMeshSettings { AgentRadius = Large.Radius, AgentHeight = Large.Height }));
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: navigator);
        EntityId crate = CreateAt(0);
        _world.Attach(crate, new Crate());
        EntityId other = CreateAt(3);
        _world.StepPaused();
        Assert.IsFalse(navigator.CanStand(0, At(0), 0));
        GroundSeen before = Seen();

        if (fails)
        {
            _unsureInTheWay = other;
            Assert.Throws<InvalidOperationException>(() => _world.View.TryFindRoom(crate, At(2), 1, out _));
        }
        else
        {
            Assert.IsTrue(_world.View.TryFindRoom(crate, At(0.2f), 1, out _));
        }

        Assert.IsFalse(navigator.CanStand(0, At(0), 0));
        Assert.AreEqual(before, Seen());

        GroundSeen Seen()
        {
            _world.CopyTo(_world.CreateSnapshot());
            return _world.Store.Get(_world.Entity, _movement.GroundChanges);
        }
    }

    [TestMethod]
    public void AWalkToClosedGroundKeepsItsPathAfterALoad()
    {
        NavigationMesh mesh = NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = [new(-12, 0, -12), new(-12, 0, 12), new(12, 0, 12), new(12, 0, -12)],
                Triangles = [0, 1, 2, 0, 2, 3],
                TriangleLayers = [1, 1],
            },
            new NavigationMeshSettings { AgentRadius = Large.Radius, AgentHeight = Large.Height });
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(mesh));
        _world.Attach(CreateAt(0), new Crate());
        EntityId body = CreateAt(-9);
        _world.StepPaused();
        _world.Attach(body, new Walk(At(0), speed: 1) { AllowsPartialPath = true });
        Run(10);
        float before = _world.View.GetPlace(body).Position.X;
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        DotRecastNavigator navigator = new(mesh);
        _world = World.Load(_schema, json.ToArray(), navigator: navigator);
        Assert.IsFalse(navigator.CanStand(0, At(0), 0));

        _world.Step();

        Assert.IsGreaterThan(before, _world.View.GetPlace(body).Position.X);
        Assert.AreEqual(0, navigator.VisitedNodes, "It searches for no path.");
    }

    [TestMethod]
    [DataRow(0, 1.3f, 1, DisplayName = "On top of a crate")]
    [DataRow(0.15f, 1.6f, 0.3f, DisplayName = "At this side of a wall")]
    [DataRow(-0.15f, 1.6f, 0.3f, DisplayName = "At the other side of a wall")]
    public void WhoeverIsWantedAboveTheGroundStandsBesideWhatIsThere(float x, float height, float width)
    {
        DotRecastNavigator navigator = new(NavigationMesh.Build(
            new NavigationGeometry
            {
                // One floor above the other.
                Vertices =
                [
                    new(-12, 0, -12), new(-12, 0, 12), new(12, 0, 12), new(12, 0, -12),
                    new(-12, 2.8f, -12), new(-12, 2.8f, 12), new(12, 2.8f, 12), new(12, 2.8f, -12),
                ],
                Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7],
                TriangleLayers = [1, 1, 1, 1],
            },
            new NavigationMeshSettings { AgentRadius = Large.Radius, AgentHeight = Large.Height }));
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: navigator);
        navigator.SetObstacle(1, new(new(0, height / 2, 0), new(width, height, width < 1 ? 20 : 1), 0));
        NavigationPlace wanted = new(new(x, height, 0));
        for (int count = 0; count < 4; count++)
        {
            Assert.IsTrue(_world.View.TryFindRoom(new CylinderShape(0.4f, 1.8f), wanted, 5, out NavigationPlace room));
            Assert.AreEqual(0, room.Position.Y, 0.3f);
            Assert.IsInRange(0, 3, new Vector2(room.Position.X, room.Position.Z).Length());
            Assert.IsTrue(width == 1 || room.Position.X * x > 0, "Nobody comes through the wall.");
            CreateAt(room);
            _world.StepPaused();
        }
    }

    [TestMethod]
    [DataRow(true, 3, true)]
    [DataRow(true, 1.4f, false, DisplayName = "Between two who stand closer together than it is wide")]
    [DataRow(false, 3, false, DisplayName = "Nobody could walk like that")]
    public void SomebodyWiderThanAllWalkersIsCalledWhereTheGameNamesTheKinds(bool isNamed, float othersAt, bool hasRoom)
    {
        RuleSchemaBuilder rules = new();
        rules.AddMovement(new MovementOptions { Walks = Settings, AgentTypes = [Person], AgentTypeOf = isNamed ? static (_, _) => Person : null });
        World world = new(rules.Build(new ContentReader()), TicksPerSecond, seed: 1, navigator: _ground);
        foreach (float x in (float[])[-othersAt, othersAt])
        {
            world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = At(x) });
        }
        world.StepPaused();

        Assert.AreEqual(hasRoom, world.View.TryFindRoom(new CylinderShape(1.2f, 1.8f), At(0), 0, out _));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false, DisplayName = "No ground")]
    public void BodiesAreRefusedTogetherIfOneFindsNoRoom(bool isGround)
    {
        EntityId walker = CreateAt(0);
        EntityId second = CreateAt(5);
        EntityId walk = _world.Attach(walker, new Walk(At(3), speed: 1));
        CreateAt(10);
        Run(1);
        _ground.StandsFrom = isGround ? float.NegativeInfinity : 12;

        _world.PutBodies([new(walker, At(isGround ? 20 : 12)), new(second, At(10))], within: 0.5f);
        Run(1);

        Assert.IsTrue(_world.Exists(walk));
        AssertStands(new(0.2f, 0, 0), walker);
        Assert.AreEqual(At(5), _world.View.GetPlace(second));
    }

    [TestMethod]
    public void WhoeverReturnsFindsRoomBesideThoseWhoCameMeanwhileOrStaysAway()
    {
        EntityId body = CreateAt(0);
        EntityId other = CreateAt(5);
        _world.Leave(body);
        _world.PutBodies([new(other, At(0.1f))]);
        _world.StepPaused();

        _world.Return(body, within: 0.5f);
        _world.StepPaused();
        Assert.IsTrue(_world.View.IsAway(body));
        _world.Return(body, within: 2);
        _world.StepPaused();

        Assert.IsFalse(_world.View.IsAway(body));
        Assert.AreEqual(At(0.1f), _world.View.GetPlace(other));
        Assert.AreEqual(0.85f, Vector3.Distance(Position(body), Position(other)), 0.1f);
    }

    [TestMethod]
    public void LandingOfAJumpIsTakenAndWhoeverIsTakenOutOfItStandsBesideOthers()
    {
        EntityId body = CreateAt(0);
        EntityId jump = _world.Attach(body, new Jump(At(4), seconds: 1, height: 2));
        EntityId other = CreateAt(9);
        Run(5);
        Assert.IsTrue(_world.View.TryFindRoom(other, _world.View.GetPlace(body), 0, out _), "It is above.");
        Assert.IsFalse(_world.View.TryFindRoom(other, At(4), 0, out _));
        Assert.IsTrue(_world.View.TryFindRoom(body, At(4), 0, out _));
        _world.PutBodies([new(other, At(4))]);
        _world.End(jump);

        Run(1);

        Assert.AreEqual(At(4), _world.View.GetPlace(other));
        Assert.IsInRange(0.79f, 1.01f, Vector3.Distance(Position(body), Position(other)));
    }
}
