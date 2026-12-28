// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;

namespace Ore.Simulation.Tests.Movement;

[TestClass]
public sealed class TurningTests
{
    [TestMethod]
    [DataRow(0, 1f, 0f, 1f)]
    [DataRow(0, -1f, 0f, -1f)]
    [DataRow(0, 0.1f, -1f, 1f, DisplayName = "Nearly behind")]
    [DataRow(3, -1f, 0f, 4 - MathF.Tau, DisplayName = "Over the back")]
    public void TurnIsLimitedAndGoesTheShortWay(float facing, float x, float z, float expected)
    {
        float turned = Turning.Toward(facing, new(x, 5, z), 1, out bool isFacing);

        Assert.IsFalse(isFacing);
        Assert.AreEqual(expected, turned, 1e-5f);
    }

    [TestMethod]
    public void TurnEndsFacingTheDirection()
    {
        float turned = Turning.Toward(0, new(3, 0, 3), 1, out bool isFacing);

        Assert.IsTrue(isFacing);
        Assert.AreEqual(MathF.PI / 4, turned, 1e-6f);
        Assert.AreEqual(turned, Turning.Toward(turned, new(0, 1, 0), 1, out isFacing), "there is no direction in a height");
        Assert.IsTrue(isFacing);
    }
}
