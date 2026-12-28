// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation.DotRecast.Tests;

[TestClass]
public sealed class CirclesInTheWayTests
{
    [TestMethod]
    public void VectorsFindTheCirclesThatATestOneByOneFinds()
    {
        const int Most = 11;
        Random random = new(1);
        CirclesInTheWay circles = new(Most);
        int met = 0;
        for (int round = 0; round < 4000; round++)
        {
            circles.Clear();
            for (int i = round % (Most + 1); i > 0; i--)
            {
                circles.Add(Place(), random.NextSingle());
            }
            Vector2 from = Place();
            Vector2 to = round % 10 == 0 ? from : Place();
            for (int first = 0; first <= circles.Count; first++)
            {
                int expected = circles.FindMetOneByOne(from, to, first);
                Assert.AreEqual(expected, circles.FindMetInVectors(from, to, first), $"round {round}, first {first}");
                met += expected >= 0 ? 1 : 0;
            }
        }
        Assert.IsGreaterThan(1000, met);

        Vector2 Place() => new(random.NextSingle() * 6, random.NextSingle() * 6);
    }
}
