// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Presentation.Debugging;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Presentation.Tests.Debugging;

/// <summary>A floor with a wall that leaves a way around at one end, a trap, an arrow, and two regions.</summary>
[TestClass]
public sealed class DebugLayerTests
{
    private const int TicksPerSecond = 20;

    internal static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices =
            [
                new(-10, 0, -10), new(-10, 0, 10), new(-1, 0, 10), new(-1, 0, -10),
                new(1, 0, -10), new(1, 0, 10), new(10, 0, 10), new(10, 0, -10),
                new(-1, 0, 6), new(-1, 0, 10), new(1, 0, 10), new(1, 0, 6),
            ],
            Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7, 8, 9, 10, 8, 10, 11],
            TriangleLayers = [1, 1, 1, 1, 1, 1],
        },
        new NavigationMeshSettings());

    private sealed class Hundred : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly RuleSchema _schema;
    private readonly Life _life;
    private readonly ActorOrders _orders;
    private readonly Awareness _awareness;
    private readonly Brains _brains;
    private readonly Abilities _abilities;
    private readonly RegionMap _map;
    private readonly Levels _levels;

    public DebugLayerTests()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["pieces/west.json"] = """[{ "id": "hall", "min": [-10, -1, -10], "max": [0, 4, 10], "links": [{ "to": "field", "at": [0, 0, 8] }] }]""",
            ["pieces/east.json"] = """[{ "id": "field", "min": [0, -1, -10], "max": [10, 4, 10] }]""",
            ["levels/west.json"] = "[]",
            ["entities/all.json"] = """[{ "id": "stone" }]""",
            ["abilities/all.json"] = """
                [{ "id": "blow", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.3, "recovery": 0.3, "repeats": true, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }] },
                 { "id": "roar", "targets": "self", "ai": { "if": "1 > 2" }, "cooldown": { "seconds": 9 }, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }] }]
                """,
        });
        setup.Rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 3,
                BlockedSeconds = 6,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.6f,
                NearGoalSeconds = 1.5f,
            },
            AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        setup.Rules.AddVolumes(new VolumeOptions { Counts = static (_, _, _) => true });
        setup.Rules.AddProjectiles(new ProjectileOptions());
        _life = setup.Rules.AddLife(new Hundred());
        _orders = setup.Rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        setup.AddClocks();
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = _orders,
            Entities = setup.AddEntities(),
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = static (_, user, target) => user != target },
        });
        _awareness = setup.Rules.AddAwareness(new AwarenessOptions { Life = _life, CanNotice = (world, _, other) => world.Has(other, _life) });
        _brains = setup.AddBrain(new BrainOptions { Life = _life, Awareness = _awareness, Orders = _orders, IsHostile = static (_, one, other) => one != other, Abilities = _abilities });
        _map = setup.AddPieces();
        _levels = setup.AddLevels(pieces: _map);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
    }

    [TestMethod]
    public void ThePathGoesFromTheWalkerOverItsCornersToTheGoal()
    {
        (World world, EntityId walker) = Begin();
        world.Step();
        DebugDrawing drawing = Draw(world, walker, new PathLayer());

        List<NavigationPlace> corners = [];
        Assert.IsTrue(world.View.TryGetWalk(walker, out CurrentWalk walk));
        world.View.GetPathAhead(walk.Walk, corners);
        Assert.IsGreaterThan(1, corners.Count, "it goes around the wall");
        Vector3 before = world.View.GetPlace(walker).Position;
        foreach (NavigationPlace corner in corners)
        {
            Assert.Contains(line => IsAbove(line.From, before) && IsAbove(line.To, corner.Position), drawing.Lines);
            before = corner.Position;
        }
        Assert.AreEqual("3.0 m/s", Assert.ContainsSingle(drawing.Texts).Text);
        Assert.IsEmpty(Draw(world, default, new PathLayer()).Lines, "nobody is selected");

        static bool IsAbove(Vector3 drawn, Vector3 place) => Vector3.Distance(drawn, place) < 0.11f;
    }

    [TestMethod]
    public void VolumesAndProjectilesNearByAreDrawnWithWhoIsInsideAndWhereTheyGo()
    {
        (World world, EntityId walker) = Begin();
        world.Step();

        DebugDrawing volumes = Draw(world, walker, new VolumeLayer());
        Assert.AreSequenceEqual(["trap: 1", "far"], volumes.Texts.Select(static text => text.Text));
        Assert.HasCount(12 + 12, volumes.Lines, "two boxes");
        Assert.AreEqual(DebugColor.Grey, volumes.Texts[1].Color, "it is off");
        Assert.HasCount(1, Draw(world, walker, new VolumeLayer(), radius: 2).Texts);

        DebugDrawing arrows = Draw(world, walker, new ProjectileLayer());
        Projectile before = world.View.GetProjectile(FindArrow(world));
        world.Step();
        Assert.AreEqual(0, Vector3.Distance(arrows.Lines[^1].To, world.View.GetProjectile(FindArrow(world)).Position), 0.001f);
        Assert.AreEqual(before.Position, arrows.Lines[^1].From);
        Assert.IsEmpty(Draw(world, walker, new ProjectileLayer(), radius: 0.5f).Lines);
    }

    [TestMethod]
    public void PiecesSayTheirRegionAndWhyItIsKept()
    {
        (World world, EntityId walker) = Begin();
        InterestSettings reach = new(ReachShape.Round(3), ReachShape.Round(4), KeptSeconds: 1, RecheckDistance: 0.1f);
        using WorldRegions regions = new(world, _map, _levels, new RegionOptions { Awake = reach.Loaded, Regions = reach });
        regions.AddSource(walker);
        regions.MarkLoaded("west");
        regions.Update();

        DebugDrawing drawing = Draw(world, walker, new RegionLayer(_map, () => regions));

        Assert.AreSequenceEqual(["field in east, not loaded", "hall in west, kept"], drawing.Texts.Select(static text => text.Text));
        Assert.Contains(static line => line.From.X == 0 && Math.Abs(line.From.Z - 8) < 0.31f, drawing.Lines);
        Assert.HasCount(1, Draw(world, walker, new RegionLayer(_map, () => regions), radius: 2).Texts);
    }

    [TestMethod]
    public void TheMindSaysTheOrderAndWhatEachChoiceAnswers()
    {
        (World world, _) = Begin();
        (EntityId hunter, EntityId prey) = AddHunt(world);
        Step(world, 1);

        DebugDrawing drawing = Draw(world, hunter, new MindLayer(_brains));

        Assert.AreEqual($"uses blow\nKeepNear: they belong nowhere\nUseAbilities: uses blow\n  {prey}: 0.62 (nearness 0.62)\n  blow at {prey}: 1\n  roar at {hunter}: it waits for 1 > 2", Assert.ContainsSingle(drawing.Texts).Text);
        Assert.AreEqual(world.View.GetPlace(prey).Position + Vector3.UnitY, Assert.ContainsSingle(drawing.Lines).To);
        Assert.IsEmpty(Draw(world, prey, new MindLayer(_brains)).Texts, "no brain");
    }

    [TestMethod]
    public void WhatIsKnownIsDrawnWhereItWasSeenLast()
    {
        (World world, _) = Begin();
        (EntityId hunter, EntityId prey) = AddHunt(world);
        Step(world, 1);
        DebugDrawing drawing = Draw(world, hunter, new AwarenessLayer(_awareness));
        Assert.StartsWith($"{prey} by ai:sight, threat ", Assert.ContainsSingle(drawing.Texts).Text);
        Assert.AreNotEqual(DebugColor.Grey, drawing.Texts[0].Color);
        // The edges of the view leave from the eyes to both sides, as far as they see.
        Vector3 from = world.View.GetPlace(hunter).Position;
        Assert.AreEqual(8, Vector3.Distance(from, drawing.Lines[0].To), 0.01f);
        Assert.IsTrue(world.View.IsFacing(hunter, drawing.Lines[0].To, 1.01f) && !world.View.IsFacing(hunter, drawing.Lines[0].To, 0.99f));

        world.PutBodies([new BodyPlacement(prey, new NavigationPlace(new(8, 0, -8)))]);
        Step(world, 1);
        drawing = Draw(world, hunter, new AwarenessLayer(_awareness));
        Assert.AreEqual(DebugColor.Grey, Assert.ContainsSingle(drawing.Texts).Color, "it is behind the wall");
        Assert.IsLessThan(0, drawing.Texts[0].At.X);
    }

    [TestMethod]
    public void AnApproachShowsItsReachAndThePlaceThatItHas()
    {
        (World world, _) = Begin();
        (EntityId hunter, EntityId prey) = AddHunt(world);
        // They have a place once they are near.
        Step(world, 1.2f);
        DebugDrawing drawing = Draw(world, hunter, new PlaceLayer(_orders));
        Assert.AreSequenceEqual(["on the way", "1 around"], drawing.Texts.Select(static text => text.Text));
        Step(world, 3);
        drawing = Draw(world, hunter, new PlaceLayer(_orders));
        Assert.AreSequenceEqual(["in reach", "1 around"], drawing.Texts.Select(static text => text.Text));
        Assert.IsLessThan(0.3f, Vector3.Distance(drawing.Lines[^1].To, world.View.GetPlace(hunter).Position) - 0.4f);
        Assert.AreEqual("1 around", Assert.ContainsSingle(Draw(world, prey, new PlaceLayer(_orders)).Texts).Text);
    }

    [TestMethod]
    public void TheGroundShowsWhereItEndsAndWhatIsClosed()
    {
        DotRecastNavigator ground = new(Floor);
        World world = new(_schema, TicksPerSecond, seed: 1, navigator: ground);
        DebugColor[] before = FindColors();
        Assert.HasCount(2, before, "where it ends, and where it goes on");
        ground.SetObstacle(1, new(new(-5, 1, 3), new(1, 2, 1), 0));
        Assert.AreSequenceEqual(before, FindColors(), "to look builds no ground, which could change a path");
        ground.CanStand(0, new(new(-5, 0, 0)), 0);
        Assert.HasCount(1, FindColors().Except(before).ToList(), "what is closed");
        Assert.IsEmpty(Draw(new World(_schema, TicksPerSecond, seed: 1), default, new GroundLayer()).Lines, "it has no navigator");

        DebugColor[] FindColors() => [.. Draw(world, default, new GroundLayer()).Lines.Select(static line => line.Color).Distinct()];
    }

    [TestMethod]
    public void ToLookChangesNothingInTheWorld()
    {
        (World seen, EntityId walker) = Begin();
        (World unseen, _) = Begin();
        (EntityId hunter, _) = AddHunt(seen);
        AddHunt(unseen);
        DebugLayer[] layers =
        [
            new PathLayer(), new VolumeLayer(), new ProjectileLayer(), new RegionLayer(_map, static () => null), new PlaceLayer(_orders), new MindLayer(_brains),
            new AwarenessLayer(_awareness), new GroundLayer(),
        ];
        int drawn = 0;
        for (int step = 0; step < 6 * TicksPerSecond; step++)
        {
            seen.Step();
            unseen.Step();
            drawn += Draw(seen, walker, layers).Lines.Count + Draw(seen, hunter, layers).Lines.Count;
            Assert.AreSequenceEqual(Save(unseen), Save(seen), $"step {step}");
        }
        Assert.IsGreaterThan(1000, drawn);
    }

    private (World World, EntityId Walker) Begin()
    {
        World world = new(_schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(Floor)) { ThrowsOnRuleError = true };
        EntityId walker = world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new(new Vector3(-5, 0, 0)) });
        world.Create(new NewEntity { Name = new("trap"), Volume = new(VolumeShape.Box(new(2, 2, 2)), new Vector3(-5, 1, 0)) });
        world.Create(new NewEntity { Name = new("far"), Volume = new Volume(VolumeShape.Box(new(1, 1, 1)), new Vector3(8, 1, 0)) { IsOff = true } });
        world.Create(new NewEntity { Projectile = new Projectile(new(-5, 1, -8), new(3, 4, 0), seconds: 5) { Gravity = 9.81f, Radius = 0.1f } });
        world.Attach(walker, new Walk(new NavigationPlace(new(5, 0, 0)), 3));
        world.Land();
        return (world, walker);
    }

    // Both are on the near side of the wall.
    private (EntityId Hunter, EntityId Prey) AddHunt(World world)
    {
        EntityId hunter = Create(-8, new Sight(8, 2), new KnownAbilities([new(_abilities.Find(new("blow"))!), new(_abilities.Find(new("roar"))!)]), new Brain([new KeepNear(8, 4), new UseAbilities()]));
        EntityId prey = Create(-3);
        world.Land();
        return (hunter, prey);

        EntityId Create(float x, params RuleParameters[] rules) => world.Create(new NewEntity
        {
            States = [_life.WithFull()],
            Body = new CylinderShape(0.4f, 1.8f),
            Place = new(new Vector3(x, 0, -8)),
            Facing = MathF.PI / 2,
            Rules = rules,
        });
    }

    private static void Step(World world, float seconds)
    {
        for (int step = 0; step < seconds * TicksPerSecond; step++)
        {
            world.Step();
            world.Events.Deliver();
        }
    }

    private static EntityId FindArrow(World world)
    {
        List<EntityId> found = [];
        world.View.FindProjectiles(Vector3.Zero, 40, found);
        return Assert.ContainsSingle(found);
    }

    private static DebugDrawing Draw(World world, EntityId selected, DebugLayer layer, float radius = 40) => Draw(world, selected, [layer], radius);

    private static DebugDrawing Draw(World world, EntityId selected, DebugLayer[] layers, float radius = 40)
    {
        DebugDrawing drawing = new();
        Vector3 around = selected == default ? default : world.View.GetPlace(selected).Position;
        foreach (DebugLayer layer in layers)
        {
            layer.Draw(world.View, new DebugFocus(selected, around, radius), drawing);
        }
        return drawing;
    }

    private static byte[] Save(World world)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }
}
