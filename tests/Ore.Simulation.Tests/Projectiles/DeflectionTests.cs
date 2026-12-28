// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Projectiles;

/// <summary>Projectiles that somebody turns away before they strike.</summary>
[TestClass]
public sealed class DeflectionTests
{
    private sealed record Mirror(DeflectionResult Result) : RuleParameters
    {
        public double Chance { get; init; } = 1;
    }

    // Each serves once, if it is told to.
    private sealed class MirrorRule(bool endsWithIt) : Rule<Mirror>, IDeflectProjectiles
    {
        private readonly bool _endsWithIt = endsWithIt;

        public ProjectileDeflection? Deflect(RuleAnswer rule, in ArrivingProjectile arriving)
        {
            Mirror mirror = Parameters(rule);
            if (_endsWithIt)
            {
                rule.EndIfApplied();
            }
            ProjectileDeflection deflection = mirror.Result switch
            {
                DeflectionResult.Vanishes => ProjectileDeflection.Vanish(),
                DeflectionResult.Falls => ProjectileDeflection.Fall(),
                _ => ProjectileDeflection.Turn(-arriving.Projectile.Velocity),
            };
            return deflection with { Chance = mirror.Chance, Target = arriving.Projectile.Shooter, Seconds = 5 };
        }
    }

    private readonly List<ProjectileDeflected> _turned = [];
    private readonly List<ProjectileHit> _hits = [];
    private readonly List<(EntityId Target, ProjectileAimed Aimed)> _aimed = [];
    private World _world = null!;

    [TestMethod]
    public void ItComesBackAsThatOfWhoeverTurnedItAndStrikesItsFirstShooter()
    {
        Start();
        (EntityId shooter, EntityId turner) = (CreateAt(0), CreateAt(5, new Mirror(DeflectionResult.Turns)));
        EntityId arrow = Shoot(shooter);
        Run(2);

        ProjectileDeflected turned = Assert.ContainsSingle(_turned);
        Assert.AreEqual((arrow, turner, shooter, shooter), (turned.Projectile, turned.By, turned.Shooter, turned.Target));
        Assert.AreEqual((40, -40), (turned.Velocity.X, turned.VelocityAfter!.Value.X));
        Assert.AreEqual(4.7f, turned.Point.X, 1e-3f);
        Assert.AreEqual(ProjectileChangeCauses.Deflected, _world.ProjectileChanges.Single().Causes);
        Projectile flying = _world.View.GetProjectile(arrow);
        Assert.AreEqual((turner, 1, turned.Point), (flying.Shooter, flying.Deflections, flying.DeflectedAt));
        Assert.AreSequenceEqual([(shooter, new ProjectileAimed(arrow, turner))], _aimed);
        Run(3);
        ProjectileHit hit = Assert.ContainsSingle(_hits);
        Assert.AreEqual((shooter, turner), (hit.Body, hit.Shooter));
    }

    [TestMethod]
    [DataRow(DeflectionResult.Vanishes)]
    [DataRow(DeflectionResult.Falls)]
    public void ItIsGoneWithoutAHit(DeflectionResult result)
    {
        Start();
        CreateAt(5, new Mirror(result));
        EntityId arrow = Shoot(CreateAt(0));
        Run(2);

        ProjectileDeflected turned = Assert.ContainsSingle(_turned);
        Assert.AreEqual((result, null), (turned.Result, turned.VelocityAfter));
        Assert.IsFalse(_world.Exists(arrow));
        Assert.AreEqual(ProjectileChangeCauses.Deflected | ProjectileChangeCauses.Gone, _world.ProjectileChanges.Single().Causes);
        Assert.IsEmpty(_hits);
    }

    [TestMethod]
    public void WhoeverStandsBeforeTheTurnerIsStruckInTheSameStep()
    {
        Start();
        (EntityId shooter, EntityId first, EntityId turner) = (CreateAt(0), CreateAt(5), CreateAt(7, new Mirror(DeflectionResult.Turns)));
        EntityId arrow = Shoot(shooter, passesThrough: 1);
        Run(1);
        Assert.IsEmpty(_hits);
        Run(1);

        Assert.AreEqual((first, shooter), (Assert.ContainsSingle(_hits).Body, _hits[0].Shooter));
        Assert.AreEqual(turner, Assert.ContainsSingle(_turned).By);
        Assert.AreEqual((turner, 0), (_world.View.GetProjectile(arrow).Shooter, _world.View.GetProjectile(arrow).PassesThrough));
    }

    [TestMethod]
    public void BetweenTwoWhoBothTurnItItStrikesInTheEnd()
    {
        Start();
        EntityId shooter = CreateAt(0, new Mirror(DeflectionResult.Turns));
        CreateAt(5, new Mirror(DeflectionResult.Turns));
        Shoot(shooter);
        Run(20);

        Assert.HasCount(4, _turned);
        Assert.AreNotEqual(shooter, Assert.ContainsSingle(_hits).Body);
    }

    [TestMethod]
    [DataRow(0.0, 0.0, 0, 2)]
    [DataRow(0.0, 1.0, 1, 1)]
    [DataRow(1.0, 1.0, 1, 1)]
    public void OnlyTheFirstRuleThatTurnsItIsUsedUp(double first, double second, int turned, int left)
    {
        Start(endsWithIt: true);
        EntityId turner = CreateAt(5, new Mirror(DeflectionResult.Turns) { Chance = first }, new Mirror(DeflectionResult.Turns) { Chance = second });
        Shoot(CreateAt(0));
        Run(2);

        List<EntityId> rules = [];
        _world.View.FindRules(turner, rules);
        Assert.HasCount(turned, _turned);
        Assert.HasCount(1 - turned, _hits);
        Assert.HasCount(left, rules);
    }

    [TestMethod]
    [DoNotParallelize]
    public void TurningOneAwayAllocatesNothingOnceWarm()
    {
        Start(most: int.MaxValue);
        EntityId shooter = CreateAt(0, new Mirror(DeflectionResult.Turns));
        CreateAt(5, new Mirror(DeflectionResult.Turns));
        EntityId arrow = Shoot(shooter);
        _world.Step();
        int before = 0;
        Assert.AreEqual(0, Allocations.WhenWarm(() =>
        {
            before = _world.View.GetProjectile(arrow).Deflections;
            _world.Step();
            _world.Step();
        }));
        Assert.IsGreaterThan(before, _world.View.GetProjectile(arrow).Deflections);
    }

    private void Start(bool endsWithIt = false, int most = 4)
    {
        RuleSchemaBuilder rules = new();
        rules.AddProjectiles(new ProjectileOptions { MostDeflections = most });
        rules.AddRule("mirror", 1, new MirrorRule(endsWithIt));
        _world = new World(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        if (most == 4)
        {
            // Each who takes part is told, and the projectile always is.
            _world.Events.Listen<ProjectileDeflected>(told => AddTo(_turned, told.Event, isOnce: told.Target == told.Event.Projectile));
            _world.Events.Listen<ProjectileAimed>(told => _aimed.Add((told.Target, told.Event)));
            _world.Events.Listen<ProjectileHit>(told => AddTo(_hits, told.Event, isOnce: told.Target == told.Event.Projectile));
        }
    }

    private static void AddTo<T>(List<T> told, T one, bool isOnce)
    {
        if (isOnce)
        {
            told.Add(one);
        }
    }

    private EntityId CreateAt(float x, params RuleParameters[] rules) =>
        _world.Create(new NewEntity { Body = new CylinderShape(0.3f, 1.8f), Place = new NavigationPlace(new Vector3(x, 0, 0)), Rules = rules });

    private EntityId Shoot(EntityId shooter, int passesThrough = 0) =>
        _world.Create(new NewEntity { Projectile = new Projectile(new(0, 1, 0), new(40, 0, 0), seconds: 5) { Shooter = shooter, PassesThrough = passesThrough } });

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }
}
