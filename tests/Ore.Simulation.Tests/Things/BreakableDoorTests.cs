// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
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

// A corridor 3 m wide along Z, which a door of 3 m by 3 m by 0.3 m closes in the middle. Everybody has 100 life, and the door too.
[TestClass]
public sealed class BreakableDoorTests
{
    private const string Abilities = """
        [{ "id": "hit", "targets": "any", "range": { "most": 0.5 }, "takesPlace": true, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 40 }] } }] },
         { "id": "poke", "targets": "any", "range": { "most": 0.2, "from": "middles" }, "takesPlace": true, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 40 }] } }] },
         { "id": "shot", "targets": "any", "range": { "most": 15 }, "do": [{ "shoot": { "what": "ball" } }],
           "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 40 }] } }] },
         { "id": "burst", "targets": "self", "on": "dies",
           "do": [{ "area": { "sphere": 3, "counts": "any", "needsSight": true, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 30 }] } }] } }] },
         { "id": "blast", "targets": "point", "range": { "most": 15 }, "needsSight": false,
           "do": [{ "area": { "sphere": 2, "counts": "any", "needsSight": true, "atEdge": 0.5, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 40 }] } }] } }] }]
        """;

    private const string Door = """
        "id": "door", "volume": { "shape": { "kind": "box", "size": [3, 3, 0.3], "facing": 0 }, "offset": [0, 1.5, 0] },
        "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"] }, "blocks": { "rule": "things:blocks", "in": ["closed"] } }
        """;

    private static readonly NavigationMesh Corridor = NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices = [new(-1.5f, 0, -10), new(-1.5f, 0, 10), new(1.5f, 0, 10), new(1.5f, 0, -10)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1, 1],
        },
        new NavigationMeshSettings());

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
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

    private sealed record TurnsBack : RuleParameters;

    private sealed class TurnsBackRule : Rule<TurnsBack>, IReactTo<ProjectileHit>
    {
        public void React(RuleContext rule, in ProjectileHit happened) => rule.ChangeProjectile(new ChangeProjectile(happened.Projectile, -happened.Velocity));
    }

    private readonly List<ProjectileHit> _hits = [];
    private readonly List<(BoxShape Shape, Vector3 Center)> _walls = [];
    private RuleSchema _schema = null!;
    private Life _life = null!;
    private EntityDefinitions _entities = null!;
    private Mechanisms _mechanisms = null!;
    private ActorOrders _orders = null!;
    private Simulation.Abilities.Abilities _abilities = null!;
    private World _world = null!;
    private EntityId _user;
    private EntityId _door;
    private EntityId _enemy;
    private bool _hasGround = true;

    private WorldView View => _world.View;

    private double DoorLife => View.Get(_door, _life);

    private IReadOnlyList<ContentProblem> Build(string door)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = Abilities,
            ["entities/all.json"] = $$"""[{ {{door}} }, { "id": "ball", "projectile": { "speed": 20, "seconds": 2, "radius": 0.2 } }, { "id": "coin", "isItem": true }]""",
        });
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddRule("turns back", 1, new TurnsBackRule());
        rules.AddItems(new ItemOptions());
        rules.AddGroups(new GroupOptions());
        _life = rules.AddLife(new Hundred());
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
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        _orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        _mechanisms = setup.AddMechanisms();
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.IsItem || made is { Volume: null, Body: null } ? [] : [_life.WithFull()] });
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = _orders,
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["any"] = static (_, user, target) => user != target },
        });
        setup.TryBuild(out _schema!, out IReadOnlyList<ContentProblem> problems);
        return problems;
    }

    private void Start(float userAt, float enemyAt = 2, string door = Door)
    {
        IReadOnlyList<ContentProblem> problems = Build(door);
        Assert.IsEmpty(problems, string.Join('\n', problems));
        (WorldPhysics physics, DotRecastNavigator navigator) = MakeGround();
        Take(new World(_schema, ticksPerSecond: 10, seed: 1, navigator: navigator, physics: physics));
        _door = _world.Create(_entities.Make(new DefinitionId("door"), new(default)));
        _user = Create(new(0, 0, userAt));
        _enemy = Create(new(0, 0, enemyAt));
        Run(1);
    }

    private EntityId Create(Vector3 place) =>
        _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new(place) });

    private (WorldPhysics Physics, DotRecastNavigator Navigator) MakeGround()
    {
        SolidObstacles solid = new(new NothingSolid());
        for (int index = 0; index < _walls.Count; index++)
        {
            solid.Set((ulong)index + 1, _walls[index].Shape, _walls[index].Center);
        }
        return (new WorldPhysics(_hasGround ? solid : null), new DotRecastNavigator(Corridor));
    }

    private void Take(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.Events.Listen<ProjectileHit>(told => _hits.Add(told.Event));
    }

    // Saves and loads the world after each step.
    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            using MemoryStream json = new();
            using (Utf8JsonWriter writer = new(json))
            {
                snapshot.Write(writer);
            }
            (WorldPhysics physics, DotRecastNavigator navigator) = MakeGround();
            Take(World.Load(_schema, json.ToArray(), navigator: navigator, physics: physics));
        }
    }

    private void Use(string ability, AbilityTarget target)
    {
        Assert.IsNull(_abilities.Use(_world, _user, _abilities.Find(new(ability))!, target, isOnce: true));
        Run(6);
    }

    [TestMethod]
    [DataRow("hit", -1f, 40)]
    [DataRow("shot", -6f, 40)]
    [DataRow("blast", -6f, 20)]
    public void ItIsStruckAtItsNearestPointAndHidesWhatIsBehindItUntilItDies(string ability, float userAt, int harm)
    {
        Start(userAt);
        Assert.IsFalse(View.IsClear(_user, _enemy));
        Assert.IsTrue(View.IsClear(_user, _door));
        AbilityTarget target = ability == "blast" ? new(new NavigationPlace(new(0, 0, -2.14f))) : new(_door);
        for (int left = 100; left > 0; left -= harm)
        {
            Assert.AreEqual(left, DoorLife, 0.5);
            Use(ability, target);
        }
        Assert.AreEqual(LifeCondition.Dead, _life.GetCondition(View, _door));
        Assert.IsTrue(View.IsClear(_user, _enemy));
        Assert.AreEqual(100, View.Get(_enemy, _life));

        Use("shot", new(_enemy));
        Assert.AreEqual(60, View.Get(_enemy, _life));
    }

    [TestMethod]
    [DataRow("", false, false)]
    [DataRow(", \"sight\": false", true, true, DisplayName = "gate")]
    [DataRow(", \"sight\": false, \"shots\": true", true, false, DisplayName = "glass")]
    [DataRow(", \"ground\": false, \"shots\": false", false, true, DisplayName = "smoke")]
    public void ItStopsSightAndShotsEachForItself(string members, bool isSeen, bool isStruck)
    {
        Start(userAt: -6, enemyAt: 1, Door.Replace("\"in\": [\"closed\"]", "\"in\": [\"closed\"]" + members, StringComparison.Ordinal));
        Assert.AreEqual(isSeen, View.IsClear(_user, _enemy, SolidFor.Sight));
        Use("shot", new(_enemy));
        Assert.AreEqual(isStruck ? 60 : 100, View.Get(_enemy, _life));

        Use("blast", new(new NavigationPlace(new(0, 0, -0.6f))));
        Assert.AreEqual(isStruck, View.Get(_enemy, _life) < 60);
    }

    [TestMethod]
    [DataRow("", 1)]
    [DataRow(", \"sight\": false", 0, DisplayName = "gate")]
    public void ChangeOfWhatHidesIsCountedWithItsPlaceAndALoadIsNone(string members, int changes)
    {
        Start(userAt: -6, enemyAt: 1, Door.Replace("\"in\": [\"closed\"]", "\"in\": [\"closed\"]" + members, StringComparison.Ordinal));
        _world.Request(_mechanisms.Move, new(_door, "open"));
        _world.Step();
        _world.Step();

        Assert.AreEqual(changes, View.SightChanges);
        Assert.AreEqual(changes == 1, View.TryGetSightChange(1, out BoundingBox where));
        Assert.IsTrue(changes == 0 || (where.Min.Z <= 0 && where.Max.Z >= 0 && where.Max.Y > 1), $"{where}");
        Assert.IsFalse(View.TryGetSightChange(2, out _));
    }

    [TestMethod]
    public void AreaFindsItAgainWhenItReturnsAndNotWhileItIsAway()
    {
        Start(userAt: -6);
        AbilityTarget before = new(new NavigationPlace(new(0, 0, -1.15f)));
        _world.Leave(_door);
        Run(2);
        List<EntityId> found = [];
        View.FindTargets(new(0, 1, -1.15f), 2, found);
        Assert.IsEmpty(found);

        _world.Return(_door);
        _world.Step();
        View.FindTargets(new(0, 1, -1.15f), 2, found);
        Assert.AreSequenceEqual([_door], found);
        View.FindTargets(new BoxShape(new(0.5f, 0.5f, 5), Quaternion.CreateFromYawPitchRoll(0.1f, 0, 0)), new(0, 1, -2), new(0, 1, -3.5f), found);
        Assert.AreSequenceEqual([_door], found);
        Use("blast", before);
        Assert.AreEqual(70, DoorLife, 0.5);
    }

    [TestMethod]
    public void OneThatBurstsAsItDiesHarmsThoseOnBothSides()
    {
        Start(userAt: -1.5f, enemyAt: 1.5f, door: Door.Replace("\"rules\": {", "\"rules\": { \"abilities\": { \"rule\": \"abilities:known\", \"abilities\": [\"burst\"] },", StringComparison.Ordinal));
        _world.Request(_life.Kill, new Kill(_door));
        Run(3);
        Assert.AreEqual((70, 70), (View.Get(_user, _life), View.Get(_enemy, _life)));
    }

    [TestMethod]
    public void AreaThatNeedsSightReachesNobodyBehindIt()
    {
        Start(userAt: -6, enemyAt: 0.6f);
        Use("blast", new(new NavigationPlace(new(0, 0, -1.15f))));
        Assert.AreEqual(70, DoorLife, 0.5);
        Assert.AreEqual(100, View.Get(_enemy, _life));
    }

    [TestMethod]
    public void OpenOneIsStruckOnlyByAShotThatIsMeantForIt()
    {
        Start(userAt: -6);
        _world.Request(_mechanisms.Move, new(_door, "open"));
        Run(2);
        Use("shot", new(_enemy));
        Assert.AreEqual((100, 60), (DoorLife, View.Get(_enemy, _life)));
        Use("shot", new(_door));
        Assert.AreEqual((60, 60), (DoorLife, View.Get(_enemy, _life)));
    }

    [TestMethod]
    [DataRow(1.6f, true)]
    [DataRow(0.5f, false)]
    public void ItIsSeenWhereTheLineToItsMiddleComesToItIfACornerHidesTheNearestPoint(float wallFrom, bool isSeen)
    {
        _walls.Add((new(new(2.4f - wallFrom, 3, 0.2f), Quaternion.Identity), new((2.4f + wallFrom) / 2, 1.5f, -1)));
        Start(userAt: -6);
        EntityId other = Create(new(3, 0, -3));
        Run(1);
        Assert.AreEqual(isSeen, View.IsClear(other, _door));
    }

    [TestMethod]
    public void EveryShotAtAClosedOneStrikesItAndNoWallHoweverItIsTurned()
    {
        Start(userAt: -9, enemyAt: 9);
        _world.Remove(_door);
        for (int turn = 0; turn < 12; turn++)
        {
            _door = _world.Create(_entities.Make(new DefinitionId("door"), new(default), turn * 0.27f));
            _world.Step();
            for (int way = 0; way < 12; way++)
            {
                Vector3 to = new(0, 1.5f, 0);
                Vector3 from = to + (Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, way * 0.53f)) * 4) + new Vector3(0, way * 0.1f, 0);
                Assert.IsTrue(View.IsClear(from, _door));
                foreach (float radius in (float[])[0, 0.2f])
                {
                    _world.Create(new NewEntity { Projectile = new Projectile(from, (to - from) * 5, seconds: 2) { Radius = radius, PassesThrough = 1 } });
                }
            }
            for (int step = 0; step < 6; step++)
            {
                _world.Step();
                _world.Events.Deliver();
            }
            Assert.IsTrue(_hits.TrueForAll(hit => hit.Body == _door), string.Join('\n', _hits.Take(4)));
            // Each is told to the shot and to whom it struck.
            Assert.HasCount(24, _hits.Distinct());
            Assert.IsTrue(View.TryGetTarget(_door, out TargetShape target));
            Assert.HasCount(12, _hits.Distinct().Where(hit => Vector3.Distance(hit.Point, target.GetClosestPoint(hit.Point)) > 0.19f));
            _hits.Clear();
            _world.Remove(_door);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void OnlyWhatIsHeldGoesOnThroughItAfterStrikingIt(bool isHeld)
    {
        Start(userAt: 1, enemyAt: 9);
        ProjectileCircle circle = new(_user, Radius: 1.5f, Height: 1, RadiansPerSecond: MathF.Tau, Angle: 0) { IsHeld = isHeld };
        EntityId orb = _world.Create(new NewEntity
        {
            Projectile = new Projectile(circle.GetPoint(new(0, 0, 1)), default, seconds: 5) { Circle = circle, Shooter = _user, PassesThrough = 1 },
        });
        Run(12);
        Assert.AreEqual(_door, Assert.ContainsSingle(_hits.Distinct()).Body);
        Assert.AreEqual(isHeld, _world.Exists(orb));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AShotThatARuleTurnsBackFromItFliesOnFromThere(bool hasGround)
    {
        _hasGround = hasGround;
        Start(userAt: -9, enemyAt: 9);
        EntityId shot = _world.Create(new NewEntity { Projectile = new Projectile(new(0, 1.5f, -4), new(0, 0, 20), seconds: 2), Rules = [new TurnsBack()] });
        Run(4);
        Assert.AreEqual(_door, Assert.ContainsSingle(_hits.Distinct()).Body);
        Assert.IsTrue(_world.Exists(shot));
        Assert.IsLessThan(-3, View.GetProjectile(shot).Position.Z);
    }

    // Closed in every position, and without any.
    private const string Wall = """
        "id": "door", "volume": { "shape": { "kind": "box", "size": [3, 3, 0.3], "facing": 0 }, "offset": [0, 1.5, 0] }, "rules": { "blocks": { "rule": "things:blocks" } }
        """;

    private const string Crate = """
        "id": "door", "body": { "radius": 1, "height": 1.2 }, "rules": { "blocks": { "rule": "things:blocks" } }
        """;

    [TestMethod]
    [DataRow(-6f, 0.9f, Wall, DisplayName = "wall")]
    [DataRow(6f, 0.9f, Wall, DisplayName = "wall from the other side")]
    [DataRow(-6f, 1.9f, Crate, DisplayName = "crate that fills the corridor")]
    [DataRow(-6f, 0.9f, Wall, "poke", DisplayName = "wall with a range that is shorter than the body")]
    public void WhoeverStrikesAWallGoesToItsNearSideAndThroughItWhenItIsDead(float userAt, float near, string door, string ability = "hit")
    {
        Start(userAt, enemyAt: -userAt, door: door);
        AbilityDefinition hit = _abilities.Find(new(ability))!;
        Assert.IsNull(_abilities.Use(_world, _user, hit, new(_enemy), isOnce: true));
        Run(30);
        Assert.IsGreaterThan(5, Math.Abs(View.GetPlace(_user).Position.Z), "there is no way");
        for (int blow = 0; blow < 3; blow++)
        {
            Assert.AreEqual(100 - (40 * blow), DoorLife);
            Assert.IsNull(_abilities.Use(_world, _user, hit, new(_door), isOnce: true));
            _world.Land();
            LinePreview preview = new(_world, _orders);
            preview.Update(_user);
            Assert.IsNull(preview.Steps[0].Refusal);
            Run(30);
            Assert.AreEqual(Math.Sign(userAt), Math.Sign(View.GetPlace(_user).Position.Z));
            Assert.IsLessThan(near + 0.25f, Math.Abs(View.GetPlace(_user).Position.Z));
        }
        Assert.AreEqual(LifeCondition.Dead, _life.GetCondition(View, _door));
        Assert.IsTrue(View.IsClear(_user, _enemy));

        Assert.IsNull(_abilities.Use(_world, _user, hit, new(_enemy), isOnce: true));
        Run(40);
        Assert.AreEqual(60, View.Get(_enemy, _life));

        _world.Request(_life.Revive, new Revive(_door, 100));
        Run(1);
        Assert.AreEqual(door == Crate, View.IsClear(new Vector3(0, 1, -3), new Vector3(0, 1, 3)));
        Assert.IsFalse(View.CanWalkTo(_user, new NavigationPlace(new(0, 0, userAt)), 0));
    }

    [TestMethod]
    public void WhatACrateDropsLiesWhereItWouldIfItHadClosedNothing()
    {
        const string Drops = ", \"drops\": [{ \"item\": \"coin\" }]";
        Assert.AreEqual(Drop(Crate.Replace("\"things:blocks\"", "\"things:blocks\", \"ground\": false", StringComparison.Ordinal) + Drops), Drop(Crate + Drops));

        Vector3 Drop(string what)
        {
            Start(userAt: -6, door: what);
            _world.Request(_life.Kill, new Kill(_door));
            Run(2);
            List<EntityId> found = [];
            View.FindItemsNear(Vector3.Zero, 5, found);
            Assert.IsTrue(View.TryGetGround(Assert.ContainsSingle(found), out NavigationPlace place));
            return place.Position;
        }
    }

    [TestMethod]
    public void TwoStrikeItBesideEachOther()
    {
        Start(userAt: -4, door: Wall);
        EntityId other = Create(new(0, 0, -6));
        Run(1);
        foreach (EntityId who in (EntityId[])[_user, other])
        {
            Assert.IsNull(_abilities.Use(_world, who, _abilities.Find(new("hit"))!, new(_door), isOnce: true));
        }
        Run(40);
        Assert.AreEqual(20, DoorLife);
    }

    [TestMethod]
    public void OneThatDiesWhileItStandsOpenStaysFree()
    {
        Start(userAt: -6);
        _world.Request(_mechanisms.Move, new(_door, "open"));
        Run(2);
        _world.Request(_life.Kill, new Kill(_door));
        _world.Request(_mechanisms.Move, new(_door, "closed"));
        Run(3);
        Assert.IsTrue(View.IsClear(_user, _enemy));
    }

    [TestMethod]
    public void RoundVolumeCannotHaveLife()
    {
        ContentProblem problem = Assert.ContainsSingle(Build(Door.Replace("\"box\", \"size\": [3, 3, 0.3]", "\"cylinder\", \"size\": [3, 3, 3]", StringComparison.Ordinal)));
        Assert.Contains("A volume with life is a box.", problem.Message);
    }
}
