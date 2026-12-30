// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Bepu;
using Ore.Physics.Ragdolls;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Ragdolls;

[TestClass]
public sealed partial class RagdollFallTests : IDisposable
{
    private const int TicksPerSecond = 30;

    private const string Bones = """
        [
          { "name": "hips", "radiusMeters": 0.12, "lengthMeters": 0.2, "restPosition": [0, 1, 0] },
          { "name": "spine", "parent": "hips", "radiusMeters": 0.15, "lengthMeters": 0.3, "restPosition": [0, 0.25, 0], "swingRadians": 0.4, "twistLeastRadians": -0.3, "twistMostRadians": 0.3 },
          { "name": "neck", "parent": "spine", "radiusMeters": 0.1, "lengthMeters": 0.05, "restPosition": [0, 0.55, 0], "swingRadians": 0.6 },
          { "name": "left", "parent": "hips", "radiusMeters": 0.07, "lengthMeters": 0.7, "restPosition": [0.1, 0, 0], "restOrientation": [0, 0, 1, 0], "swingRadians": 1 },
          { "name": "right", "parent": "hips", "radiusMeters": 0.07, "lengthMeters": 0.7, "restPosition": [-0.1, 0, 0], "restOrientation": [0, 0, 1, 0], "swingRadians": 1 }
        ]
        """;

    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices = [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1, 1],
        },
        new NavigationMeshSettings());

    private readonly List<IDisposable> _physics = [];
    private RuleSchema _schema = null!;
    private Life _life = null!;
    private EntityDefinitions _entities = null!;
    private RagdollFalls _falls = null!;
    private ClipMoment? _clip;
    private bool _isUnsure;
    private RegionMap _map = null!;
    private Levels _levels = null!;
    private GameStatuses _statuses = null!;

    private sealed class Warnings(List<string> found) : ILogger<World>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                found.Add(formatter(state, exception));
            }
        }
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    [TestInitialize]
    public void Build()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """
                [{ "id": "man", "body": { "radius": 0.3, "height": 1.8 }, "death": { "kind": "ragdoll", "skeleton": "man", "settleSeconds": 5 } },
                 { "id": "archer", "inherits": "man" },
                 { "id": "snake", "body": { "radius": 0.3, "height": 0.4 }, "death": { "skeleton": "snake" } },
                 { "id": "clerk", "body": { "radius": 0.3, "height": 1.8 }, "death": { "skeleton": "man" } },
                 { "id": "fencer", "inherits": "man", "death": { "skeleton": "fencer" } },
                 { "id": "ghost", "body": { "radius": 0.3, "height": 1.8 }, "death": { "kind": "remove", "removeAfterSeconds": 2 } },
                 { "id": "rat", "body": { "radius": 0.3, "height": 0.4 }, "death": { "kind": "remove", "removeAfterSeconds": 2, "removeSpreadSeconds": 1 } }]
                """,
            ["skeletons/all.json"] = $$"""
                [{ "id": "man", "massKilograms": 70, "bones": {{Bones}} }, { "id": "fencer", "massKilograms": 70, "bones": {{Bones}} },
                 { "id": "snake", "massKilograms": 5, "bones": [{ "name": "body", "radiusMeters": 0.1, "lengthMeters": 0.6, "restPosition": [0, 0.1, 0] }] }]
                """,
            ["poses/all.json"] = $$"""[{ "id": "fencer", "skeleton": "fencer", "stands": "stand", "clips": { "stand": "{{Turning(0)}}", "swing": "{{Turning(8)}}" } }]""",
            ["pieces/west.json"] = """[{ "id": "hall", "min": [-20, -1, -20], "max": [20, 6, 20] }]""",
            ["statuses/all.json"] = """
                [{ "id": "choked", "seconds": 4, "gives": {
                     "limp": { "rule": "ore:ragdoll", "condition": "stunned", "bone": "neck", "strength": "status_seconds(choked) / 4" },
                     "up": { "rule": "ore:lift", "height": 1, "riseSeconds": 0.8 } } },
                 { "id": "spent", "seconds": 4, "gives": {
                     "limp": { "rule": "ore:ragdoll", "condition": "stunned", "bone": "neck", "strength": "status_seconds(spent) - 2" },
                     "up": { "rule": "ore:lift", "height": 1, "riseSeconds": 0.8 } } }]
                """,
            ["levels/west.json"] = """[{ "id": "guard", "what": "man", "at": [2, 0, 3] }]""",
        });
        _life = setup.Rules.AddLife(
            new Hundred(), (world, who) => new() { CanGoDown = _entities.TryGet(world, who, out EntityDefinition? kind) && kind.Id == new DefinitionId("archer") });
        setup.Rules.AddMovement(new MovementOptions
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
            AgentTypes = [new() { Radius = 0.3f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        setup.AddRagdolls(clipOf: (_, _, _) => _isUnsure ? throw new InvalidOperationException("The game does not know.") : _clip);
        setup.Rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.AddMechanisms();
        setup.AddClocks();
        _statuses = setup.AddStatuses();
        _map = setup.AddPieces();
        _levels = setup.AddLevels(_entities);
        Assert.IsTrue(setup.TryBuild(out _schema!, out var problems), string.Join('\n', problems));
        _falls = _schema.Falls!;
    }

    [TestMethod]
    public void AWorldWithoutRagdollsWarnsOnceThatTheDeadLieWhereTheyDie()
    {
        List<string> warnings = [];
        World world = new(_schema, TicksPerSecond, seed: 1, new Warnings(warnings));
        EntityId man = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(Vector3.Zero)));
        world.Step();
        world.Request(_life.Kill, new Kill(man));
        world.Step();
        world.Step();

        Assert.Contains("WorldPhysics.Ragdolls", Assert.ContainsSingle(warnings));
        Assert.IsFalse(world.View.Has(man, _falls.Falling));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABodyThatIsRemovedGoesAfterItsTimeAlsoOverASaveAndWhileItIsAway(bool isAway)
    {
        World world = CreateWithGhost(out EntityId ghost);
        world.Request(_life.Kill, new Kill(ghost));
        world.Step();
        if (isAway)
        {
            world.Leave(ghost);
        }
        Run(world, TicksPerSecond);
        world = World.Load(_schema, Save(world), physics: Physics());
        Run(world, TicksPerSecond / 2);
        Assert.IsTrue(world.View.Exists(ghost));

        Run(world, TicksPerSecond);

        Assert.IsFalse(world.View.Exists(ghost));
    }

    [TestMethod]
    public void WhoDiedTogetherGoesAtDifferentTimesWithASpread()
    {
        World world = Create();
        EntityId[] rats = [.. Enumerable.Range(0, 8).Select(index => world.Create(_entities.Make(new DefinitionId("rat"), new NavigationPlace(new Vector3(index, 0, 0)))))];
        world.Step();
        foreach (EntityId rat in rats)
        {
            world.Request(_life.Kill, new Kill(rat));
        }
        Run(world, TicksPerSecond - 1);
        Assert.AreEqual(8, rats.Count(world.View.Exists));

        HashSet<int> left = [];
        for (int step = 0; step < (2 * TicksPerSecond) + 3; step++)
        {
            world.Step();
            left.Add(rats.Count(world.View.Exists));
        }

        Assert.Contains(0, left);
        Assert.IsGreaterThan(3, left.Count);
    }

    [TestMethod]
    public void WhoComesBackToLifeIsNotRemovedAndHasTheWholeTimeAgainAfterAnotherDeath()
    {
        World world = CreateWithGhost(out EntityId ghost);
        world.Request(_life.Kill, new Kill(ghost));
        Run(world, TicksPerSecond);
        world.Request(_life.Revive, new Revive(ghost, 1));
        Run(world, 3 * TicksPerSecond);
        Assert.IsTrue(world.View.Exists(ghost));

        world.Request(_life.Kill, new Kill(ghost));
        Run(world, 3 * TicksPerSecond / 2);
        Assert.IsTrue(world.View.Exists(ghost));
        Run(world, TicksPerSecond);
        Assert.IsFalse(world.View.Exists(ghost));
    }

    [TestMethod]
    public void ADeadBodyFallsAndLiesWhereItCameToRest()
    {
        World world = Create();
        EntityId man = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(2, 0, 3)), 0.5f));
        world.Step();
        Assert.IsFalse(world.View.IsRagdoll(man));
        world.Request(_life.Kill, new Kill(man));
        BodyChangeCauses causes = default;
        int steps = 0;
        for (world.Step(); world.View.Has(man, _falls.Falling) && steps < 10 * TicksPerSecond; steps++)
        {
            Assert.IsTrue(world.View.IsRagdoll(man));
            world.Step();
            causes |= world.BodyChanges.Where(change => change.Body == man).Aggregate(BodyChangeCauses.None, (all, change) => all | change.Causes);
        }

        Assert.IsTrue(world.View.TryGet(man, _falls.Fallen, out FallenPose pose), $"it lies still after {steps} steps");
        BonePose[] bones = new BonePose[RagdollMotion.MostBones];
        Assert.IsTrue(world.View.TryReadBones(man, bones, out int count));
        Assert.AreEqual(5, count);
        Assert.AreEqual(5, pose.Count);
        Assert.IsTrue(causes.HasFlag(BodyChangeCauses.Falling));
        Vector3 place = world.View.GetPlace(man).Position;
        Assert.AreEqual(0, place.Y, 0.01f);
        Assert.AreEqual(bones[0].Position.X, place.X, 1e-4f);
        Assert.IsLessThan(0.6f, bones[2].Position.Y, "the head is down");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoeverIsMadeAgainDeadLiesAsTheyCameToRestAndDoesNotFall(bool isLoaded)
    {
        World world = Create();
        WorldRegions regions = null!;
        bool isBack = false;
        Visit();
        EntityId guard = Find();
        world.Request(_life.Kill, new Kill(guard));
        for (Pass(1); world.View.Has(guard, _falls.Falling); Pass(1))
        {
        }
        world.PutBodies([new(guard, new NavigationPlace(new Vector3(2.3f, 0, 3)))]);
        Pass(1);
        BonePose[] lay = BonesOf(world, guard);

        regions.SetSource("party", new Vector3(200, 0, 0));
        Pass(5 * TicksPerSecond);
        Assert.IsFalse(world.View.TryFind(new DefinitionId("guard"), out _));
        if (isLoaded)
        {
            world = World.Load(_schema, Save(world), physics: Physics());
        }
        regions.Dispose();
        isBack = true;
        Visit();

        EntityId again = Find();
        Assert.AreEqual(LifeCondition.Dead, _life.GetCondition(world.View, again));
        BonePose[] lies = BonesOf(world, again);
        Assert.HasCount(lay.Length, lies);
        for (int bone = 0; bone < lay.Length; bone++)
        {
            Assert.AreEqual(0, Vector3.Distance(lay[bone].Position, lies[bone].Position), 0.001f);
        }
        regions.Dispose();

        EntityId Find() => world.View.TryFind(new DefinitionId("guard"), out EntityId found) ? found : throw new AssertFailedException("There is no guard.");

        void Visit()
        {
            RegionOptions options = new()
            {
                Awake = ReachShape.Round(30),
                Regions = new(ReachShape.Round(45), ReachShape.Round(50), KeptSeconds: 1, RecheckDistance: 1),
                Away = static (_, _) => new DepartureDelay(1),
            };
            regions = new WorldRegions(world, _map, _levels, options);
            regions.SetSource("party", Vector3.Zero);
            Pass(3);
        }

        void Pass(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                foreach (string region in regions.WantedRegions.Where(region => !regions.IsLoaded(region)).ToList())
                {
                    regions.MarkLoaded(region);
                }
                while (regions.TryLetGo(static _ => false, out _))
                {
                }
                regions.Update();
                world.Step();
                world.Events.Deliver();
                Assert.IsFalse(isBack && world.View.TryFind(new DefinitionId("guard"), out EntityId who) && world.View.Has(who, _falls.Falling), "it falls again");
            }
        }
    }

    [TestMethod]
    public void AKillingBlowThrowsTheBodyAwayFromIt()
    {
        World world = Create();
        EntityId pushed = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(-5, 0, 0))));
        EntityId still = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(5, 0, 0))));
        EntityId striker = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(0, 0, 10))));
        world.Step();
        world.Request(_life.Strike, new Strike(pushed, striker, new BlowNumbers([new HarmRange(default, 1000, 1000, 1)])) { Push = new(0, 0, 300) });
        world.Request(_life.Kill, new Kill(still));
        world.Step();
        Assert.AreEqual(LifeCondition.Dead, _life.GetCondition(world.View, pushed));
        for (int step = 0; step < 8 * TicksPerSecond && (world.View.Has(pushed, _falls.Falling) || world.View.Has(still, _falls.Falling)); step++)
        {
            world.Step();
        }

        Assert.IsGreaterThan(RootOf(world, still).Z + 1, RootOf(world, pushed).Z);
    }

    // The blow that throws them pushes the bones too, which counts once.
    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(false, 5)]
    [DataRow(true, 5)]
    public void WhoeverDiesInAFlightComesToRestAboutWhereItWouldHaveEnded(bool isJump, int stepsBefore)
    {
        World world = Create();
        EntityId man = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(Vector3.Zero)));
        EntityId striker = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(10, 0, 0))));
        world.Step();
        EntityId flight = world.Attach(man, isJump ? new Jump(new NavigationPlace(new Vector3(0, 0, 4)), 0.6f, 1) : new Fling(0, 4, 0.6f));
        Run(world, stepsBefore);
        Vector3 push = new(0, 0, stepsBefore == 0 ? 300 : 0);
        world.Request(_life.Strike, new Strike(man, striker, new BlowNumbers([new HarmRange(default, 1000, 1000, 1)])) { Push = push });
        Run(world, 2);
        Assert.IsTrue(world.View.Has(man, _falls.Falling));
        Assert.IsFalse(world.View.Exists(flight));
        Run(world, 6 * TicksPerSecond);

        Assert.AreEqual(4, RootOf(world, man).Z, 0.7f);
    }

    [TestMethod]
    public void WhoeverDiesInAFallGoesOnDownwards()
    {
        World world = Create();
        EntityId man = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(Vector3.Zero)));
        world.Attach(man, new Lift { Height = 5 });
        Run(world, TicksPerSecond);
        world.Attach(man, new LetFall());
        Run(world, TicksPerSecond / 4);
        world.Request(_life.Kill, new Kill(man));
        Run(world, 2);
        Assert.IsTrue(world.View.Has(man, _falls.Falling));
        float height = BonesOf(world, man)[0].Position.Y;

        Run(world, 3);

        Assert.IsLessThan(height, BonesOf(world, man)[0].Position.Y);
    }

    [TestMethod]
    public void WhoeverDiesFallsAlsoIfTheGameFailsToSayWhichClipTheyPlay()
    {
        World world = Create();
        EntityId fencer = world.Create(_entities.Make(new DefinitionId("fencer"), new NavigationPlace(Vector3.Zero)));
        world.Step();
        _isUnsure = true;

        world.Request(_life.Kill, new Kill(fencer));
        world.Step();

        Assert.HasCount(1, world.Errors);
        Assert.IsTrue(world.View.Has(fencer, _falls.Falling));
    }

    [TestMethod]
    public void WhoeverDiesInTheMiddleOfAClipFallsOnFromItsPoseAndOnlyTheLimbKeepsItsSpeed()
    {
        World world = Create();
        EntityId fencer = world.Create(_entities.Make(new DefinitionId("fencer"), new NavigationPlace(Vector3.Zero)));
        world.Step();
        _clip = new("swing", 0.1f, 1, false);
        world.Request(_life.Kill, new Kill(fencer));
        world.Step();
        Vector3 root = BonesOf(world, fencer)[0].Position;
        float first = Swung();
        Run(world, 2);

        Assert.AreEqual(0.8f, first, 0.3f);
        Assert.IsGreaterThan(first + 0.1f, Swung());
        Run(world, 6 * TicksPerSecond);
        Assert.IsLessThan(1.2f, Vector2.Distance(new(root.X, root.Z), new(RootOf(world, fencer).X, RootOf(world, fencer).Z)));

        // How far the left leg is turned from hanging down, about the axis of its swing.
        float Swung()
        {
            Vector3 along = Vector3.Transform(Vector3.UnitY, BonesOf(world, fencer)[3].Orientation);
            return MathF.Atan2(-along.Z, -along.Y);
        }
    }

    // Half a second in which the left leg turns.
    private static string Turning(float radiansPerSecond)
    {
        Quaternion down = new(0, 0, 1, 0);
        return ClipPoses.ToText(
            [.. Enumerable.Range(0, 16).SelectMany(pose => new BonePose[]
            {
                new(new(0, 1, 0), Quaternion.Identity),
                new(default, Quaternion.Identity),
                new(default, Quaternion.Identity),
                new(default, Quaternion.CreateFromAxisAngle(Vector3.UnitX, radiansPerSecond * pose / 30) * down),
                new(default, down),
            })],
            5);
    }

    [TestMethod]
    public void WhoeverIsRevivedWhereTheyFellAgainstAWallWalksAway()
    {
        Vector3[] vertices =
        [
            new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20),
            new(2, 0, -20), new(2, 0, 20), new(2, 3, 20), new(2, 3, -20), new(3, 0, -20), new(3, 0, 20), new(3, 3, 20), new(3, 3, -20),
        ];
        int[] triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7, 7, 6, 10, 7, 10, 11, 9, 8, 11, 9, 11, 10];
        NavigationMesh mesh = NavigationMesh.Build(
            new NavigationGeometry { Vertices = vertices, Triangles = triangles, TriangleLayers = [1, 1, 0, 0, 0, 0, 0, 0] }, new NavigationMeshSettings());
        World world = new(_schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(mesh), physics: Physics(vertices, triangles));

        EntityId man = KillWithPush(world, new Vector3(1, 0, 0), new Vector3(80, 0, 0));
        Assert.IsGreaterThan(1.75f, RootOf(world, man).X, "it lies closer to the wall than anybody can stand");

        ReviveAndWalk(world, man, new Vector3(-3, 0, 0));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABodyThatSlidesThroughAClosedDoorIsRevivedOnItsOwnSide(bool isVolume)
    {
        DotRecastNavigator navigator = new(Floor);
        World world = new(_schema, TicksPerSecond, seed: 1, navigator: navigator, physics: Physics());
        (Vector3 middle, Vector3 size) = (new(2, 1.5f, 0), new(0.2f, 3, 40));
        if (isVolume)
        {
            world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(size), middle), Rules = [new Mechanism(["closed", "open"], seconds: 0.3f), new Blocks(["closed"])] });
        }
        else
        {
            navigator.SetObstacle(1, new(middle, size, 0));
        }

        EntityId man = KillWithPush(world, new Vector3(1, 0, 0), new Vector3(400, 0, 0));
        Assert.IsGreaterThan(2.5f, RootOf(world, man).X, "it lies behind the door");
        Assert.IsLessThan(2, world.View.GetPlace(man).Position.X);

        ReviveAndWalk(world, man, new Vector3(-3, 0, 0));
    }

    [TestMethod]
    public void WhoeverIsRevivedWhereSomebodyStandsIsSetDownBesideThem()
    {
        World world = new(_schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(Floor), physics: Physics());
        EntityId man = KillWithPush(world, Vector3.Zero, default);
        EntityId other = world.Create(_entities.Make(new DefinitionId("man"), world.View.GetPlace(man)));
        world.Step();

        world.Request(_life.Revive, new Revive(man, 50));
        world.Step();

        Assert.IsGreaterThan(0.59f, Vector3.Distance(world.View.GetPlace(man).Position, world.View.GetPlace(other).Position));
        Assert.IsTrue(world.BodyChanges.Single(change => change.Body == man).Causes.HasFlag(BodyChangeCauses.Put));
    }

    [TestMethod]
    public void WhoeverGoesDownAndGetsUpAgainStaysWhereTheyAre()
    {
        World world = new(_schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(Floor), physics: Physics());
        EntityId archer = world.Create(_entities.Make(new DefinitionId("archer"), new NavigationPlace(Vector3.Zero)));
        world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(0.2f, 0, 0))));
        world.Step();
        NavigationPlace place = world.View.GetPlace(archer);

        world.Request(_life.Strike, new Strike(archer, archer, new BlowNumbers([new HarmRange(default, 1000, 1000, 1)])));
        world.Step();
        Assert.AreEqual((LifeCondition.Down, place), (_life.GetCondition(world.View, archer), world.View.GetPlace(archer)));
        world.Request(_life.Heal, new Heal(archer, 50));
        world.Step();
        Assert.AreEqual((LifeCondition.Up, place), (_life.GetCondition(world.View, archer), world.View.GetPlace(archer)));
    }

    private EntityId KillWithPush(World world, Vector3 at, Vector3 push)
    {
        EntityId man = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(at)));
        world.Step();
        world.Request(_life.Strike, new Strike(man, man, new BlowNumbers([new HarmRange(default, 1000, 1000, 1)])) { Push = push });
        for (world.Step(); world.View.Has(man, _falls.Falling); world.Step())
        {
        }
        Assert.IsTrue(world.View.Has(man, _falls.Fallen));
        return man;
    }

    private Vector3 RootOf(World world, EntityId body) => world.View.Has(body, _falls.Fallen) ? BonesOf(world, body)[0].Position : default;

    private static BonePose[] BonesOf(World world, EntityId body)
    {
        BonePose[] bones = new BonePose[RagdollMotion.MostBones];
        Assert.IsTrue(world.View.TryReadBones(body, bones, out int count));
        return bones[..count];
    }

    private void ReviveAndWalk(World world, EntityId man, Vector3 to)
    {
        world.Request(_life.Revive, new Revive(man, 50));
        world.Step();
        world.Attach(man, new Walk(new NavigationPlace(to), speed: 3));
        for (int step = 0; step < 4 * TicksPerSecond; step++)
        {
            world.Step();
        }
        Assert.AreEqual(0, Vector3.Distance(to, world.View.GetPlace(man).Position), 0.1f);
    }

    [TestMethod]
    public void ABodyKilledWhileItRunsFallsOnAlongItsRun()
    {
        World world = new(_schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(Floor), physics: Physics());
        EntityId runner = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(-10, 0, -5)), MathF.PI / 2));
        EntityId stander = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(-10, 0, 5)), MathF.PI / 2));
        world.Attach(runner, new Walk(new NavigationPlace(new Vector3(15, 0, -5)), speed: 6));
        for (int step = 0; step < TicksPerSecond; step++)
        {
            world.Step();
        }
        float runnerAt = world.View.GetPlace(runner).Position.X;
        world.Request(_life.Kill, new Kill(runner));
        world.Request(_life.Kill, new Kill(stander));
        world.Step();
        for (int step = 0; step < 8 * TicksPerSecond && (world.View.Has(runner, _falls.Falling) || world.View.Has(stander, _falls.Falling)); step++)
        {
            world.Step();
        }

        Assert.IsGreaterThan(RootOf(world, stander).X - -10 + 1, RootOf(world, runner).X - runnerAt);
    }

    // The floor is as high below the ride, so that both fall onto the same.
    [TestMethod]
    public void ABodyFallsOnAPlatformThatMovesAsItDoesOnTheFloorAndThenRidesAsItLies()
    {
        World world = Create();
        EntityId rider = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(-10, 0, 0))));
        EntityId still = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(-10, 0, 10))));
        EntityId platform = world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new Vector3(6, 2, 6)), new Vector3(-10, 0.5f, 0)) });
        world.Step();
        world.Request(_life.Kill, new Kill(rider));
        world.Request(_life.Kill, new Kill(still));
        float at = -10;
        float facing = 0;
        void Ride(float meters, float turn)
        {
            (at, facing) = (at + meters, facing + turn);
            world.MovePlatform(new(platform, new(at, 0.5f, 0), facing));
            world.Step();
        }

        for (int step = 0; step < 6 * TicksPerSecond; step++)
        {
            Ride(0.05f, turn: 0);
            AssertAlike(BonesOf(world, still), BonesOf(world, rider), within: 0.05f);
        }
        Assert.IsTrue(world.View.Has(rider, _falls.Fallen));
        for (int step = 0; step < TicksPerSecond; step++)
        {
            Ride(0.05f, turn: 0.05f);
        }

        AssertAlike(BonesOf(world, still), BonesOf(world, rider), within: 0.05f);

        void AssertAlike(BonePose[] stay, BonePose[] ride, float within)
        {
            for (int bone = 0; bone < stay.Length; bone++)
            {
                Vector3 seen = Vector3.Transform(ride[bone].Position - new Vector3(at, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -facing));
                Assert.AreEqual(0, Vector3.Distance(stay[bone].Position - new Vector3(-10, 0, 10), seen), within, $"bone {bone} at {at} m");
            }
        }
    }

    [TestMethod]
    public void WhoFallsOnAPlatformStaysOnTheDeckAndNotOnTheFloorBelow()
    {
        World world = Create();
        EntityId rider = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(0, 1.5f, 0))));
        EntityId platform = world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new Vector3(3, 2, 3)), new Vector3(0, 2, 0)) });
        world.Step();
        world.Request(_life.Kill, new Kill(rider));
        for (int step = 1; step <= TicksPerSecond; step++)
        {
            world.MovePlatform(new(platform, new(0, 2 + (0.01f * step), 0)));
            world.Step();
        }

        Assert.AreEqual(1.8f, world.View.GetPlace(rider).Position.Y, 1e-3f);
    }

    [TestMethod]
    public void AFallThatWasSavedGoesOnAsInTheWorldThatSavedIt()
    {
        World live = Create();
        EntityId man = live.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(0, 0, 0)), 1));
        live.Step();
        live.Request(_life.Kill, new Kill(man));
        for (int step = 0; step < 8; step++)
        {
            live.Step();
        }
        Assert.IsTrue(live.View.Has(man, _falls.Falling), "it falls when it is saved");
        World loaded = World.Load(_schema, Save(live), physics: Physics());

        for (int step = 0; step < 6 * TicksPerSecond; step++)
        {
            live.Step();
            loaded.Step();
            Assert.AreEqual(live.View.GetPlace(man), loaded.View.GetPlace(man), $"step {step}");
        }

        Assert.IsTrue(live.View.TryGet(man, _falls.Fallen, out FallenPose one));
        Assert.IsTrue(loaded.View.TryGet(man, _falls.Fallen, out FallenPose other));
        Assert.AreSequenceEqual(one.AsSpan().ToArray(), other.AsSpan().ToArray());
        CollectionAssert.AreEqual(Save(live), Save(loaded));
    }

    [TestMethod]
    public void ASaveOfAFallWithAMotionOrAPoseThatIsNotValidIsRefused()
    {
        World world = Create();
        EntityId man = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(0, 0, 0)), 1));
        world.Step();
        BoneMotion bone = new(Vector3.Zero, Quaternion.Identity, Vector3.Zero, Vector3.Zero);
        world.Store.Set(man, _falls.Falling, new Falling(1) { Motion = new RagdollMotion([bone, bone with { Velocity = new(float.NaN, 0, 0) }]) });
        Assert.ThrowsExactly<InvalidDataException>(() => World.Load(_schema, Save(world), physics: Physics()));

        world.Store.Clear(man, _falls.Falling);
        world.Store.Set(man, _falls.Fallen, new FallenPose([new BonePose(Vector3.Zero, default)]));
        Assert.ThrowsExactly<InvalidDataException>(() => World.Load(_schema, Save(world), physics: Physics()));
    }

    [TestMethod]
    public void ADeathThatLandedBeforeASaveFallsAsInTheWorldThatSavedIt()
    {
        World live = Create();
        EntityId man = live.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(0, 0, 0)), 1));
        live.Step();
        live.Request(_life.Kill, new Kill(man));
        live.Land();
        World loaded = World.Load(_schema, Save(live), physics: Physics());

        GoOnAlike(live, loaded, man);
    }

    [TestMethod]
    public void ARevivalThatLandedBeforeASaveEndsTheFallAsInTheWorldThatSavedIt()
    {
        World live = Create();
        EntityId man = live.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(0, 0, 0)), 1));
        live.Step();
        live.Request(_life.Kill, new Kill(man));
        for (int step = 0; step < 8; step++)
        {
            live.Step();
        }
        live.Request(_life.Revive, new Revive(man, 50));
        live.Land();
        World loaded = World.Load(_schema, Save(live), physics: Physics());

        GoOnAlike(live, loaded, man);
        Assert.IsFalse(live.View.IsRagdoll(man));
    }

    [TestMethod]
    public void ABodyThatIsRemovedWhileItFallsFallsNoMore()
    {
        World live = Create();
        EntityId man = live.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(0, 0, 0)), 1));
        EntityId other = live.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(4, 0, 0)), 1));
        EntityId third = live.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(-4, 0, 0)), 1));
        live.Step();
        live.Request(_life.Kill, new Kill(man));
        live.Request(_life.Kill, new Kill(other));
        live.Step();
        live.Request(_life.Kill, new Kill(third));
        live.Remove(third);
        live.Step();
        live.Remove(man);
        live.Step();
        Assert.IsFalse(live.View.IsRagdoll(man));
        Assert.IsFalse(live.View.IsRagdoll(third));
        World loaded = World.Load(_schema, Save(live), physics: Physics());

        GoOnAlike(live, loaded, other);
    }

    [TestMethod]
    public void ABodyThatIsPutElsewhereWhileItFallsComesToRestThereAsItWouldHaveBefore()
    {
        World stays = Create();
        World put = Create();
        EntityId man = default;
        foreach (World world in (World[])[stays, put])
        {
            man = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(-5, 0, 0)), 0));
            world.Step();
            world.Request(_life.Kill, new Kill(man));
            Run(world, 5);
            Assert.IsTrue(world.View.Has(man, _falls.Falling));
        }
        Vector3 before = put.View.GetPlace(man).Position;
        put.PutBodies([new BodyPlacement(man, new NavigationPlace(before + new Vector3(10, 0, 0)))]);
        Run(stays, 6 * TicksPerSecond);
        Run(put, 6 * TicksPerSecond);

        BonePose[] bones = new BonePose[RagdollMotion.MostBones];
        Assert.IsTrue(put.View.TryReadBones(man, bones, out _));
        Vector3 place = put.View.GetPlace(man).Position;
        Assert.IsLessThan(0.3f, Vector3.Distance(stays.View.GetPlace(man).Position + new Vector3(10, 0, 0), place));
        Assert.IsLessThan(0.3f, Math.Abs(bones[0].Position.X - place.X));
    }

    [TestMethod]
    public void ABodyThatGoesAwayWhileItFallsLiesWhereItWas()
    {
        World world = Create();
        EntityId man = world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(0, 0, 0)), 1));
        world.Step();
        world.Request(_life.Kill, new Kill(man));
        for (int step = 0; step < 4; step++)
        {
            world.Step();
        }
        world.Leave(man);
        NavigationPlace left = world.View.GetPlace(man);
        world.Step();
        world.Step();

        Assert.AreEqual(left, world.View.GetPlace(man));
        Assert.IsFalse(world.View.IsRagdoll(man), "it does not stand still in the middle of its fall");
    }

    [TestMethod]
    public void ABodyThatFallsAfterASaveInWhichNoneFellFallsAsInTheWorldThatSavedIt()
    {
        World live = Create();
        EntityId first = live.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(0, 0, 0)), 1));
        EntityId second = live.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(4, 0, 0)), 1));
        live.Step();
        live.Request(_life.Kill, new Kill(first));
        for (int step = 0; step < 10 * TicksPerSecond && !live.View.Has(first, _falls.Fallen); step++)
        {
            live.Step();
        }
        World loaded = World.Load(_schema, Save(live), physics: Physics());
        live.Request(_life.Kill, new Kill(second));
        loaded.Request(_life.Kill, new Kill(second));

        GoOnAlike(live, loaded, second);
    }

    [TestMethod]
    public void NobodyOfManyWhoDieAtAlmostTheSameTimeStaysOnTheirFeet()
    {
        World world = Create();
        List<EntityId> men = [];
        for (int one = 0; one < 41; one++)
        {
            men.Add(world.Create(_entities.Make(new DefinitionId("man"), new NavigationPlace(new Vector3(((one % 8) * 2) - 8, 0, ((one / 8) * 2) - 5)))));
        }
        world.Step();
        foreach (EntityId[] together in men.Take(40).Chunk(20))
        {
            foreach (EntityId man in together)
            {
                world.Request(_life.Kill, new Kill(man));
            }
            world.Step();
        }
        Assert.AreEqual(32, men.Count(world.View.IsRagdoll));

        Run(world, 3 * TicksPerSecond);
        Assert.AreEqual(32, men.Count(man => world.View.Has(man, _falls.Falling)));
        world.Request(_life.Kill, new Kill(men[40]));
        world.Step();
        Assert.IsTrue(world.View.Has(men[40], _falls.Falling), "there is no room for one who dies later");

        Run(world, 6 * TicksPerSecond);
        BonePose[] poses = new BonePose[RagdollMotion.MostBones];
        Assert.AreEqual(0, men.Count(man => world.View.TryReadBones(man, poses, out _) && poses[2].Position.Y > 0.6f));
        Assert.AreEqual(33, men.Count(world.View.IsRagdoll));
    }

    public void Dispose()
    {
        foreach (IDisposable one in Enumerable.Reverse(_physics))
        {
            one.Dispose();
        }
    }

    private static void GoOnAlike(World live, World loaded, EntityId body)
    {
        for (int step = 0; step < 6 * TicksPerSecond; step++)
        {
            live.Step();
            loaded.Step();
            Assert.AreEqual(live.View.GetPlace(body), loaded.View.GetPlace(body), $"step {step}");
            Assert.AreEqual(live.View.IsRagdoll(body), loaded.View.IsRagdoll(body), $"step {step}");
        }
        CollectionAssert.AreEqual(Save(live), Save(loaded));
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

    private World CreateWithGhost(out EntityId ghost)
    {
        World world = Create();
        ghost = world.Create(_entities.Make(new DefinitionId("ghost"), new NavigationPlace(Vector3.Zero)));
        world.Step();
        return world;
    }

    private static void Run(World world, int steps)
    {
        for (; steps > 0; steps--)
        {
            world.Step();
        }
    }

    private World Create() => new(_schema, TicksPerSecond, seed: 1, physics: Physics());

    private WorldPhysics Physics() => Physics([new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)], [0, 1, 2, 0, 2, 3]);

    private WorldPhysics Physics(Vector3[] vertices, int[] triangles)
    {
        BepuSolidGround ground = new();
        ground.Add(1, vertices, triangles, default, Quaternion.Identity);
        IRagdollWorld ragdolls = new BepuRagdollProvider().Create(ground);
        _physics.Add(ground);
        _physics.Add(ragdolls);
        return new WorldPhysics(ground, Ragdolls: ragdolls);
    }
}
