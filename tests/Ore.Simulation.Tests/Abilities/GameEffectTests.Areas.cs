// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class GameEffectTests
{
    [TestMethod]
    [DataRow(4.4f, 90)]
    [DataRow(4.6f, 100)]
    public void AnAreaReachesSomebodyInTheirHitboxWithTheShareAtItsEdge(float away, double left)
    {
        Start("""
            "targets": "point", "range": { "most": 15 }, "do": [{ "area": { "sphere": 3, "counts": "anybody", "atEdge": 0.5, "do": [{ "strike": { "harm": [{ "least": 20 }] } }] } }]
            """);
        EntityId shoulder = _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Hitbox = new Hitbox(1.5f, 1.8f), Place = new(new Vector3(8 + away, 0, 0)) });

        Use(new(new NavigationPlace(new(8, 0, 0))));
        Run(2);

        Assert.AreEqual(left, LifeOf(shoulder));
    }

    [TestMethod]
    [DataRow(3.9f, 90)]
    [DataRow(4.1f, 100)]
    public void AnAreaReachesSomebodyAtTheirBoundingRadiusInPlaceOfTheirHitbox(float away, double left)
    {
        Start("""
            "targets": "enemy", "range": { "most": 15 }, "do": [{ "area": { "sphere": 3, "counts": "anybody", "atEdge": 0.5, "do": [{ "strike": { "harm": [{ "least": 20 }] } }] } }]
            """);
        EntityId target = Create(8);
        EntityId tall = CreateTall(8 + away);

        Use(new(target));
        Run(2);

        Assert.AreEqual(80, LifeOf(target));
        Assert.AreEqual(left, LifeOf(tall));
    }

    // They stand at 8 and look along Z, with their hitbox 5 m ahead, half a metre wide to each side and from 0 to 1 m up. The ball around its middle has 2 m.
    [TestMethod]
    [DataRow(0f, false, 100)]
    [DataRow(3.6f, false, 80)]
    [DataRow(3.4f, false, 100)]
    [DataRow(2.2f, true, 80)]
    [DataRow(1.8f, true, 100)]
    public void AnAreaReachesAHitboxThatStandsApartAndTheBallAroundItsMiddle(float ahead, bool hasBall, double left)
    {
        Start("""
            "targets": "point", "range": { "most": 15 }, "do": [{ "area": { "sphere": 1, "counts": "anybody", "do": [{ "strike": { "harm": [{ "least": 20 }] } }] } }]
            """);
        EntityId arm = _world.Create(new NewEntity
        {
            States = [_life.WithFull()],
            Body = new CylinderShape(0.4f, 1.8f),
            Hitbox = new Hitbox(0.5f, 1) { Offset = new BodyOffset { Ahead = 5 } },
            BoundingRadius = hasBall ? 2 : null,
            Place = new(new Vector3(8, 0, 0)),
        });

        Use(new(new NavigationPlace(new(8, 0, ahead))));
        Run(2);

        Assert.AreEqual(left, LifeOf(arm));
    }

    // The box is 1 m wide and 3 m deep. The sphere has its middle at (6.1, z) and the lane is 0.5 m wide to each side of the X axis, and the box is beside it.
    [TestMethod]
    [DataRow("\"sphere\": 1", 6.1f, 2.6f, 0f, 80)]
    [DataRow("\"sphere\": 1", 6.3f, 2.8f, 0f, 100)]
    [DataRow("\"around\": \"user\", \"length\": 10, \"width\": 1", 8f, 1.9f, 0f, 80)]
    [DataRow("\"around\": \"user\", \"length\": 10, \"width\": 1", 8f, 1.9f, MathF.PI / 2, 100)]
    public void AnAreaReachesAHitboxThatIsABoxAsItIsTurned(string size, float aimedAt, float away, float facing, double left)
    {
        Start($$"""
            "targets": "point", "range": { "most": 15 }, "do": [{ "area": { {{size}}, "counts": "anybody", "do": [{ "strike": { "harm": [{ "least": 20 }] } }] } }]
            """);
        EntityId beast = _world.Create(new NewEntity
        {
            States = [_life.WithFull()],
            Body = new CylinderShape(0.2f, 1.8f),
            Hitbox = new Hitbox(new Vector3(1, 1.8f, 3)),
            Place = new(new Vector3(5, 0, away)),
            Facing = facing,
        });

        Use(new(new NavigationPlace(new(aimedAt, 0, 0.5f))));
        Run(2);

        Assert.AreEqual(left, LifeOf(beast));
    }

    [TestMethod]
    public void TheEdgeOfASpreadingAreaComesToTheBoundingRadius()
    {
        Start("""
            "targets": "enemy", "range": { "most": 15 }, "do": [{ "area": { "sphere": 3, "counts": "anybody", "speed": 1, "do": [{ "strike": { "harm": [{ "least": 20 }] } }] } }]
            """);
        EntityId target = Create(8);
        EntityId tall = CreateTall(10);

        Use(new(target));
        Run(10);
        Assert.AreEqual(100, LifeOf(tall), "the edge is less than 1 m out");
        // It comes to the ball after 1 s, and to the hitbox after 1.55 s.
        Run(5);
        Assert.AreEqual(80, LifeOf(tall));
    }

    // The one beside stands 1.2 m from the middle of the lane, which is 0.5 m to its edge. So it enters their ball, and not their hitbox.
    [TestMethod]
    [DataRow("\"length\": 10, \"width\": 1", 100)]
    [DataRow("\"length\": 10, \"width\": 1, \"speed\": 20", 100)]
    [DataRow("\"sphere\": 10", 80)]
    public void ALaneReachesSomebodyAtTheirHitboxAndASphereAtTheirBoundingRadius(string size, double leftBeside)
    {
        Start($$"""
            "targets": "enemy", "range": { "most": 15 }, "do": [{ "area": { "around": "user", {{size}}, "counts": "anybody", "do": [{ "strike": { "harm": [{ "least": 20 }] } }] } }]
            """);
        EntityId target = Create(8);
        EntityId within = CreateTall(5);
        EntityId beside = CreateTall(5, z: 1.2f);

        Use(new(target));
        Run(8);

        Assert.AreEqual(80, LifeOf(target));
        Assert.AreEqual(80, LifeOf(within));
        Assert.AreEqual(leftBeside, LifeOf(beside));
    }

    private EntityId CreateTall(float x, float z = 0) => _world.Create(new NewEntity
    {
        States = [_life.WithFull()],
        Body = new CylinderShape(0.2f, 1.8f),
        Hitbox = new Hitbox(0.45f, 1.8f),
        BoundingRadius = 1,
        Place = new(new Vector3(x, 0, z)),
    });
}
