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
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Meteor = """
        "id": "meteor", "targets": ["enemy", "point"], "range": { "most": 15 },
        "do": [{ "shoot": { "what": "ball", "from": "above", "height": 10 MEMBERS } }], "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }]
        """;

    private static string MeteorWith(string members) => Meteor.Replace("MEMBERS", members, StringComparison.Ordinal);

    private EntityId FindFirstShot()
    {
        List<EntityId> flying = [];
        for (int steps = 0; flying.Count == 0; steps++)
        {
            Assert.IsLessThan(20, steps);
            Run(1);
            View.FindProjectiles(default, 100, flying);
        }
        return Assert.ContainsSingle(flying);
    }

    // 10 m above the middle of the body, or above the point, and on the side of the user.
    [TestMethod]
    [DataRow("", false, 8, 10.9f)]
    [DataRow("", true, 8, 10)]
    [DataRow(", \"slant\": 45", false, -2, 10.9f)]
    public void AShotFromAboveComesDownOnItsTargetFromTheSideOfTheUser(string members, bool isAtPoint, float x, float y)
    {
        Start(enemyAt: 8, MeteorWith(members));
        AbilityTarget target = isAtPoint ? new(new NavigationPlace(new Vector3(8, 0, 0))) : new(_enemy);
        Assert.IsNull(_abilities.Use(_world, _user, Find("meteor"), target, isOnce: true));
        EntityId shot = FindFirstShot();
        Projectile flying = View.GetProjectile(shot);
        AssertNear(new(x, y, 0), flying.Position - (flying.Velocity * ((flying.Position.Y - y) / flying.Velocity.Y)));
        List<EntityId> rules = [];
        View.FindRules(shot, rules);
        AssertNear(new(0, 1.35f, 0), rules.Select(View.GetParameters).OfType<AbilityShot>().Single().From!.Value.Point);
        Run(20);

        Assert.AreEqual(90, EnemyLife);
    }

    // It comes down in half a second, in which they go 3 m across.
    [TestMethod]
    [DataRow("", false)]
    [DataRow(", \"leads\": true", true)]
    [DataRow(", \"leads\": true, \"slant\": 45", true)]
    public void AShotFromAboveThatLeadsComesDownWhereTheTargetWillBe(string members, bool isStruck)
    {
        Start(enemyAt: 8, MeteorWith(members));
        _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(8, 0, -6)))]);
        _world.Attach(_enemy, new MoveTo(new Walk(new NavigationPlace(new Vector3(8, 0, 12)), 6)));
        Run(4);
        Assert.IsNull(Use("meteor", isOnce: true));
        Run(15);

        Assert.AreEqual(isStruck ? 90 : 100, EnemyLife);
    }

    [TestMethod]
    public void AShotFromAboveNeedsAPlaceAndNoDirection() =>
        Assert.Contains("says only which way", Assert.ContainsSingle(Build(MeteorWith("").Replace("\"point\"", "\"direction\"", StringComparison.Ordinal))).Message);

    // The underside of the roof is at 7.9 m.
    [TestMethod]
    [DataRow("", 7.7f, 90)]
    [DataRow(", \"roof\": \"stops\"", 10.9f, 100)]
    public void UnderARoofAShotFromAboveBeginsBelowItOrEndsThere(string members, float height, double life)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(6, 0.2f, 6), Quaternion.Identity), new(8, 8, 0));
        Start(enemyAt: 8, MeteorWith(members));
        Assert.IsNull(Use("meteor", isOnce: true));
        float highest = View.GetProjectile(FindFirstShot()).Position.Y;
        Run(20);

        // It is seen after its first step, or before it.
        Assert.IsInRange(height - 2.01f, height + 0.01f, highest);
        Assert.AreEqual(life, EnemyLife);
    }
}
