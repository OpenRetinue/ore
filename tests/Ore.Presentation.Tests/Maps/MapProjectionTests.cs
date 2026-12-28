// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Presentation.Maps;

namespace Ore.Presentation.Tests.Maps;

[TestClass]
public sealed class MapProjectionTests
{
    [TestMethod]
    // Half a turn has -Z up and +X on the right, as a camera behind the back sees it.
    [DataRow(MathF.PI, 10, -20)]
    [DataRow(0, -10, 20)]
    [DataRow(MathF.PI / 2, 20, 10)]
    public void TheMapTurnsAboutItsMiddleAndLeadsBackToTheWorld(float facing, float right, float up)
    {
        MapProjection map = new(new(100, 3, 50), facing, PixelsPerMeter: 4);
        Vector3 place = new(110, 7, 70);

        Vector2 point = map.ToMap(place);

        Assert.AreEqual(0, Vector2.Distance(new Vector2(right, -up) * 4, point), 0.001f);
        Assert.AreEqual(0, Vector3.Distance(place, map.ToWorld(point, height: 7)), 0.001f);
        // An icon of somebody who looks there points there.
        Assert.AreEqual(MapFrame.Round(1).Place(point).Direction, map.TurnOf(MathF.Atan2(10, 20)), 0.001f);
    }

    [TestMethod]
    public void WhatIsOutsideIsHeldAtTheEdgeOnTheLineFromTheMiddle()
    {
        MapFrame round = MapFrame.Round(50), wide = MapFrame.Rectangle(new(200, 100));

        Assert.AreEqual(new MapSpot(new(30, -40), false, MathF.Atan2(30, 40)), round.Place(new(30, -40)));
        Assert.AreEqual(new MapSpot(new(30, -40), true, MathF.Atan2(30, 40)), round.Place(new(60, -80)));
        Assert.AreEqual(new MapSpot(new(60, 40), false, MathF.Atan2(60, -40)), wide.Place(new(60, 40)));
        Assert.AreEqual(new MapSpot(new(-100, 25), true, MathF.Atan2(-400, -100)), wide.Place(new(-400, 100)));
    }
}
