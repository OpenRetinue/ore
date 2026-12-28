// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

/// <content>Somebody whose hitbox stands apart from their body: what comes at them goes there, and where they stand is where their body is.</content>
public sealed partial class AbilityTests
{
    private const string Punch = """
        "id": "punch", "targets": ["enemy", "direction"], "range": { "most": 1.5 }, "needsSight": true, "isImmediate": true, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }]
        """;

    // They look along Z, so that right of them is along -X.
    private EntityId CreateArm(float x, float ahead, float right, float up) => _world.Create(new NewEntity
    {
        States = [_life.WithFull(), _mana.WithFull()],
        Body = new CylinderShape(0.4f, 1.8f),
        Hitbox = new Hitbox(0.6f, 1.5f) { Offset = new BodyOffset { Ahead = ahead, Right = right, Up = up } },
        Place = new(new Vector3(x, 0, 0)),
    });

    // The hitbox is at (9, 3, 2.5). On the way from the eyes to its middle the wall is 1.1 m aside of the way to the body.
    [TestMethod]
    [DataRow(0f, null)]
    [DataRow(1.3f, "abilities:no_sight")]
    public void AShotIsAimedAtAHitboxThatStandsApartAndPassesTheTrunkAtTheSamePoint(float wallAt, string? refused)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(0.2f, 20, 1), Quaternion.Identity), new(4, 0, wallAt));
        Start(enemyAt: 8, SparkWith(members: "\"needsSight\": true, \"isImmediate\": true,"));
        EntityId trunk = _enemy;
        _enemy = CreateArm(8, ahead: 2.5f, right: -1, up: 3);

        Assert.AreEqual(refused, Use("spark", isOnce: true)?.Kind.Value);
        Run(15);

        Assert.AreEqual(refused is null ? 90 : 100, EnemyLife);
        Assert.AreEqual(100, View.Get(trunk, _life));
    }

    // The box is 6 m deep, from (4, 0) on. The wall is before its middle, and its nearest point is in sight.
    [TestMethod]
    [DataRow(false, null)]
    [DataRow(true, "abilities:no_sight")]
    public void AllAimAtTheMiddleOfAHitboxThatIsABox(bool hasWall, string? refused)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        if (hasWall)
        {
            solids.Set(7, new BoxShape(new(0.2f, 20, 1), Quaternion.Identity), new(2, 0, 1.5f));
        }
        Start(enemyAt: -8, SparkWith(members: "\"needsSight\": true, \"isImmediate\": true,"));
        _enemy = _world.Create(new NewEntity
        {
            States = [_life.WithFull(), _mana.WithFull()],
            Body = new CylinderShape(0.4f, 1.8f),
            Hitbox = new Hitbox(new Vector3(1, 1.8f, 6)),
            Place = new(new Vector3(4, 0, 3)),
        });

        Assert.AreEqual(refused, Use("spark", isOnce: true)?.Kind.Value);
        Run(15);

        Assert.AreEqual(refused is null ? 90 : 100, EnemyLife);
        Assert.IsTrue(View.TryGetAim(_enemy, out TargetShape shape) && shape is { IsBox: true, IsVolume: false } && shape.GetStruckPoint(default) == shape.Middle);
    }

    // One hangs into the wall behind them and is beside the user. The other hangs beside the user, and stands far away.
    [TestMethod]
    [DataRow(1.5f, -4f, false, null)]
    [DataRow(1.5f, -4f, true, null)]
    [DataRow(8f, 7f, false, "abilities:too_far")]
    public void ABlowByHandReachesAndSeesTheBodyOfSomebodyWhoseHitboxStandsApart(float enemyAt, float right, bool isDirection, string? refused)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(0.2f, 20, 20), Quaternion.Identity), new(3, 0, 0));
        Start(enemyAt: -8, Punch);
        _enemy = CreateArm(enemyAt, ahead: 0, right, up: 1);
        AbilityTarget target = isDirection ? new(new NavigationPlace(new(5, 0, 0))) : new(_enemy);
        _world.Land();

        Assert.AreEqual(refused, _abilities.Check(View, _user, Find("punch"), target)?.Kind.Value);
        if (refused is null)
        {
            Assert.IsNull(_abilities.Use(_world, _user, Find("punch"), target, isOnce: true));
            Run(3);
            Assert.AreEqual(90, EnemyLife);
        }
    }

    // The second hitbox is right above the user, so there is no way to it along the ground.
    [TestMethod]
    [DataRow(4f, 4f, 0f, MathF.PI / 4)]
    [DataRow(4f, 0f, 4f, 1)]
    public void WhoeverFacesSomebodyTurnsToTheirHitboxAndShootsFromThere(float enemyAt, float ahead, float right, float facing)
    {
        Start(enemyAt: -8);
        _world.Remove(_user);
        _user = Create(0, facing: 1);
        _enemy = CreateArm(enemyAt, ahead, right, up: 5);
        _world.Land();
        _world.Attach(_user, new Face(_enemy));
        Run(20);

        Assert.AreEqual(facing, View.GetFacing(_user), 1e-3f);
        Vector3 start = new ShotStart(new BodyOffset { Ahead = 0.5f, Up = 1 }, Radius: 0.1f).GetPoint(View, _user, default, _enemy, default);
        float aheadOfThem = right == 0 ? 0.5f : 0;
        AssertNear(new(MathF.Sin(facing) * aheadOfThem, 1, MathF.Cos(facing) * aheadOfThem), start);
    }
}
