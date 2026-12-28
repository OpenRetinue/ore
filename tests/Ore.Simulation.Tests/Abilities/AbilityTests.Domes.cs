// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Abilities;

// Volumes that turn shots away by abilities:deflects. They are boxes, so that their surface is at a round place, and shots fly along the x axis.
public sealed partial class AbilityTests
{
    private const string Raise = """
        "id": "raise", "targets": "self", "leaves": { "create": "dome", "until": [] }
        """;

    private sealed record GivesWay(float Depth) : RuleParameters;

    // Once its dome has turned a shot away, it makes it as deep as it says, turns it off at 0 and removes it below that.
    private sealed class GivesWayRule : Rule<GivesWay>, IReactTo<ProjectileDeflected>
    {
        public void React(RuleContext rule, in ProjectileDeflected happened)
        {
            float depth = Parameters(rule).Depth;
            if (depth < 0)
            {
                rule.Remove(rule.Owner);
                return;
            }
            rule.ChangeVolume(depth > 0 ? new(rule.Owner) { Shape = VolumeShape.Box(new Vector3(depth, 6, 6)) } : new(rule.Owner) { IsOff = true });
        }
    }

    private readonly List<(EntityId By, Vector3 Point)> _turnedByDomes = [];

    private static readonly string Arrows = Bow.Replace("HARM", "10", StringComparison.Ordinal);

    private static readonly Deflects Bounces = new([DeflectsTo.Bounce]);

    private EntityId CreateDome(float x, Deflects deflects, float depth = 6, params RuleParameters[] rules) => _world.Create(new NewEntity
    {
        Volume = new Volume(VolumeShape.Box(new Vector3(depth, 6, 6)), new Vector3(x, 0, 0)),
        Rules = [deflects, .. rules],
    });

    private EntityId Launch(Vector3 from, Vector3 velocity, float radius = 0.2f, float gravity = 0, EntityId shooter = default) =>
        _world.Create(new NewEntity { Projectile = new Projectile(from, velocity, seconds: 20) { Radius = radius, Gravity = gravity, Shooter = shooter } });

    private void StartWithDome(string members, float enemyAt = 8)
    {
        _moreEntities = $$"""{ "id": "dome", "volume": { "shape": { "kind": "box", "size": [6, 6, 6], "facing": 0 } }, "rules": { "turns": { "rule": "abilities:deflects", {{members}} } } },""";
        Start(enemyAt, Arrows, Raise);
    }

    // The shot begins at 0 and flies 2 m in each step. Its middle is 0.1 m before or behind the surface in the third to the fifth row.
    [TestMethod]
    [DataRow(8f, 6f, true)]
    [DataRow(0f, 6f, false)]
    [DataRow(3.1f, 6f, true)]
    [DataRow(2.9f, 6f, false)]
    [DataRow(-3.1f, 6f, false)]
    [DataRow(5f, 0.5f, true)]
    public void ADomeTurnsAwayWhatComesFromOutside(float at, float depth, bool isTurned)
    {
        Start(enemyAt: 30, Arrows);
        _world.Remove(_user);
        EntityId dome = CreateDome(at, Bounces, depth);
        EntityId shot = Launch(new(0, 1, 0), new(20, 0, 0));
        Run(6);

        Assert.AreEqual(isTurned ? -20 : 20, View.GetProjectile(shot).Velocity.X, 0.01f);
        Assert.HasCount(isTurned ? 1 : 0, _turnedByDomes);
        if (isTurned)
        {
            Assert.AreEqual((dome, default(EntityId)), (_turnedByDomes[0].By, View.GetProjectile(shot).Shooter));
            Assert.AreEqual(Math.Max(0, at - (depth / 2) - 0.2f), _turnedByDomes[0].Point.X, 0.01f);
        }
    }

    // The shots reach its first surface in the same step.
    [TestMethod]
    [DataRow(-1f, new[] { 4.8f })]
    [DataRow(0f, new[] { 4.8f })]
    [DataRow(2f, new[] { 4.8f, 6.8f })]
    public void TheNextShotOfAStepMeetsTheDomeAsTheOneBeforeHasLeftIt(float depth, float[] turnedAt)
    {
        Start(enemyAt: 30, Arrows);
        _world.Remove(_user);
        CreateDome(8, Bounces, rules: new GivesWay(depth));
        Launch(new(0, 1, 0), new(20, 0, 0));
        Launch(new(0, 1, 1), new(20, 0, 0));
        Run(6);

        Assert.AreSequenceEqual(turnedAt, _turnedByDomes.Select(static turned => MathF.Round(turned.Point.X, 2)));
    }

    // It runs 1 m in each step.
    [TestMethod]
    public void ADomeThatIsCarriedTowardsAShotMissesNoneAndOneThatOvertakesAShotLetsItIn()
    {
        for (int place = 0; place < 8; place++)
        {
            Start(enemyAt: 14 + (place * 0.25f), Arrows);
            _world.Remove(_user);
            _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new Vector3(6)), _enemy), Rules = [Bounces] });
            _world.Attach(_enemy, new MoveTo(new Walk(new NavigationPlace(new Vector3(4, 0, 0)), 10)));
            Run(1);
            (EntityId fast, EntityId slow) = (Launch(new(0, 1, 0), new(20, 0, 0)), Launch(new(9, 1, 2), new(-1, 0, 0)));
            Run(6);

            Assert.IsLessThan(0, View.GetProjectile(fast).Velocity.X, $"Place {place}");
            Assert.AreEqual(-1, View.GetProjectile(slow).Velocity.X, 0.01f, $"Place {place}");
        }
    }

    // Each is before the surface with its middle for four steps, and would come through in one of 16 if it were asked in each.
    [TestMethod]
    public void WhatADomeLetsInIsNotAskedAgain()
    {
        Start(enemyAt: 30, Arrows);
        _world.Remove(_user);
        CreateDome(5, Bounces with { Chance = Formula.FromNumber(0.5f) });
        EntityId[] shots = [.. Enumerable.Range(0, 200).Select(index => Launch(new(1.5f, 1, (index - 100) * 0.02f), new(1, 0, 0), radius: 0.4f))];
        Run(8);

        Assert.IsInRange(60, 140, shots.Count(shot => View.GetProjectile(shot).Velocity.X > 0));
    }

    // It is turned as often as a shot can be, and then falls in.
    [TestMethod]
    public void AShotThatFallsBackOntoADomeIsTurnedAgain()
    {
        Start(enemyAt: 30, Arrows);
        CreateDome(10, Bounces);
        EntityId shot = Launch(new(10, 4, 0), new(0, -1, 0), gravity: 10);
        Run(60);

        Assert.HasCount(4, _turnedByDomes);
        Assert.IsLessThan(3, View.GetProjectile(shot).Position.Y);
    }

    [TestMethod]
    [DataRow(4f, 6f, 1)]
    [DataRow(6f, 6f, 0)]
    public void OfTwoDomesTheSurfaceThatComesFirstIsAskedAndThenTheOlderOne(float older, float newer, int asked)
    {
        Start(enemyAt: 30, Arrows);
        _world.Remove(_user);
        EntityId[] domes = [CreateDome(8, new([DeflectsTo.Nowhere]), older), CreateDome(8, new([DeflectsTo.Nowhere]), newer)];
        Launch(new(0, 1, 0), new(20, 0, 0));
        Run(6);

        Assert.AreEqual(domes[asked], Assert.ContainsSingle(_turnedByDomes).By);
    }

    // The enemy reaches from 7.6 to 8.4.
    [TestMethod]
    [DataRow(10.1f, 100)]
    [DataRow(11.2f, 90)]
    public void WhoeverStandsInTheSurfaceIsStruckFromOutside(float at, double life)
    {
        Start(enemyAt: 8, Arrows);
        CreateDome(at, new([DeflectsTo.Nowhere]));
        Assert.IsNull(Use("bow"));
        Run(8);

        Assert.AreEqual(life, EnemyLife);
    }

    // The enemy makes the dome around themselves.
    [TestMethod]
    [DataRow("\"to\": \"shooter\"", false, false, 90, 100, 50)]
    [DataRow("\"to\": \"shooter\"", true, false, 100, 90, 50)]
    [DataRow("\"to\": \"shooter\", \"chance\": \"power - 1\"", false, false, 100, 90, 50)]
    [DataRow("\"to\": \"shooter\", \"costs\": { \"mana\": 20 }", false, false, 90, 100, 30)]
    [DataRow("\"to\": \"shooter\", \"costs\": { \"mana\": 60 }", false, false, 100, 90, 50)]
    [DataRow("\"to\": \"shooter\"", true, true, 90, 100, 0)]
    [DataRow("\"to\": \"shooter\", \"costs\": { \"mana\": 20 }", false, true, 100, 90, 0)]
    public void ADomeIsThatOfWhoeverMadeIt(string members, bool isAtPeace, bool isGone, double user, double inside, double mana)
    {
        StartWithDome(members);
        Assert.IsNull(_abilities.Use(_world, _enemy, Find("raise"), new(_enemy)));
        Run(2);
        EntityId maker = _enemy;
        if (isAtPeace)
        {
            _peaces.Add((maker, _user));
        }
        if (isGone)
        {
            _world.Remove(maker);
            _enemy = Create(8);
            Run(1);
        }
        Assert.IsNull(Use("bow", isOnce: true));
        Run(12);

        Assert.AreEqual((user, inside), (View.Get(_user, _life), EnemyLife));
        if (!isGone)
        {
            Assert.AreEqual(mana, View.Get(maker, _mana));
        }
    }

    [TestMethod]
    public void AShotIsNotSentThroughTheDomeToAShooterWhoHasWalkedIn()
    {
        Start(enemyAt: 30, Arrows);
        CreateDome(0, new([DeflectsTo.Shooter, DeflectsTo.Nowhere]));
        EntityId shot = Launch(new(8, 1, 0), new(-20, 0, 0), shooter: _user);
        Run(5);

        Assert.IsFalse(View.Exists(shot));
        Assert.AreEqual(100, View.Get(_user, _life));
    }

    // Such as a door that lets nothing but arrows of fire come near.
    [TestMethod]
    [DataRow(1f, 100)]
    [DataRow(0f, 90)]
    public void AVolumeThatLetsAShotInCanBeStruckByIt(float chance, double life)
    {
        Start(enemyAt: 30, Arrows);
        _enemy = _world.Create(new NewEntity
        {
            States = [_life.WithFull(), _mana.WithFull()],
            Volume = new Volume(VolumeShape.Box(new Vector3(1, 4, 4)), new Vector3(8, 0, 0)),
            Rules = [new Deflects([DeflectsTo.Nowhere]) { Chance = Formula.FromNumber(chance) }],
        });
        Run(1);
        Assert.IsNull(Use("bow", isOnce: true));
        Run(8);

        Assert.AreEqual(life, EnemyLife);
    }

    [TestMethod]
    [DataRow("\"to\": \"nowhere\", \"angle\": 90", "without 'angle'")]
    [DataRow("\"to\": \"facing\"", "without 'facing'")]
    [DataRow("\"to\": [\"currentTarget\", \"nowhere\"]", "without 'currentTarget'")]
    [DataRow("\"to\": \"ground\", \"bursts\": true", "without 'bursts'")]
    public void WhatAVolumeCannotDoIsFoundAtLoad(string members, string message)
    {
        _moreEntities = $$"""{ "id": "dome", "volume": { "shape": { "kind": "sphere", "size": [6, 6, 6], "facing": 0 } }, "rules": { "turns": { "rule": "abilities:deflects", {{members}} } } },""";
        Assert.Contains(message, Assert.ContainsSingle(Build(Arrows)).Message);
    }
}
