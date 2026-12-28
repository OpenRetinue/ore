// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Orders;

namespace Ore.Simulation.Tests.Orders;

[TestClass]
public sealed class TimeWarpTests
{
    [TestMethod]
    public void TheCurveGoesThroughItsPointsNeverBackAndFindsWhenASecondIsShown()
    {
        (float Time, float ClipSeconds)[] points = [(0, 0.1f), (0.7f, 0.12f), (1.05f, 0.45f), (1.2f, 0.6f), (1.5f, 0.6f), (1.8f, 0.85f)];
        TimeWarp warp = new(points);

        foreach ((float time, float clipSeconds) in points)
        {
            Assert.AreEqual(clipSeconds, warp.GetClipSeconds(time), 1e-6f);
        }
        float[] shown = [.. Enumerable.Range(0, 1801).Select(index => warp.GetClipSeconds(index / 1000f))];
        Assert.IsTrue(shown.Zip(shown.Skip(1)).All(static pair => pair.Second >= pair.First && pair.Second - pair.First < 0.002f));
        Assert.AreEqual(0.3f, warp.GetClipSeconds(warp.FindTime(0.3f)), 1e-6f);
        Assert.AreEqual(0, warp.FindTime(0.1f));
        Assert.AreEqual(1.2f, warp.FindTime(0.6f), 0.005f, "the first of the seconds in which it is held");
    }
}
