// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    // It comes round in 1.9 s.
    private const string Orb = """{ "id": "orb", "projectile": { "speed": 5, "seconds": 6, "radius": 0.2, "passesThrough": 20, "hitsAgainAfter": 1 } }, """;

    private static string WardWith(int count, string members = "") => $$"""
        "id": "ward", "targets": "self", "do": [{ "shoot": { "what": "orb", "count": {{count}}, "orbits": { "radius": 1.5 }{{members}} } }], "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }]
        """;

    private void UseWard()
    {
        _told.Clear();
        Assert.IsNull(_abilities.Use(_world, _user, Find("ward"), new(_user), isOnce: true));
        RunUntil("used ward");
    }

    private List<EntityId> FindFlying()
    {
        List<EntityId> flying = [];
        View.FindProjectiles(default, 100, flying);
        return flying;
    }

    [TestMethod]
    public void OrbsCircleEvenlyApartAroundTheUserAndGoOutWithThem()
    {
        _moreEntities = Orb;
        Start(enemyAt: 12, WardWith(3));
        UseWard();
        _world.PutBodies([new(_user, new NavigationPlace(new Vector3(3, 0, 0)))]);
        Run(2);

        Projectile[] orbs = [.. FindFlying().Select(View.GetProjectile)];
        Assert.HasCount(3, orbs);
        for (int index = 0; index < 3; index++)
        {
            Assert.AreEqual(1.5f, Vector3.Distance(new(3, 0.9f, 0), orbs[index].Position), 1e-3f);
            Assert.AreEqual(1.5f * MathF.Sqrt(3), Vector3.Distance(orbs[index].Position, orbs[(index + 1) % 3].Position), 1e-3f);
            Assert.AreEqual(5, orbs[index].Velocity.Length(), 1e-3f);
        }
        _world.Request(_life.Kill, new Kill(_user));
        Run(2);
        Assert.IsEmpty(FindFlying());
    }

    // It begins at z and goes toward x.
    [TestMethod]
    [DataRow(1.5f, 0, false, 100, 80, DisplayName = "In the ring, again after a round")]
    [DataRow(0, 1.5f, false, 90, 80, DisplayName = "Where it begins")]
    [DataRow(0.85f, 0, false, 100, 100, DisplayName = "Within the ring")]
    [DataRow(1.5f, 0, true, 100, 100, DisplayName = "Behind a wall")]
    public void AnOrbStrikesWhoeverItPassesOver(float x, float z, bool hasWall, double leftAtOnce, double left)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        if (hasWall)
        {
            solids.Set(7, new BoxShape(new(0.1f, 4, 4), Quaternion.Identity), new(0.75f, 1, 0));
        }
        _moreEntities = Orb;
        Start(enemyAt: 12, WardWith(1));
        EntityId near = Create(x, z: z);
        Run(1);
        UseWard();
        Run(2);
        Assert.AreEqual(leftAtOnce, View.Get(near, _life));
        Run(26);
        Assert.AreEqual(left, View.Get(near, _life));
    }

    [TestMethod]
    public void OrbsThatAreLetGoFlyAtTheTargetAndDoNotCountForTheLimit()
    {
        _moreEntities = Orb;
        Start(enemyAt: 8, WardWith(3, ", \"limit\": 3"), """ "id": "loose", "targets": "enemy", "range": { "most": 15 }, "do": [{ "when": "user.circling(ward) == 3", "releases": "ward" }] """);
        UseWard();
        Run(5);
        List<EntityId> loosed = FindFlying();
        Assert.IsNull(Use("loose", isOnce: true));
        RunUntil("used loose");
        UseWard();
        Run(1);

        Assert.HasCount(6, FindFlying());
        foreach (Projectile orb in loosed.Select(View.GetProjectile))
        {
            Assert.IsNull(orb.Circle);
            Assert.AreEqual(_enemy, orb.Target);
            Assert.IsGreaterThan(5.3f, orb.Seconds);
        }
        Run(20);
        Assert.AreEqual(70, EnemyLife);
    }

    [TestMethod]
    public void AtTheLimitTheOldestOrbsGoOutForNewOnes()
    {
        _moreEntities = Orb;
        Start(enemyAt: 12, WardWith(3, ", \"limit\": 4"));
        UseWard();
        Run(1);
        List<EntityId> first = FindFlying();
        Assert.HasCount(3, first);
        UseWard();
        Run(1);

        List<EntityId> after = FindFlying();
        Assert.HasCount(4, after);
        Assert.AreSequenceEqual([first[2]], first.Intersect(after));
    }
}
