// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Things;

/// <summary>Two banks at the same height with a gorge of 6 m between them. A bridge leads over it, 1.5 m higher in the middle, and rubble and a rock that sinks lie on the bank
/// before it. A wall comes up out of the other bank.</summary>
[TestClass]
public sealed class LevelGroundTests : IDisposable
{
    private const string Content = """
        [{ "id": "bridge", "at": [3, 0, 0], "volume": { "shape": { "kind": "box", "size": [6, 3.7, 3], "facing": 0 }, "offset": [0, 1.65, 0] }, "rules": {
             "mechanism": { "rule": "things:mechanism", "positions": ["whole", "fallen"], "seconds": 0.5 },
             "ground": { "rule": "things:ground", "in": ["whole"], "terrain": "planks" } } },
         { "id": "rubble", "what": "heap", "at": [-6, 0, 0] },
         { "id": "rock", "what": "stone", "at": [-9, 0, -4], "rules": {
             "platform": { "rule": "things:platform", "carries": false, "stops": { "down": { "at": [-9, -4, -4] } }, "easing": "inOut" } } },
         { "id": "wall", "at": [12, 0, 0], "volume": { "shape": { "kind": "box", "size": [1, 2, 12], "facing": 0 }, "offset": [0, 1, 0] }, "rules": {
             "mechanism": { "rule": "things:mechanism", "positions": ["up", "down"], "seconds": 1, "startsAt": "down" },
             "platform": { "rule": "things:platform", "carries": false, "stops": { "down": { "at": [12, -3, 0] } } },
             "blocks": { "rule": "things:blocks", "in": ["up"] } } }]
        """;

    // The broken floor is a part of the whole one, which also closes the gap beside it.
    private const string Hall = """
        [{ "id": "whole", "at": [3, 0, 0], "volume": { "shape": { "kind": "box", "size": [6, 3, 6], "facing": 0 }, "offset": [0, 1.4, 0] }, "rules": {
             "mechanism": { "rule": "things:mechanism", "positions": ["there", "gone"], "seconds": 0 },
             "ground": { "rule": "things:ground", "in": ["there"] } } },
         { "id": "broken", "at": [3, 0, -1], "volume": { "shape": { "kind": "box", "size": [6, 3, 4], "facing": 0 }, "offset": [0, 1.4, 0] }, "rules": {
             "mechanism": { "rule": "things:mechanism", "positions": ["there", "gone"], "seconds": 0, "startsAt": "gone" },
             "ground": { "rule": "things:ground", "in": ["there"] } } }]
        """;

    private const string Heap = """
        [{ "id": "heap", "volume": { "shape": { "kind": "box", "size": [2, 1, 2], "facing": 0 }, "offset": [0, 0.5, 0] }, "rules": {
             "ground": { "rule": "things:ground", "walked": false } } },
         { "id": "stone", "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["up", "down"], "seconds": 1 } } }]
        """;

    private static readonly NavigationPlace Near = new(new(-3, 0, 0));
    private static readonly NavigationPlace Far = new(new(9, 0, 0));
    private static readonly Vector3 Top = new(3, 1.5f, 0);

    // In the frame of the bridge.
    private static readonly Vector3[] Corners = [new(-3, 0, -1.5f), new(-3, 0, 1.5f), new(0, 1.5f, 1.5f), new(0, 1.5f, -1.5f), new(3, 0, 1.5f), new(3, 0, -1.5f)];
    private static readonly int[] Triangles = [0, 1, 2, 0, 2, 3, 3, 2, 4, 3, 4, 5];

    private static readonly Vector3[] Slab = [new(-1, 1, -1), new(-1, 1, 1), new(1, 1, 1), new(1, 1, -1)];

    private readonly RuleSchema _schema;
    private readonly Life _life;
    private readonly Mechanisms _mechanisms;
    private readonly Levels _levels;
    private readonly NavigationMesh _mesh;
    private readonly DotRecastNavigator _navigator;
    private readonly BepuSolidGround _pieces = new();
    private readonly SolidObstacles _solid;
    private readonly StrongBox<bool> _fails = new();
    private World _world;
    private Func<EntityId, bool> _isUnsure = static _ => false;

    public LevelGroundTests()
    {
        GameSetup setup = new(new MemoryContentFiles { ["levels/gorge.json"] = Content, ["levels/hall.json"] = Hall, ["entities/all.json"] = Heap, ["terrains/all.json"] = """[{ "id": "planks" }]""" });
        setup.AddTerrains();
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Rules.AddItems(new ItemOptions());
        setup.Rules.AddProjectiles(new ProjectileOptions());
        _life = setup.Rules.AddLife(new Full());
        setup.Rules.AddMovement(new MovementOptions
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
            AgentTypeOf = (_, body) => _isUnsure(body) ? throw new InvalidOperationException("The game does not know.") : null,
        });
        setup.Rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        setup.Rules.AddRule("test:slab", 1, new SlabRule(_fails));
        setup.Rules.AddRule("test:stay", 1, new StayRule());
        _mechanisms = setup.AddMechanisms();
        _levels = setup.AddLevels(setup.AddEntities(new EntityOptions { GetStates = _ => [_life.WithFull()] }));
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
        _mesh = NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = [new(-12, 0, -6), new(-12, 0, 6), new(0, 0, 6), new(0, 0, -6), new(6, 0, -6), new(6, 0, 6), new(18, 0, 6), new(18, 0, -6)],
                Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7],
                TriangleLayers = [1, 1, 1, 1],
                Stops = _levels.FindStops("gorge", static thing => thing.Id == new DefinitionId("bridge") ? (Corners, Triangles) : null),
            },
            new NavigationMeshSettings());
        _navigator = new(_mesh);
        _pieces.Add(Levels.KeyOfDeck(new("bridge")), Corners, Triangles, new(3, 0, 0), Quaternion.Identity);
        _pieces.Add(Levels.KeyOfDeck(new("rubble")), [new(0, 0, -1), new(0, 0, 1), new(0, 1, 1), new(0, 1, -1)], [0, 1, 2, 0, 2, 3], new(-6, 0, 0), Quaternion.Identity);
        _pieces.Add(
            Levels.KeyOfDeck(new("rock")), [.. Slab, new(0, 0, -1), new(0, 0, 1), new(0, 2, 1), new(0, 2, -1)], [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7], new(-9, 0, -4), Quaternion.Identity);
        _pieces.Add(SlabRule.Key, Slab, [0, 1, 2, 0, 2, 3], default, Quaternion.Identity);
        _solid = new(_pieces);
        _world = new World(_schema, ticksPerSecond: 20, seed: 1, navigator: _navigator, physics: new WorldPhysics(_solid)) { ThrowsOnRuleError = true };
        _levels.Create(_world, "gorge");
        _world.Step();
    }

    public void Dispose() => _pieces.Dispose();

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "While it sleeps")]
    public void ABridgeThatFallsSetsDownWhoeverStandsOnItAndCarriesAgainOnceItIsBack(bool isAsleep)
    {
        Assert.IsEmpty(_mesh.UnjoinedStops);
        EntityId walker = CreateBody(Near.Position);
        _world.Attach(walker, new MoveTo(new Walk(Far, 4)));
        Step(80);
        Assert.IsLessThan(0.2f, Vector3.Distance(Far.Position, PlaceOf(walker)), $"{PlaceOf(walker)}");
        EntityId standing = CreateBody(Top);
        EntityId beside = CreateBody(Top + new Vector3(0, 0, 0.9f));
        EntityId item = _world.Create(new NewEntity { Item = new NewItem(new NavigationPlace(new(2, 1, 1))) });
        Step(1);
        AssertBridge(isThere: true);
        Assert.AreEqual("planks", _world.View.GetTerrain(new(Top)));
        if (isAsleep)
        {
            _world.Leave(Find("bridge"));
        }

        Send("fallen");
        Step(1);

        AssertBridge(isThere: false);
        Assert.IsTrue(_navigator.CanStand(0, new(PlaceOf(standing)), 0), $"{PlaceOf(standing)}");
        Assert.IsTrue(_navigator.CanStand(0, new(PlaceOf(beside)), 0), $"{PlaceOf(beside)}");
        Assert.IsTrue(_world.View.TryGetGround(item, out NavigationPlace lies));
        Assert.IsTrue(_navigator.CanStand(0, lies, 0), $"{lies}");

        Step(20);
        Load();
        AssertBridge(isThere: false);

        Send("whole");
        Step(5);
        AssertBridge(isThere: false);
        Step(15);
        AssertBridge(isThere: true);
    }

    [TestMethod]
    public void WhoeverFallsOutOfAVolumeWithABridgeHasLeftItBeforeASave()
    {
        EntityId standing = CreateBody(Top);
        EntityId volume = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Sphere(1), Top) });
        Step(1);
        EntityId use = _world.Attach(new Attach(standing, new Stay()) { WhileInside = volume });
        Step(1);
        Assert.IsTrue(_world.Exists(use));
        List<EntityId> left = [];
        _world.Events.Listen<LeftVolume>(told => left.Add(told.Event.Volume));

        Send("fallen");
        Step(1);
        _world.Events.Deliver();

        Assert.IsFalse(_world.Exists(use));
        Assert.Contains(volume, left);
        Load();
    }

    [TestMethod]
    [DataRow("whole", "broken")]
    [DataRow("broken", "whole")]
    public void WhoeverIsOnWhatTwoFloorsShareNoticesNothingAsTheyChange(string first, string second)
    {
        Vector3[] whole = [new(-3, 0, -3), new(-3, 0, 3), new(3, 0, 3), new(3, 0, -3)];
        Vector3[] broken = [new(-3, 0, -2), new(-3, 0, 2), new(3, 0, 2), new(3, 0, -2)];
        int[] triangles = [0, 1, 2, 0, 2, 3];
        var mesh = NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = [new(-6, 0, -6), new(-6, 0, 6), new(0, 0, 6), new(0, 0, -6), new(6, 0, -6), new(6, 0, 6), new(12, 0, 6), new(12, 0, -6)],
                Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7],
                TriangleLayers = [1, 1, 1, 1],
                Stops = _levels.FindStops("hall", thing => (thing.Id == new DefinitionId("whole") ? whole : broken, triangles)),
            },
            new NavigationMeshSettings());
        Assert.IsEmpty(mesh.UnjoinedStops);
        DotRecastNavigator navigator = new(mesh);
        using BepuSolidGround pieces = new();
        pieces.Add(Levels.KeyOfDeck(new("whole")), whole, triangles, new(3, 0, 0), Quaternion.Identity);
        pieces.Add(Levels.KeyOfDeck(new("broken")), broken, triangles, new(3, 0, -1), Quaternion.Identity);
        SolidObstacles solid = new(pieces);
        _world = new World(_schema, ticksPerSecond: 20, seed: 1, navigator: navigator, physics: new WorldPhysics(solid)) { ThrowsOnRuleError = true };
        _levels.Create(_world, "hall");
        _world.Step();
        Vector3 shared = new(3, 0, -2);
        EntityId standing = CreateBody(shared);
        EntityId walker = CreateBody(new(-3, 0, 0));
        NavigationPlace goal = new(new(9, 0, 0));
        _world.Attach(walker, new MoveTo(new Walk(goal, 4)));
        Step(5);

        bool isWhole = true;
        for (float before = PlaceOf(walker).X; before < 8; before = PlaceOf(walker).X)
        {
            isWhole = !isWhole;
            Send(first, isWhole == (first == "whole") ? "there" : "gone");
            Send(second, isWhole == (second == "whole") ? "there" : "gone");
            Step(1);

            string now = $"whole {isWhole}, the walker at {PlaceOf(walker)}";
            Assert.AreEqual(isWhole, navigator.CanStand(0, new(new(3, 0, 2)), 0), $"the part above the gap, {now}");
            Assert.AreEqual(shared, PlaceOf(standing), now);
            Assert.IsGreaterThan(before + 0.15f, PlaceOf(walker).X, now);
            Assert.IsTrue(solid.TryFindGround(shared + new Vector3(0, 0.1f, 0), 0.5f, out _), now);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false, DisplayName = "Once the ground is gone")]
    public void WhoseKindTheGameFailsToSayStaysWhereABridgeFallsAndNobodyElse(bool isFromTheStart)
    {
        EntityId unsure = CreateBody(Top);
        EntityId other = CreateBody(Top + new Vector3(0, 0, 0.9f));
        Step(1);
        _world.ThrowsOnRuleError = false;
        // It is asked once while the ground is there, and again when it is gone.
        int asked = isFromTheStart ? 0 : 1;
        _isUnsure = body => body == unsure && asked-- <= 0;

        Send("fallen");
        Step(1);

        Assert.IsNotEmpty(_world.Errors);
        Assert.AreEqual(Top, PlaceOf(unsure));
        Assert.IsTrue(_navigator.CanStand(0, new(PlaceOf(other)), 0), $"{PlaceOf(other)}");
    }

    [TestMethod]
    public void RubbleThatIsNotWalkedOnIsSolidAndClosesNoFloor()
    {
        AssertRubble(isThere: true);
        Assert.DoesNotContain(Levels.KeyOfFloor(new("rubble")), _levels.FindStops("gorge").Keys);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void RubbleIsGoneOnceItsThingIsDeadOrRemovedAlsoOnTheGroundOfAWorldThatIsLoaded(bool isDead)
    {
        EntityId rubble = Find("rubble");
        if (isDead)
        {
            _world.Request(_life.Kill, new Kill(rubble));
        }
        else
        {
            _world.Remove(rubble);
        }
        Step(1);
        AssertRubble(isThere: false);

        Load();
        AssertRubble(isThere: false);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "While it sleeps, and loaded after each step")]
    public void ARockWithoutAVolumeIsSolidWhereverItsMechanismHasIt(bool isAsleep)
    {
        if (isAsleep)
        {
            _world.Leave(Find("rock"));
        }
        Send("rock", "down");
        // The one in which it leaves, and 1 s.
        for (int step = 0; step <= 20; step++)
        {
            Step(1);
            if (isAsleep)
            {
                Load(steps: 0);
            }

            float height = -2 * (1 - MathF.Cos(MathF.PI * step / 20));
            Assert.IsTrue(_world.View.TryGetSolidGround(Find("rock"), out SolidPiece piece));
            Assert.IsLessThan(1e-3f, Vector3.Distance(new(-9, height, -4), piece.Position), $"{step}: {piece.Position}");
            Assert.IsTrue(_solid.TryFindGround(new(-8.5f, height + 1, -4), 0.05f, out _), $"{step}");
        }
    }

    [TestMethod]
    public void ARockThatSinksIsInTheWayOfSightAndShotsOnlyUntilItIsLowEnough()
    {
        EntityId observer = CreateBody(new(-11, 0, -4));
        EntityId other = CreateBody(new(-7, 0, -4));
        Send("rock", "down");
        Step(4);
        Assert.IsFalse(_world.View.IsClear(observer, other, SolidFor.Sight));
        Assert.IsTrue(StopsAShot());

        Step(5);
        Assert.IsTrue(_world.View.IsClear(observer, other, SolidFor.Sight));
        Assert.IsFalse(StopsAShot());
        Assert.IsTrue(_mechanisms.TryGet(_world.View, Find("rock"), out MechanismStatus status) && status.IsMoving);

        bool StopsAShot()
        {
            _world.Create(new NewEntity { Projectile = new Projectile(new(-10.5f, 1.25f, -4.7f), new(40, 0, 0), seconds: 0.1f) });
            Step(1);
            return _world.ProjectileChanges.Single().Causes.HasFlag(ProjectileChangeCauses.Hit);
        }
    }

    [TestMethod]
    public void AWallThatRisesWaitsForWhoeverStandsThereAndThenClosesTheWay()
    {
        NavigationPlace beyond = new(new(16, 0, 0));
        EntityId standing = CreateBody(new(12, 0, 0));
        Step(1);
        Send("wall", "up");
        Step(30);
        AssertWall(-3);
        Assert.IsTrue(_navigator.CanReach(0, Far, beyond, 0.1f));

        _world.PutBodies([new(standing, Far)]);
        Step(40);

        AssertWall(0);
        Assert.IsFalse(_navigator.CanReach(0, Far, beyond, 0.1f));
        Assert.HasCount(1, _levels.FindStops("gorge"), "Only the bridge has a floor of its own.");

        void AssertWall(float height)
        {
            Assert.IsTrue(_world.View.TryGetSolidGround(Find("wall"), out SolidPiece piece));
            Assert.AreEqual(new(12, height, 0), piece.Position);
        }
    }

    [TestMethod]
    public void NothingIsTakenAwayInAStepInWhichARuleCannotSayWhereItsPieceIs()
    {
        _world.ThrowsOnRuleError = false;
        EntityId slab = _world.Create(new NewEntity { Rules = [new SlabParameters()] });
        Step(1);
        AssertSlab(isThere: true);

        _fails.Value = true;
        Step(2);
        AssertSlab(isThere: true);

        _world.Remove(slab);
        Step(1);
        AssertSlab(isThere: false);

        void AssertSlab(bool isThere) => Assert.AreEqual(isThere, _solid.TryFindGround(SlabRule.Place + Vector3.UnitY, 0.5f, out _));
    }

    private void AssertBridge(bool isThere)
    {
        Assert.AreEqual(isThere, _navigator.CanReach(0, Near, Far, 0.1f), "a way over it");
        Assert.AreEqual(isThere, _solid.TryFindGround(Top, 0.5f, out _), "its height");
        Assert.AreEqual(!isThere, _solid.IsClear(new(3, 4, 0), new(3, -4, 0)), "a line through it");
    }

    private void AssertRubble(bool isThere)
    {
        Assert.AreEqual(!isThere, _solid.IsClear(new(-9, 0.5f, 0), Near.Position + new Vector3(0, 0.5f, 0)));
        Assert.IsTrue(_navigator.CanStand(0, new(new(-6, 0, 0)), 0.4f), "the floor below it");
    }

    private Vector3 PlaceOf(EntityId body) => _world.View.GetPlace(body).Position;

    private EntityId CreateBody(Vector3 at) =>
        _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(at) });

    private void Send(string position) => Send("bridge", position);

    private void Send(string thing, string position) => _world.Request(_mechanisms.Move, new(Find(thing), position));

    private EntityId Find(string thing) => _world.View.TryFind(new(thing), out EntityId found) ? found : throw new AssertFailedException($"There is no {thing}.");

    private void Step(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
        }
    }

    private void Load(int steps = 1)
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray(), navigator: _navigator, physics: new WorldPhysics(_solid));
        _world.ThrowsOnRuleError = true;
        Step(steps);
    }

    private sealed record Stay : RuleParameters;

    private sealed class StayRule : Rule<Stay>;

    private sealed record SlabParameters : RuleParameters;

    private sealed class SlabRule(StrongBox<bool> fails) : Rule<SlabParameters>, IMoveSolidGround
    {
        public const ulong Key = 7;
        public static readonly Vector3 Place = new(40, 0, 0);

        private readonly StrongBox<bool> _fails = fails;

        protected internal override Lifetime? GetLifetime(SlabParameters parameters) => Lifetime.UntilRemoved;

        public SolidPiece? GetSolidGround(RuleAnswer rule) =>
            _fails.Value ? throw new InvalidOperationException("It does not know.") : new(Key, Place, Quaternion.Identity);
    }

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 10;
    }
}
