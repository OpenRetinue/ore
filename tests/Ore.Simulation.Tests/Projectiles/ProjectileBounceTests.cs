// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Projectiles;

namespace Ore.Simulation.Tests.Projectiles;

[TestClass]
public sealed class ProjectileBounceTests
{
    [TestMethod]
    public void ItKeepsAShareOfTheSpeedTowardsTheSurfaceAndLosesOneAlongIt() =>
        Assert.AreEqual(new Vector3(6, 3, 0), ProjectileBounce.Reflect(new(8, -6, 0), Vector3.UnitY, elasticity: 0.5f, friction: 0.25f));

    [TestMethod]
    public void WhatAlreadyMovesAwayFromTheSurfaceIsNotTurnedBack() =>
        Assert.AreEqual(new Vector3(2, 3, 0), ProjectileBounce.Reflect(new(2, 3, 0), Vector3.UnitY, elasticity: 0.5f, friction: 0));
}
