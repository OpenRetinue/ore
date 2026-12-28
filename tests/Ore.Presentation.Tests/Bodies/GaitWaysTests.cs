// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Presentation.Bodies;

namespace Ore.Presentation.Tests.Bodies;

[TestClass]
public sealed class GaitWaysTests
{
    private static readonly GaitClip Clip = new(1, 1);

    [TestMethod]
    [DataRow(false, false, 80, GaitSide.Forward, false, 80)]
    [DataRow(false, false, 100, GaitSide.Forward, true, -80)]
    [DataRow(false, false, -180, GaitSide.Forward, true, 0)]
    [DataRow(true, false, -170, GaitSide.Back, false, 10)]
    [DataRow(true, true, 100, GaitSide.Left, false, 10)]
    [DataRow(true, true, -80, GaitSide.Left, true, 10)]
    public void TheClipThatGoesNearestToTheWayIsPlayed(bool hasBack, bool hasLeft, float way, GaitSide side, bool isReversed, float rest)
    {
        GaitWay found = new GaitWays(hasBack ? Clip : null, hasLeft ? Clip : null, null).Find(float.DegreesToRadians(way));

        Assert.AreEqual((side, isReversed), (found.Side, found.IsReversed));
        Assert.AreEqual(rest, float.RadiansToDegrees(found.RestRadians), 0.01f);
    }

    [TestMethod]
    public void TheClipChangesOnlyWellBeyondTheMiddle()
    {
        GaitWays ways = new(null, null, null);
        GaitWay way = ways.Find(0);
        way = ways.Find(float.DegreesToRadians(98), way);
        Assert.IsFalse(way.IsReversed);
        way = ways.Find(float.DegreesToRadians(102), way);
        Assert.IsTrue(way.IsReversed);
        way = ways.Find(float.DegreesToRadians(82), way);
        Assert.IsTrue(way.IsReversed);
        Assert.IsFalse(ways.Find(float.DegreesToRadians(78), way).IsReversed);
    }
}
