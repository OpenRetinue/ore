// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Volley = """
        "id": "volley", "targets": ["enemy", "breakable", "point"], "range": { "most": 15 },
        "do": [{ "shoot": { "what": "ball", "to": "TO", "within": WITHIN, MEMBERS } }], "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }]
        """;

    // The target stands at 8 m, two others 2 m and 4 m beside it, and one beyond the 5 m.
    private EntityId[] StartVolley(string members, string to = "among", int within = 5)
    {
        Start(enemyAt: 8, Volley.Replace("TO", to, StringComparison.Ordinal).Replace("WITHIN", $"{within}", StringComparison.Ordinal).Replace("MEMBERS", members, StringComparison.Ordinal));
        EntityId[] all = [_enemy, Create(8, z: 2), Create(8, z: 4), Create(8, z: 9)];
        Run(1);
        return all;
    }

    private double[] LifeOf(IEnumerable<EntityId> all) => [.. all.Select(who => View.Get(who, _life))];

    [TestMethod]
    [DataRow("\"count\": 3", new double[] { 90, 90, 90, 100 })]
    [DataRow("\"count\": 5", new double[] { 80, 80, 90, 100 })]
    [DataRow("\"count\": 5, \"every\": 0.2", new double[] { 80, 80, 90, 100 })]
    [DataRow("\"count\": 2", new double[] { 90, 90, 100, 100 })]
    [DataRow("\"count\": 3, \"most\": \"user.level\"", new double[] { 80, 90, 100, 100 })]
    [DataRow("\"count\": 3, \"most\": 1", new double[] { 70, 100, 100, 100 })]
    [DataRow("\"count\": 3, \"from\": \"above\", \"height\": 10, \"slant\": 20", new double[] { 90, 90, 90, 100 })]
    [DataRow("\"count\": 3, \"most\": 2, \"prefers\": { \"power\": \"distance\" }", new double[] { 80, 100, 90, 100 })]
    public void ShotsAreSharedInTurnAmongTheTargetAndTheNearestToIt(string members, double[] left)
    {
        EntityId[] all = StartVolley(members);
        Assert.IsNull(Use("volley", isOnce: true));
        Run(20);

        Assert.AreSequenceEqual(left, LifeOf(all));
    }

    // What breaks stands 2 m beside the one enemy and 2 m before the other. Whoever aims at it strikes it first.
    [TestMethod]
    [DataRow("", 0, new double[] { 90, 90, 100 })]
    [DataRow(", \"prefers\": { \"enemies_first\": \"-target.breaks\" }", 0, new double[] { 90, 100, 90 })]
    [DataRow(", \"prefers\": { \"enemies_first\": \"-target.breaks\" }", 1, new double[] { 90, 90, 100 })]
    public void WhatBreaksGetsAShotOnlyIfNoEnemyIsLeftOrIfItIsTheTarget(string prefers, int target, double[] left)
    {
        EntityId[] all = StartVolley($"\"count\": 2, \"targets\": [\"enemy\", \"breakable\"]{prefers}");
        _crates.Add(all[1]);
        Assert.IsNull(_abilities.Use(_world, _user, Find("volley"), new(all[target]), isOnce: true));
        Run(20);

        Assert.AreSequenceEqual(left, LifeOf(all[..3]));
    }

    [TestMethod]
    public void TheNearestIsTheBestWhereSomebodyIsPreferred()
    {
        EntityId[] all = StartVolley("\"targets\": [\"enemy\", \"breakable\"], \"prefers\": { \"enemies_first\": \"-target.breaks\" }", to: "nearest", within: 9);
        _crates.Add(_enemy);
        Assert.IsNull(Use("volley", isOnce: true));
        Run(20);

        Assert.AreSequenceEqual((double[])[100, 90, 100, 100], LifeOf(all));
    }

    [TestMethod]
    [DataRow("\"count\": 2", false, new double[] { 90, 100, 100, 100 })]
    [DataRow("\"count\": 2, \"needsSight\": true", false, new double[] { 90, 100, 90, 100 })]
    [DataRow("\"count\": 4, \"needsSight\": true", true, new double[] { 100, 100, 80, 100 })]
    public void WhoeverStandsBehindAWallIsLeftOutOnlyWithNeedsSightAndNeverTheTarget(string members, bool hidesTarget, double[] left)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        solids.Set(7, new BoxShape(new(0.4f, 20, 0.6f), Quaternion.Identity), new(4, 0, 1));
        if (hidesTarget)
        {
            solids.Set(8, new BoxShape(new(0.4f, 20, 0.6f), Quaternion.Identity), new(4, 0, 0));
        }
        EntityId[] all = StartVolley(members);
        Assert.IsNull(Use("volley", isOnce: true));
        Run(20);

        Assert.AreSequenceEqual(left, LifeOf(all));
    }

    // Four shots, 0.3 s apart. The first is on its way to the target as the others go.
    [TestMethod]
    [DataRow(new[] { 1 }, 4)]
    [DataRow(new[] { 0 }, 4)]
    [DataRow(new[] { 0, 1, 2 }, 1)]
    public void WhoeverIsGoneWhenTheirShotLeavesIsPassedOver(int[] gone, int shots)
    {
        EntityId[] all = StartVolley("\"count\": 4, \"every\": 0.3");
        Assert.IsNull(Use("volley", isOnce: true));
        (List<int> steps, List<Vector3> ways) = WatchShots(20, step =>
        {
            if (step == 0)
            {
                foreach (int index in gone)
                {
                    _world.Remove(all[index]);
                }
            }
        });

        Assert.HasCount(shots, steps);
        // Which one each was aimed at, by its place beside the first.
        int[] at = [.. ways.Select(static way => (int)MathF.Round(way.Z / way.X * 4))];
        Assert.AreSequenceEqual(gone switch { [1] => (int[])[0, 2, 0, 2], [0] => [0, 1, 2, 1], _ => [0] }, at);
    }

    // The target is gone after the first shot. Whom the others are for is asked of the maker, whose bonus they have.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ShotsAreThoseOfTheMakerAlsoOnceTheTargetIsGone(bool isTotemAtPeace)
    {
        EntityId totem = StartWithTotem("""
            "targets": "enemy", "do": [{ "shoot": { "what": "ball", "to": "among", "within": 5, "count": 3, "every": 0.3 } }], "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }]
            """);
        EntityId[] others = [Create(8, z: 2), Create(8, z: 4)];
        _world.Attach(_user, new HarmBonus { Share = 1 });
        if (isTotemAtPeace)
        {
            _peaces.UnionWith(others.Select(other => (totem, other)));
        }
        _world.Land();
        Assert.IsNull(_abilities.Use(_world, totem, Find("zap"), new(_enemy), isOnce: true));
        WatchShots(20, step =>
        {
            if (step == 0)
            {
                _world.Remove(_enemy);
            }
        });

        Assert.AreSequenceEqual((double[])[80, 80], LifeOf(others));
    }

    [TestMethod]
    [DataRow(1.5f, new double[] { 90, 80, 100, 100 })]
    [DataRow(-9, new double[] { 100, 100, 100, 100 })]
    public void AtAPointTheyAreSharedAmongTheNearestToIt(float z, double[] left)
    {
        EntityId[] all = StartVolley("\"count\": 3, \"most\": 2");
        Assert.IsNull(_abilities.Use(_world, _user, Find("volley"), new(new NavigationPlace(new Vector3(8, 0, z))), isOnce: true));
        Run(20);

        Assert.AreSequenceEqual(left, LifeOf(all));
    }
}
