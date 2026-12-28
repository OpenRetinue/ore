// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Formations;

namespace Ore.Simulation.Tests.Formations;

[TestClass]
public sealed class LeaderTrailTests
{
    [TestMethod]
    public void TrailKeepsTheNewestPointsASpacingApart()
    {
        Vector3[] points = new Vector3[3];
        int count = 0;

        for (int step = 0; step <= 18; step++)
        {
            count = LeaderTrail.Record(points, count, new(step * 0.25f, 0, 0), spacingMeters: 1, jumpMeters: 3);
        }

        Assert.AreEqual(3, count);
        Assert.AreSequenceEqual(new Vector3[] { new(2, 0, 0), new(3, 0, 0), new(4, 0, 0) }, points);
    }

    [TestMethod]
    public void TrailStartsAfreshWhenTheLeaderJumps()
    {
        Vector3[] points = [new(0, 0, 0), new(1, 0, 0), default];

        int count = LeaderTrail.Record(points, 2, new(20, 0, 0), spacingMeters: 1, jumpMeters: 3);

        Assert.AreEqual(1, count);
        Assert.AreEqual(new Vector3(20, 0, 0), points[0]);
    }

    // The leader came along X, stands at the corner and goes on along Z.
    [TestMethod]
    [DataRow(0f, 10f, 5f, 0f)]
    [DataRow(1.5f, 10f, 3.5f, 0f)]
    [DataRow(4f, 10f, 1f, 0f)]
    [DataRow(6f, 9f, 0f, 0f)]
    [DataRow(7.5f, 7.5f, 0f, 0f)]
    [DataRow(50f, 6f, 0f, 41f, DisplayName = "Further than the trail goes back")]
    public void PointBehindFollowsThePathAndThenTheTrail(float distance, float x, float z, float expectedMissing)
    {
        Vector3[] trail = [new(6, 0, 0), new(8, 0, 0)];
        Vector3 leader = new(10, 0, 0);

        Vector3 point = LeaderTrail.PointBehind(trail, leader, [new(10, 0, 2), new(10, 0, 5)], distance, out float missing);

        Assert.AreEqual(0, Vector3.Distance(new(x, 0, z), point), 1e-4f, $"{point}");
        Assert.AreEqual(expectedMissing, missing, 1e-4f);
    }

    [TestMethod]
    public void PointBehindALeaderThatStandsIsOnItsTrail()
    {
        Vector3[] trail = [new(6, 0, 0), new(8, 0, 0)];

        Assert.AreEqual(new Vector3(7, 0, 0), LeaderTrail.PointBehind(trail, new(9, 0, 0), [], 2, out _));
    }

    [TestMethod]
    public void LeaderAtNoPointIsRefused() =>
        Assert.ThrowsExactly<ArgumentException>(
            () => LeaderTrail.Record(new Vector3[2], 0, new(float.NaN, 0, 0), spacingMeters: 1, jumpMeters: 3));

    [TestMethod]
    public void JumpWithinTheSpacingIsRefused() =>
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => LeaderTrail.Record(new Vector3[2], 0, default, spacingMeters: 1, jumpMeters: 1));
}
