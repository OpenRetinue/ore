// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Projectiles;

[TestClass]
public sealed class ProjectileTests : IDisposable
{
    // Tells what it hears, and does something about a hit.
    private sealed record Teller(string Name) : RuleParameters
    {
        public string Does { get; init; } = "";
    }

    private sealed class TellerRule(List<string> told, Func<Life> life, List<EntityId> people)
        : Rule<Teller>, IReactTo<ProjectileHit>, IReactTo<ProjectileExpired>, IReactInRole<ProjectileHit, AsSource>
    {
        private readonly List<string> _told = told;
        private readonly Func<Life> _life = life;
        private readonly List<EntityId> _people = people;

        public void React(RuleContext rule, in ProjectileHit happened)
        {
            string what = happened.Body == default ? $"piece {happened.Piece}" : $"{_people.IndexOf(happened.Body)}";
            _told.Add(string.Create(CultureInfo.InvariantCulture, $"{Parameters(rule).Name}: {what} at {happened.Point.X:0.0}"));
            switch (Parameters(rule).Does)
            {
                case "kill all":
                    foreach (EntityId one in _people)
                    {
                        rule.Request(_life().Kill, new Kill(one));
                    }
                    break;
                case "remove them":
                    rule.Remove(happened.Body);
                    break;
                case "send them away":
                    rule.Leave(happened.Body);
                    break;
                case "remove":
                    rule.Remove(happened.Projectile);
                    break;
                case "bounce":
                    rule.ChangeProjectile(new ChangeProjectile(happened.Projectile, ProjectileBounce.Reflect(happened.Velocity, happened.Normal, elasticity: 1, friction: 0)));
                    break;
                case "strike":
                    rule.Request(_life().Strike, new Strike(happened.Body, default, new BlowNumbers([new HarmRange(default, 10, 10)]))
                    {
                        Means = happened.Projectile,
                        HasLeft = true,
                        Push = happened.Push,
                    });
                    break;
                case "throw back":
                    rule.ChangeProjectile(new ChangeProjectile(happened.Projectile, -happened.Velocity)
                    {
                        Shooter = rule.Owner,
                        Target = happened.Shooter,
                    });
                    break;
            }
        }

        public void React(RuleContext rule, in ProjectileExpired happened) => _told.Add($"{Parameters(rule).Name}: expired");

        public void ReactInRole(RuleContext rule, in ProjectileHit happened, AsSource role) =>
            _told.Add($"{Parameters(rule).Name}: shot it");
    }

    private sealed record Shield : RuleParameters;

    // Takes half of every push, and tells what comes of it.
    private sealed class ShieldRule(List<string> told) : Rule<Shield>, IReplace<HarmOutcome>, IReactTo<Struck>
    {
        private readonly List<string> _told = told;

        public ReplaceStage Stage => ReplaceStage.Absorb;

        public HarmOutcome Replace(RuleAnswer rule, in HarmOutcome outcome, Role role) => outcome with { Push = outcome.Push / 2 };

        public void React(RuleContext rule, in Struck happened) =>
            _told.Add(string.Create(CultureInfo.InvariantCulture, $"pushed by {happened.Outcome.PushVelocity.X:0.00}"));
    }

    private sealed class Eighty : Value<Mass>
    {
        protected internal override void Describe(in Mass question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in Mass question, WorldView world) => 80;
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    // Counts what the searches for bodies come upon.
    private sealed class CountingIndexes : ISpatialIndexProvider
    {
        public int Found { get; set; }

        public ISpatialIndex CreateIndex() => new Index(this);

        private sealed class Index(CountingIndexes counts) : ISpatialIndex
        {
            private readonly ScanSpatialIndex _all = new();

            public void Add(ulong key, in BoundingBox bounds, int layer) => _all.Add(key, bounds, layer);

            public void Move(ulong key, in BoundingBox bounds) => _all.Move(key, bounds);

            public void Remove(ulong key) => _all.Remove(key);

            public void FindOverlaps<TFound>(in BoundingBox bounds, uint layerMask, ref TFound found)
                where TFound : struct, ISpatialIndexFound
            {
                Counter<TFound> counter = new(counts, found);
                _all.FindOverlaps(bounds, layerMask, ref counter);
                found = counter.Teller;
            }
        }

        private struct Counter<TFound>(CountingIndexes counts, TFound teller) : ISpatialIndexFound
            where TFound : struct, ISpatialIndexFound
        {
            public TFound Teller = teller;

            public void Found(ulong key, in BoundingBox bounds)
            {
                counts.Found++;
                Teller.Found(key, bounds);
            }
        }
    }

    private static readonly CylinderShape Person = new(0.3f, 1.8f);

    private readonly List<string> _told = [];
    private readonly List<EntityId> _people = [];
    private readonly BepuSolidGround _floor = new();
    private readonly SolidObstacles _ground;
    private readonly RuleSchema _schema;
    private readonly Life _life;
    private World _world;

    public ProjectileTests()
    {
        // A floor at -10 whose triangles have an edge where much of this happens.
        _floor.Add(
            1, [new(-100, 0, -100), new(100, 0, -100), new(100, 0, 100), new(-100, 0, 100)], [0, 2, 1, 0, 3, 2], new(0, -10, 0), Quaternion.Identity);
        _ground = new SolidObstacles(_floor);
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Hundred(), mass: new Eighty());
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
            AgentTypes = [],
        });
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddRule("teller", 1, new TellerRule(_told, () => _life!, _people));
        rules.AddRule("shield", 1, new ShieldRule(_told));
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1, physics: new(_ground)) { ThrowsOnRuleError = true };
    }

    public void Dispose() => _floor.Dispose();

    [TestMethod]
    public void FirstOnTheWayIsStruckAndTheShooterAndTheTargetHearOfIt()
    {
        EntityId shooter = CreateAt(0, new Teller("shooter"));
        EntityId target = CreateAt(8, new Teller("target"));
        CreateAt(5, new Teller("between"));
        // Dead, and so passed.
        _world.Request(_life.Kill, new Kill(CreateAt(3)));
        _world.Step();
        EntityId arrow = Shoot(100, new Teller("arrow"), shot => shot with { Shooter = shooter, Target = target });
        _world.Step();

        AssertTold("arrow: 2 at 4.7", "between: 2 at 4.7", "target: 2 at 4.7", "shooter: shot it");
        Assert.IsFalse(_world.Exists(arrow));
        ProjectileChange change = _world.ProjectileChanges.Single();
        Assert.AreEqual(ProjectileChangeCauses.New | ProjectileChangeCauses.Hit | ProjectileChangeCauses.Gone, change.Causes);
        Assert.AreEqual(0.47f, change.Fraction, 1e-3f);
        Assert.AreEqual(4.7f, change.Position.X, 1e-3f);
        Assert.AreEqual(_people[2], change.Body);
        Assert.AreEqual(-1, change.Normal.X, 1e-3f);
        Assert.AreEqual(100, change.Velocity.X);
        _world.Step();
        Assert.IsEmpty(_world.ProjectileChanges);
    }

    [TestMethod]
    public void AnArcIsExactWhateverTheStepAndEndsAtTheGround()
    {
        Vector3 from = new(0, 1, 0);
        EntityId arrow = Shoot(10, new Teller("arrow"), shot => shot with { Gravity = 10 });
        Run(10);
        Vector3 position = _world.View.GetProjectile(arrow).Position;
        Assert.AreEqual(0, Vector3.Distance(from + new Vector3(10, -5, 0), position), 1e-3f);
        Assert.AreEqual(4, _world.View.GetProjectile(arrow).Seconds, 1e-4f);
        Run(10);
        // It falls eleven metres in the root of 2.2 seconds.
        AssertTold("arrow: piece 1 at 14.8");
    }

    [TestMethod]
    public void TimeEndsAndTheTargetHearsOfTheMiss()
    {
        EntityId target = CreateAt(3, new Teller("target"));
        _world.Step();
        _world.Create(new NewEntity
        {
            Projectile = new Projectile(new(0, 5, 0), new(10, 0, 0), seconds: 0.3f) { Target = target },
            Rules = [new Teller("arrow")],
        });
        Run(2);
        AssertTold();
        _world.Step();
        AssertTold("arrow: expired", "target: expired");
        Assert.AreEqual(ProjectileChangeCauses.Gone, _world.ProjectileChanges.Single().Causes);
    }

    [TestMethod]
    [DataRow(1, 10, 0f, 1)]
    // Somebody behind them is struck in the same step, or they are.
    [DataRow(1, 100, 0f, 1)]
    [DataRow(0, 100, 0f, 0)]
    // It comes around them again and again.
    [DataRow(2, 10, MathF.PI, 1)]
    public void TheTargetHearsOnceForEachAimThatItHasFlownPast(float aside, float speed, float turnRate, int times)
    {
        EntityId target = CreateAt(turnRate == 0 ? 4.5f : 0, z: aside);
        CreateAt(turnRate == 0 ? 7 : 30);
        List<ProjectilePassed> passed = [];
        using IDisposable listening = _world.Events.Listen<ProjectilePassed>(told => passed.Add(told.Event));
        EntityId bolt = Shoot(speed, rule: null, shot => shot with { Target = target, TurnRate = turnRate == 0 ? null : turnRate, PassesThrough = aside == 0 ? 1 : 0 });
        Run(45);
        _world.Events.Deliver();
        Assert.HasCount(times, passed);
        if (turnRate > 0)
        {
            _world.ChangeProjectile(new(bolt) { Target = target, Seconds = 5 });
            Run(45);
            _world.Events.Deliver();
            Assert.HasCount(2, passed);
        }
        else if (times > 0)
        {
            Assert.AreEqual(4.5f, passed[0].Point.X, 1e-3f);
            Assert.AreEqual(0.7f, passed[0].Distance, 1e-3f);
        }
    }

    [TestMethod]
    [DataRow("time", true)]
    [DataRow("speed", true)]
    [DataRow("target", false)]
    [DataRow("velocity", false)]
    public void ItIsStillPastItsTargetUnlessItIsAimedAnew(string changes, bool isPast)
    {
        EntityId target = CreateAt(4.5f, z: 1);
        List<ProjectileExpired> expired = [];
        using IDisposable listening = _world.Events.Listen<ProjectileExpired>(told => expired.Add(told.Event));
        EntityId bolt = Shoot(10, rule: null, shot => shot with { Target = target });
        Run(6);
        _world.ChangeProjectile(changes switch
        {
            "time" => new(bolt) { Seconds = 0.3f },
            "speed" => new(bolt) { Seconds = 0.3f, Acceleration = new(1, 12), Shooter = target },
            "target" => new(bolt) { Seconds = 0.3f, Target = target },
            _ => new(bolt, new(0, 10, 0)) { Seconds = 0.3f },
        });
        Run(4);
        _world.Events.Deliver();
        Assert.AreEqual(isPast, expired.Distinct().Single().IsPastTarget);
    }

    [TestMethod]
    public void ItEndsWhereTheLoadedGroundEnds()
    {
        Vector3[] floor = [new(0, 0, -4), new(0, 0, 4), new(16, 0, 4), new(16, 0, -4)];
        DotRecastNavigator navigator = new(NavigationMesh.BuildRegions(
            new Dictionary<string, NavigationGeometry> { ["west"] = new() { Vertices = floor, Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] } },
            new NavigationMeshSettings()).Single());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1, navigator: navigator, physics: new(_ground)) { ThrowsOnRuleError = true };
        _world.Create(new NewEntity { Projectile = new Projectile(new(2, 5, 0), new(10, 0, 0), seconds: 5), Rules = [new Teller("arrow")] });
        Run(13);
        AssertTold();

        Run(2);

        AssertTold("arrow: expired");
    }

    [TestMethod]
    public void ItEndsWhereItIsWhenTheGroundUnderItGoes()
    {
        Vector3[] floor = [new(0, 0, -4), new(0, 0, 4), new(16, 0, 4), new(16, 0, -4)];
        DotRecastNavigator navigator = new(NavigationMesh.BuildRegions(
            new Dictionary<string, NavigationGeometry> { ["west"] = new() { Vertices = floor, Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] } },
            new NavigationMeshSettings()).Single());
        _world = new World(_schema, ticksPerSecond: 10, seed: 1, navigator: navigator, physics: new(_ground)) { ThrowsOnRuleError = true };
        _world.Create(new NewEntity { Projectile = new Projectile(new(2, 1, 0), new(10, 0, 0), seconds: 5), Rules = [new Teller("arrow")] });
        CreateAt(7.6f);
        Run(5);
        AssertTold();

        _world.ChangeGround(() => navigator.Remove("west"));
        Run(1);

        AssertTold("arrow: expired");
    }

    [TestMethod]
    public void ABodyIsMetOnItsOwnWayUnlessItWasPut()
    {
        // It crosses the line of the shot in the same step, and is away from it before and after.
        EntityId runner = CreateAt(5, z: -5);
        _world.Step();
        _world.Attach(runner, new Fling(0, 10, 0.1f));
        Shoot(100, new Teller("arrow"));
        _world.Step();
        AssertTold("arrow: 0 at 4.8");

        _world.PutBodies([new(runner, At(5, 5))]);
        _world.Step();
        _world.PutBodies([new(runner, At(5, -5))]);
        Shoot(100, new Teller("arrow"));
        _world.Step();
        AssertTold();
    }

    // They run along the line of the shots, and are farther on it at the end of the step.
    [TestMethod]
    [DataRow("remove them")]
    [DataRow("send them away")]
    public void WhoeverRunsFastAndIsGoneAfterAShotIsNotStruckByTheNextOfTheSameStep(string does)
    {
        EntityId runner = CreateAt(5);
        _world.Step();
        _world.Attach(runner, new Fling(MathF.PI / 2, 4, 0.1f));
        Shoot(100, new Teller("first") { Does = does });
        Shoot(100, new Teller("second"));
        _world.Step();

        AssertTold("first: 0 at 7.8");
    }

    [TestMethod]
    public void ItGoesThroughAsManyAsItSaysAndWhoeverAReactionHasKilledIsPassed()
    {
        CreateAt(2);
        CreateAt(4);
        CreateAt(6);
        Shoot(100, new Teller("arrow"), shot => shot with { PassesThrough = 1 });
        _world.Step();
        AssertTold("arrow: 0 at 1.7", "arrow: 1 at 3.7");

        Shoot(100, new Teller("arrow") { Does = "remove" }, shot => shot with { PassesThrough = 1 });
        _world.Step();
        AssertTold("arrow: 0 at 1.7");
        Assert.AreEqual(1.7f, _world.ProjectileChanges.Single().Position.X, 1e-3f);

        Shoot(100, new Teller("arrow") { Does = "kill all" }, shot => shot with { PassesThrough = 5 });
        _world.Step();
        AssertTold("arrow: 0 at 1.7");
    }

    [TestMethod]
    public void ItGoesOnFromAWallInTheNextStep()
    {
        _ground.Set(7, new BoxShape(new(1, 20, 20), Quaternion.Identity), new(4.5f, 0, 0));
        EntityId ball = Shoot(50, new Teller("ball") { Does = "bounce" });
        _world.Step();
        AssertTold("ball: piece 7 at 4.0");
        Assert.AreEqual(ProjectileChangeCauses.New | ProjectileChangeCauses.Hit, _world.ProjectileChanges.Single().Causes);
        _world.Step();
        AssertTold();
        Assert.AreEqual(-1, _world.View.GetProjectile(ball).Position.X, 0.01f);
    }

    // From 5 m above the floor, which it reaches with 10 m/s. The heights are the highest places after each bounce.
    [TestMethod]
    [DataRow(1f, new[] { -5f, -5f, -5f })]
    [DataRow(0.5f, new[] { -8.75f, -9.69f, -9.92f })]
    public void ItHopsAlongTheGroundAsHighAsItsElasticityLetsItAndThenEndsOnce(float elasticity, float[] heights)
    {
        List<float> highest = [];
        _world.Events.Listen<ProjectileBounced>(_ => highest.Add(float.MinValue));
        EntityId ball = Shoot(1, new Teller("ball"), shot => new Projectile(new(0, -5, 0), shot.Velocity, seconds: 20) { Gravity = 10, Bounces = new(3) { Elasticity = elasticity } });
        int steps = 0;
        do
        {
            _world.Step();
            _world.Events.Deliver();
            Assert.IsLessThan(200, ++steps);
            if (highest.Count > 0 && _world.View.TryGetProjectile(ball, out Projectile flying))
            {
                // What it still climbs or has fallen since, so that the steps do not matter.
                highest[^1] = Math.Max(highest[^1], flying.Position.Y + (flying.Velocity.Y * flying.Velocity.Y / 20));
            }
        }
        while (_world.Exists(ball));

        Assert.HasCount(3, highest);
        for (int index = 0; index < 3; index++)
        {
            Assert.AreEqual(heights[index], highest[index], 0.05f);
        }
        Assert.HasCount(1, _told);
    }

    [TestMethod]
    public void ItComesBackFromAWallAndIsSavedWithTheBouncesThatItHasLeft()
    {
        _ground.Set(7, new BoxShape(new(1, 20, 20), Quaternion.Identity), new(4.5f, 0, 0));
        _ground.Set(8, new BoxShape(new(1, 20, 20), Quaternion.Identity), new(-3, 0, 0));
        EntityId ball = Shoot(30, new Teller("ball"), static shot => shot with { Bounces = new(2) });
        Run(2);
        AssertTold();
        Assert.AreEqual(4, _world.View.GetProjectile(ball).DeflectedAt!.Value.X, 1e-3f);
        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()), physics: new(_ground));
        Run(2);
        Assert.AreEqual(-2, _world.View.GetProjectile(ball).Position.X, 0.01f);
        Run(10);
        // The second wall sends it back to the first, where it ends.
        AssertTold("ball: piece 7 at 4.0");
    }

    [TestMethod]
    // Straight down and almost along the floor, at its edges and in the middle, also far from the origin.
    [DataRow(0f, -50f, 0f)]
    [DataRow(50f, -1f, 0f)]
    [DataRow(50f, -1f, 93.3f)]
    [DataRow(50f, -0.05f, 93.3f)]
    public void ItLeavesTheGroundThatItStruck(float ahead, float down, float z)
    {
        EntityId ball = _world.Create(new NewEntity
        {
            Projectile = new Projectile(new(-90, -10 - (down / 20), z), new(ahead, down, 0), seconds: 5),
            Rules = [new Teller("ball") { Does = "bounce" }],
        });
        Run(10);
        Assert.HasCount(1, _told);
        Assert.AreEqual(-10 - (down * 0.9f), _world.View.GetProjectile(ball).Position.Y, 0.2f);
    }

    [TestMethod]
    public void ItStaysAboveTheGroundInANarrowCorner()
    {
        // The underside of a slab that rises from the ground towards the ball, struck 0.4 mm above the ground.
        Quaternion slope = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 6);
        _ground.Set(7, new BoxShape(new(20, 1, 20), slope), new Vector3(5, -10, 0) + Vector3.Transform(new(0, 0.5f, 0), slope));
        EntityId ball = _world.Create(new NewEntity
        {
            Projectile = new Projectile(new(3, -9.9996f, 0), new(50, 0, 0), seconds: 5),
            Rules = [new Teller("ball") { Does = "bounce" }],
        });
        _world.Step();
        AssertTold("ball: piece 7 at 5.0");
        Assert.IsGreaterThan(-10, _world.View.GetProjectile(ball).Position.Y);
        _world.Step();
        Assert.IsGreaterThan(-10, _world.View.GetProjectile(ball).Position.Y);
    }

    [TestMethod]
    public void WhoeverThrowsItBackStrikesTheShooterWithIt()
    {
        EntityId shooter = CreateAt(0, new Teller("shooter"));
        CreateAt(5, new Teller("wizard") { Does = "throw back" });
        Shoot(40, rule: null, shot => shot with { Shooter = shooter });
        Run(2);
        AssertTold("wizard: 1 at 4.7", "shooter: shot it");
        Run(2);
        AssertTold("shooter: 0 at 0.3", "wizard: shot it");
    }

    [TestMethod]
    public void ItFollowsNoFasterThanItTurns()
    {
        EntityId target = CreateAt(0, z: 6);
        // It turns by a right angle in half a second, so it comes around in an arc of 3.2 m.
        EntityId bolt = Shoot(10, new Teller("bolt"), shot => shot with { Target = target, TurnRate = MathF.PI, Gravity = 10 });
        Run(2);
        Vector3 velocity = _world.View.GetProjectile(bolt).Velocity;
        Assert.AreEqual(MathF.PI / 5, MathF.Atan2(velocity.Z, velocity.X), 0.01f);
        Run(10);
        Assert.HasCount(1, _told);
        _told.Clear();

        // Who dies is no longer followed.
        bolt = Shoot(10, new Teller("bolt"), shot => shot with { Target = target, TurnRate = MathF.PI });
        _world.Step();
        _world.Request(_life.Kill, new Kill(target));
        _world.Step();
        velocity = _world.View.GetProjectile(bolt).Velocity;
        Run(3);
        Assert.AreEqual(velocity, _world.View.GetProjectile(bolt).Velocity);
    }

    [TestMethod]
    [DataRow(10f, 20f, 20f, 17.5f, 1f)]
    // It has its final speed in the middle of the second step.
    [DataRow(10f, 4f, 40f, 4.45f, 1f)]
    [DataRow(10f, 0f, 20f, 2.5f, 0.5f)]
    [DataRow(10f, 60f, 20f, 20f, 1f)]
    public void ItsSpeedChangesExactlyWhateverTheStep(float speed, float final, float rate, float way, float arrives)
    {
        EntityId bolt = Shoot(speed, rule: null, shot => shot with { Acceleration = new(rate, final), Gravity = 10 });
        Run(10);
        Projectile shot = _world.View.GetProjectile(bolt);
        Assert.AreEqual(0, Vector3.Distance(new(way, 1, 0), shot.Position), 1e-3f);
        Assert.AreEqual(Math.Min(final, speed + rate), shot.Velocity.X, 1e-3f);
        ProjectileAcceleration acceleration = new(rate, final);
        Assert.AreEqual(arrives, acceleration.GetSeconds(speed, way), 1e-3f);
        Assert.AreEqual(final == 0, float.IsPositiveInfinity(acceleration.GetSeconds(speed, way + 0.01f)));
    }

    [TestMethod]
    [DataRow(5f, 50f, 40f, "1 seen, 1 struck", DisplayName = "faster")]
    [DataRow(20f, 20f, 0f, "0 seen, 0 struck", DisplayName = "slower, and it stops before them")]
    public void OneThatChangesItsSpeedIsSeenByWhomeverItWillStrike(float speed, float rate, float final, string expected)
    {
        EntityId other = CreateAt(12);
        _world.Create(new NewEntity { Projectile = new Projectile(new(0, 1, 0), new(speed, 0, 0), seconds: 1) { Acceleration = new(rate, final) }, Rules = [new Teller("bolt")] });
        _world.Step();
        Assert.IsTrue(_world.View.TryGetTarget(other, out TargetShape body));
        List<EntityId> found = [];
        _world.View.FindProjectilesToward(other, body, found);
        Run(9);
        Assert.AreEqual(expected, $"{found.Count} seen, {_told.Count(static one => one.StartsWith("bolt: 0", StringComparison.Ordinal))} struck");
    }

    [TestMethod]
    public void ItStrikesWithTheSpeedThatItHasThere()
    {
        CreateAt(1.5f);
        Shoot(10, new Teller("bolt"), shot => shot with { Acceleration = new(100, 50) });
        _world.Step();
        AssertTold("bolt: 0 at 1.2");
        // The root of 10 squared and twice 100 over 1.2 metres.
        Assert.AreEqual(18.44f, _world.ProjectileChanges.Single().Velocity.X, 0.01f);
    }

    [TestMethod]
    public void ItCanBeToldToFollowLater()
    {
        EntityId target = CreateAt(10, z: 3);
        EntityId missile = _world.Create(new NewEntity
        {
            Projectile = new Projectile(new(0, 1, 0), new(0, 5, 0), seconds: 0.5f) { Target = target },
            Rules = [new Teller("missile")],
        });
        Run(4);
        Assert.AreEqual(3, _world.View.GetProjectile(missile).Position.Y, 1e-3f);
        _world.ChangeProjectile(new(missile) { TurnRate = 6, Acceleration = new(40, 30), Seconds = 3 });
        _world.Step();
        Assert.AreEqual(2.9f, _world.View.GetProjectile(missile).Seconds, 1e-3f);
        Run(12);
        Assert.HasCount(1, _told);
        Assert.StartsWith("missile: 0", _told[0]);
    }

    [TestMethod]
    public void ItCirclesWhoeverWalksAndStrikesOnItsCurveUntilItIsLetGo()
    {
        EntityId mage = CreateAt(0);
        // On the circle between two steps, and away from every straight line between them.
        EntityId other = CreateAt(MathF.Sqrt(2), z: MathF.Sqrt(2));
        _ground.Set(7, new BoxShape(new(0.2f, 20, 20), Quaternion.Identity), new(1, 0, 0));
        ProjectileCircle circle = new(mage, Radius: 2, Height: 1, RadiansPerSecond: 5 * MathF.PI, Angle: 0);
        EntityId orb = _world.Create(new NewEntity
        {
            Projectile = new Projectile(circle.GetPoint(Vector3.Zero), default, seconds: 5) { Circle = circle, Shooter = mage, PassesThrough = 1 },
            Rules = [new Teller("orb")],
        });
        _world.Step();
        Assert.AreEqual(0, Vector3.Distance(new(2, 1, 0), _world.View.GetProjectile(orb).Position), 1e-3f);
        Assert.HasCount(1, _told);
        _told.Clear();

        _world.Attach(mage, new Fling(MathF.PI, 4, 0.2f) { IsEven = true });
        Run(2);
        Assert.AreEqual(0, Vector3.Distance(new(-2, 1, -4), _world.View.GetProjectile(orb).Position), 1e-3f);
        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()), physics: new(_ground));
        _world.Step();
        Assert.AreEqual(0, Vector3.Distance(new(0, 1, -2), _world.View.GetProjectile(orb).Position), 1e-3f);

        _world.ChangeProjectile(new(orb, new Vector3(0, 0, 10)));
        _world.Step();
        Assert.AreEqual(0, Vector3.Distance(new(0, 1, -1), _world.View.GetProjectile(orb).Position), 1e-3f);
        Assert.IsNull(_world.View.GetProjectile(orb).Circle);
        AssertTold();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ItStrikesSomebodyAgainOnlyIfItHasForgottenThem(bool forgets)
    {
        EntityId mage = CreateAt(0);
        EntityId other = CreateAt(2);
        ProjectileCircle circle = new(mage, Radius: 2, Height: 1, RadiansPerSecond: 5 * MathF.PI, Angle: 0);
        EntityId orb = _world.Create(new NewEntity
        {
            Projectile = new Projectile(circle.GetPoint(Vector3.Zero), default, seconds: 5) { Circle = circle, Shooter = mage, PassesThrough = 1 },
            Rules = [new Teller("orb")],
        });
        Run(4);
        Assert.HasCount(1, _told);
        _world.ChangeProjectile(new(orb, new Vector3(0, 0, -20)) { Target = other, TurnRate = 30, ForgetsStruck = forgets });
        Run(5);
        Assert.HasCount(forgets ? 2 : 1, _told);
    }

    [TestMethod]
    public void ItsCircleCanTilt()
    {
        EntityId mage = CreateAt(0);
        ProjectileCircle circle = new(mage, Radius: 2, Height: 1, RadiansPerSecond: 5 * MathF.PI, Angle: 0) { Tilt = MathF.PI / 2 };
        EntityId orb = _world.Create(new NewEntity { Projectile = new Projectile(circle.GetPoint(Vector3.Zero), default, seconds: 5) { Circle = circle } });
        _world.Step();
        Projectile above = _world.View.GetProjectile(orb);
        Assert.AreEqual(0, Vector3.Distance(new(0, 3, 0), above.Position), 1e-3f);
        Assert.AreEqual(0, Vector3.Distance(new(0, 0, -10 * MathF.PI), above.Velocity), 1e-3f);

        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()), physics: new(_ground));
        _world.Step();
        Projectile behind = _world.View.GetProjectile(orb);
        Assert.AreEqual(0, Vector3.Distance(new(0, 1, -2), behind.Position), 1e-3f);
        Assert.AreEqual(0, Vector3.Distance(new(0, -10 * MathF.PI, 0), behind.Velocity), 1e-3f);
    }

    // It comes round every 4 steps.
    [TestMethod]
    [DataRow(null, 1)]
    [DataRow(0.8f, 3)]
    public void ItStrikesSomebodyAgainOnceItsTimeForThatHasPassed(float? hitsAgainAfter, int times)
    {
        EntityId mage = CreateAt(0);
        CreateAt(2);
        ProjectileCircle circle = new(mage, Radius: 2, Height: 1, RadiansPerSecond: 5 * MathF.PI, Angle: 0);
        _world.Create(new NewEntity
        {
            Projectile = new Projectile(circle.GetPoint(Vector3.Zero), default, seconds: 5) { Circle = circle, Shooter = mage, PassesThrough = 9, HitsAgainAfter = hitsAgainAfter },
            Rules = [new Teller("orb")],
        });
        Run(5);
        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()), physics: new(_ground));
        Run(13);
        Assert.HasCount(times, _told);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHeldOneStrikesNobodyBehindAWallAndIsGoneWithItsHolder(bool isHeld)
    {
        EntityId mage = CreateAt(0);
        CreateAt(2);
        _ground.Set(7, new BoxShape(new(0.2f, 20, 20), Quaternion.Identity), new(1, 0, 0));
        ProjectileCircle circle = new(mage, Radius: 2, Height: 1, RadiansPerSecond: 5 * MathF.PI, Angle: 0) { IsHeld = isHeld };
        EntityId orb = _world.Create(new NewEntity
        {
            Projectile = new Projectile(circle.GetPoint(Vector3.Zero), default, seconds: 5) { Circle = circle, Shooter = mage, PassesThrough = 1 },
            Rules = [new Teller("orb")],
        });
        Run(4);
        Assert.HasCount(isHeld ? 0 : 1, _told);
        _told.Clear();

        _ground.Remove(7);
        _world.Request(_life.Kill, new Kill(mage));
        Run(2);
        Assert.AreEqual(!isHeld, _world.Exists(orb));
        AssertTold();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AHeldOneDoesNotComeBackAfterItOrItsHolderWasAway(bool isHolder)
    {
        EntityId mage = CreateAt(0);
        ProjectileCircle circle = new(mage, Radius: 2, Height: 1, RadiansPerSecond: 1, Angle: 0) { IsHeld = true };
        EntityId orb = _world.Create(new NewEntity { Projectile = new Projectile(circle.GetPoint(Vector3.Zero), default, seconds: 5) { Circle = circle, Shooter = mage } });
        Run(1);
        _world.Leave(isHolder ? mage : orb);
        _world.Return(isHolder ? mage : orb);
        Run(1);
        Assert.IsFalse(_world.Exists(orb));
    }

    [TestMethod]
    public void ASplinterNeverStrikesWhomItPassesOverEvenIfTheFirstShotHadStruckThem()
    {
        EntityId mage = CreateAt(0);
        EntityId struck = CreateAt(2);
        ProjectileCircle circle = new(mage, Radius: 2, Height: 1, RadiansPerSecond: 5 * MathF.PI, Angle: 0);
        Projectile orb = new(circle.GetPoint(Vector3.Zero), default, seconds: 5) { Circle = circle, Shooter = mage, PassesThrough = 9, HitsAgainAfter = 0.2f };
        EntityId first = _world.Create(new NewEntity { Projectile = orb, Rules = [new Teller("orb")] });
        Run(2);
        Assert.HasCount(1, _told);
        _world.Create(new NewEntity { Projectile = orb, SplitFrom = first, PassesOver = struck, Rules = [new Teller("splinter")] });
        _world.Remove(first);
        Run(10);
        Assert.HasCount(1, _told);
    }

    [TestMethod]
    public void ItFliesOnWhenWhoeverItCirclesDies()
    {
        EntityId mage = CreateAt(0);
        ProjectileCircle circle = new(mage, Radius: 2, Height: 1, RadiansPerSecond: 5 * MathF.PI, Angle: 0);
        EntityId orb = _world.Create(new NewEntity
        {
            Projectile = new Projectile(circle.GetPoint(Vector3.Zero), default, seconds: 5) { Circle = circle },
        });
        _world.Step();
        _world.Request(_life.Kill, new Kill(mage));
        _world.Step();
        // Off the circle at a quarter, where it flew towards -z.
        Assert.AreEqual(0, Vector3.Distance(new(2, 1, -MathF.PI), _world.View.GetProjectile(orb).Position), 1e-3f);
    }

    [TestMethod]
    public void AWideOneReachesBodiesButNotThroughWallsOrToTheGround()
    {
        CreateAt(5, z: 1);
        Shoot(100, new Teller("ball"), shot => shot with { Radius = 1.2f });
        _world.Step();
        AssertTold("ball: 0 at 3.9");

        _ground.Set(7, new BoxShape(new(10, 20, 0.1f), Quaternion.Identity), new(5, 0, 0.5f));
        EntityId ball = Shoot(100, new Teller("ball"), shot => shot with { Radius = 1.2f });
        _world.Step();
        AssertTold();
        Assert.IsTrue(_world.Exists(ball));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhoeverStepsAsideIsStruckInTheirHitbox(bool hasHitbox)
    {
        CylinderShape slim = new(0.2f, 1.8f);
        EntityId target = _world.Create(new NewEntity { Body = slim, Hitbox = hasHitbox ? new Hitbox(0.45f, 1.8f) : null, Place = At(2, 0) });
        _people.Add(target);
        _world.Step();
        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()), physics: new(_ground));
        _world.Attach(target, new Fling(0, 2, 0.5f) { IsEven = true });

        Shoot(20, new Teller("arrow"), shot => shot with { Radius = 0.05f });
        Run(2);

        Assert.HasCount(hasHitbox ? 1 : 0, _told);
    }

    [TestMethod]
    [DataRow(0f, 1)]
    [DataRow(0.3f, 0)]
    public void WhoeverHasASmallHitboxIsStruckAtTheMiddleOfTheirBodyAndNotBesideIt(float aside, int hits)
    {
        // The shot flies at the height of the middle, which is just as high as the hitbox.
        _people.Add(_world.Create(new NewEntity { Body = new CylinderShape(0.5f, 2), Hitbox = new Hitbox(0.2f, 1), Place = At(5, aside) }));

        Shoot(100, new Teller("arrow"));
        _world.Step();

        Assert.HasCount(hits, _told);
    }

    // The crowd stands 3 m beside the way of the shot.
    [TestMethod]
    public void ALargeHitboxDoesNotWidenTheSearchOfAShotThatPassesFarFromIt()
    {
        int without = CountFound(isLargeThere: false);

        Assert.AreEqual(without, CountFound(isLargeThere: true));

        int CountFound(bool isLargeThere)
        {
            CountingIndexes indexes = new();
            _world = new World(_schema, ticksPerSecond: 10, seed: 1, physics: new(_ground, indexes)) { ThrowsOnRuleError = true };
            for (int place = 0; place < 20; place++)
            {
                CreateAt(place, z: 3);
            }
            if (isLargeThere)
            {
                _world.Create(new NewEntity { Body = Person, Hitbox = new Hitbox(5, 8), Place = At(0, 60) });
            }
            _world.Step();
            Shoot(20, new Teller("arrow"));
            indexes.Found = 0;
            _world.Step();
            return indexes.Found;
        }
    }

    [TestMethod]
    public void ALargeHitboxIsStruckWhereverItsOwnerWalksAndNotOnceTheyAreAway()
    {
        EntityId large = _world.Create(new NewEntity { Body = Person, Hitbox = new Hitbox(3, 5), Place = At(10, 40) });
        _people.Add(large);
        _world.Step();
        _world.Attach(large, new Fling(MathF.PI, 38, 1) { IsEven = true });
        Run(15);
        Assert.AreEqual(2, _world.View.GetPlace(large).Position.Z, 0.1f);

        Shoot(100, new Teller("arrow"));
        _world.Step();
        Assert.HasCount(1, _told);
        _told.Clear();

        _world.Leave(large);
        Shoot(100, new Teller("arrow"));
        _world.Step();
        Assert.IsEmpty(_told);
    }

    // Whoever is wider than high counts as a ball, which is higher than they are.
    [TestMethod]
    [DataRow(0.4f, 1.8f, 5f, 1f, false, 5.5f)]
    [DataRow(0.4f, 1.8f, 5f, 1f, true, 5.5f, DisplayName = "a hitbox that stands apart")]
    [DataRow(1f, 1f, 1.4f, 1.4f, false, 2.15f, DisplayName = "a hitbox a little larger than the body")]
    [DataRow(2f, 1f, null, null, false, 2.4f)]
    [DataRow(2f, 1f, null, null, false, -1.4f)]
    [DataRow(0.6f, 0.6f, null, null, false, 0.95f)]
    public void AnAreaAboveOrBelowWhoeverIsWiderThanHighReachesThem(float radius, float height, float? hitboxRadius, float? hitboxHeight, bool isApart, float at)
    {
        EntityId wide = _world.Create(new NewEntity
        {
            Body = new CylinderShape(radius, height),
            Hitbox = hitboxRadius is { } struck ? new Hitbox(struck, hitboxHeight!.Value) { Offset = isApart ? new BodyOffset() : null } : null,
            Place = At(0, 0),
        });
        _world.Step();
        List<EntityId> found = [];

        _world.View.FindTargets(new(0, at, 0), 0.1f, found);
        Assert.AreSequenceEqual(new[] { wide }, found);

        if (hitboxRadius is null)
        {
            _world.View.FindTouching(new SphereShape(0.1f), new(0, at, 0), found);
            Assert.AreSequenceEqual(new[] { wide }, found);
        }
    }

    [TestMethod]
    public void AHitboxThatStandsOutOfAWallIsNotStruckThroughIt()
    {
        _people.Add(_world.Create(new NewEntity { Body = Person, Hitbox = new Hitbox(1.2f, 1.8f), Place = At(5, 1) }));
        Shoot(100, new Teller("arrow"));
        _world.Step();
        AssertTold("arrow: 0 at 4.3");

        _ground.Set(7, new BoxShape(new(10, 20, 0.1f), Quaternion.Identity), new(5, 0, 0.5f));
        Shoot(100, new Teller("arrow"));
        _world.Step();
        AssertTold();
    }

    // Turned by a quarter, they look along X, and their hitbox is 4 m ahead and 6.3 m to the left, so that the shot comes 0.3 m beside its middle. The wall is behind its middle, or before it.
    [TestMethod]
    [DataRow(-0.7f, "arrow: 0 at 8.6")]
    [DataRow(-0.15f, null)]
    public void AHitboxThatStandsApartIsStruckWhereItIsUnlessAWallIsBeforeItsMiddle(float wallAt, string? told)
    {
        _people.Add(_world.Create(new NewEntity { Body = Person, Hitbox = new Hitbox(0.5f, 0.2f) { Offset = new BodyOffset { Ahead = 4, Right = -6.3f, Up = 0.9f } }, Place = At(5, 6), Facing = MathF.PI / 2 }));
        _world.Step();
        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()), physics: new(_ground));
        _ground.Set(7, new BoxShape(new(10, 20, 0.1f), Quaternion.Identity), new(9, 0, wallAt));

        Shoot(100, new Teller("arrow"));
        _world.Step();

        AssertTold(told is null ? [] : [told]);
    }

    // The box is 1 m wide and 6 m deep, and the shot flies past its owner on their left. With a wall between it and their middle its end is still struck, unless no more than half of its width stands
    // out of the wall.
    [TestMethod]
    [DataRow(2.5f, 0, null, "arrow: 0 at 4.5")]
    [DataRow(2.5f, MathF.PI / 2, null, null)]
    [DataRow(2.5f, 0, 1.5f, "arrow: 0 at 4.5")]
    [DataRow(2.7f, 0, 0.1f, null)]
    public void AHitboxThatIsABoxTurnsWithItsOwnerAndIsStruckAtItsEnd(float aside, float facing, float? wallAt, string? told)
    {
        _people.Add(_world.Create(new NewEntity { Body = Person, Hitbox = new Hitbox(new Vector3(1, 1.8f, 6)), Place = At(5, aside), Facing = facing }));
        _world.Step();
        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()), physics: new(_ground));
        if (wallAt is { } wall)
        {
            _ground.Set(7, new BoxShape(new(10, 20, 0.1f), Quaternion.Identity), new(5, 0, wall));
        }

        Shoot(100, new Teller("arrow"));
        _world.Step();

        AssertTold(told is null ? [] : [told]);
    }

    [TestMethod]
    public void ItGoesOnAsIfNothingHadHappenedAfterASaveAndWaitsWhileAway()
    {
        CreateAt(3);
        CreateAt(12);
        EntityId arrow = Shoot(20, new Teller("arrow"), shot => shot with { PassesThrough = 1, Radius = 0.1f, TurnRate = 1, Target = _people[1] });
        Run(2);
        AssertTold("arrow: 0 at 2.6");
        _world = World.Load(_schema, Encoding.UTF8.GetBytes(Save()), physics: new(_ground));
        Assert.AreEqual(ProjectileChangeCauses.Put, _world.ProjectileChanges.Single().Causes);
        _world.Leave(arrow);
        Run(2);
        Assert.IsEmpty(_world.ProjectileChanges);
        _world.Return(arrow);
        _world.Step();
        Assert.AreEqual(ProjectileChangeCauses.Put, _world.ProjectileChanges.Single().Causes);
        Assert.AreEqual(6, _world.View.GetProjectile(arrow).Position.X, 1e-3f);
        Run(5);
        AssertTold("arrow: 1 at 11.6");
    }

    [TestMethod]
    public void ItsPushIsDividedByTheMassOfWhoeverItStrikes()
    {
        CreateAt(5, new Shield());
        Shoot(40, new Teller("stone") { Does = "strike" }, shot => shot with { Mass = 2 });
        Run(2);
        AssertTold("stone: 0 at 4.7", "pushed by 0.50");
    }

    [TestMethod]
    public void AnArcCanBeAskedWhetherItIsFree()
    {
        // A ledge that the straight line passes above and the arc does not, or the other way round.
        Assert.IsTrue(ProjectileAim.TryFind(new(0, 1, 0), new(10, 1, 0), 12, 9.81f, out Vector3 velocity, out float seconds));
        Projectile shot = new(new(0, 1, 0), velocity, seconds) { Gravity = 9.81f };
        Assert.IsTrue(_world.View.IsClear(shot));
        _ground.Set(7, new BoxShape(new(0.2f, 1, 5), Quaternion.Identity), new(5, 2.3f, 0));
        Assert.IsTrue(_world.View.IsClear(new(0, 1, 0), new Vector3(10, 1, 0)));
        Assert.IsFalse(_world.View.IsClear(shot));
        _ground.Set(7, new BoxShape(new(0.2f, 1, 5), Quaternion.Identity), new(5, 1, 0));
        Assert.IsTrue(_world.View.IsClear(shot));
    }

    private static NavigationPlace At(float x, float z) => new(new Vector3(x, 0, z));

    private EntityId CreateAt(float x, RuleParameters? rule = null, float z = 0)
    {
        EntityId one = _world.Create(new NewEntity
        {
            Body = Person,
            Place = At(x, z),
            States = [_life.WithFull()],
            Rules = rule is null ? [] : [rule],
        });
        _people.Add(one);
        return one;
    }

    private EntityId Shoot(float speed, RuleParameters? rule, Func<Projectile, Projectile>? with = null)
    {
        Projectile shot = new(new(0, 1, 0), new(speed, 0, 0), seconds: 5);
        return _world.Create(new NewEntity { Projectile = with?.Invoke(shot) ?? shot, Rules = rule is null ? [] : [rule] });
    }

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
        }
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }

    private string Save()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return Encoding.UTF8.GetString(json.ToArray());
    }
}
