// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using Ore.Simulation.Movement;

namespace Ore.Presentation.Tests;

[TestClass]
public sealed class LocomotionTests
{
    // Whoever faces +Z has +X to their left.
    [TestMethod]
    [DataRow(0f, 0f, 2f, 2f, 0f, DisplayName = "Forward along Z")]
    [DataRow(0f, 2f, 0f, 0f, -2f, DisplayName = "To the left")]
    [DataRow(MathF.PI / 2, 2f, 0f, 2f, 0f, DisplayName = "Forward along X")]
    [DataRow(MathF.PI / 2, 0f, 2f, 0f, 2f, DisplayName = "To the right")]
    [DataRow(MathF.PI, 0f, 2f, -2f, 0f, DisplayName = "Backward")]
    public void SpeedsAreThoseAsSeenFromTheBodyAlongTheGround(float facing, float x, float z, float forward, float right)
    {
        Locomotion feet = Locomotion.From(Change(facing, facing, new Vector3(x, 1, z)), ticksPerSecond: 20);

        Assert.AreEqual(forward, feet.ForwardSpeed, 1e-5f);
        Assert.AreEqual(right, feet.RightSpeed, 1e-5f);
        Assert.AreEqual(0, feet.TurnRate);
    }

    [TestMethod]
    public void TurnGoesTheShortWayRound()
    {
        Assert.AreEqual(4, Locomotion.From(Change(3.1f, 3.3f - MathF.Tau, default), ticksPerSecond: 20).TurnRate, 1e-4f);
        Assert.AreEqual(-4, Locomotion.From(Change(0.1f, -0.1f, default), ticksPerSecond: 20).TurnRate, 1e-4f);
    }

    private static BodyChange Change(float facingBefore, float facing, Vector3 velocity) =>
        new(default, BodyChangeCauses.None, default, facingBefore, default, facing, velocity);
}
