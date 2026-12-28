// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    [TestMethod]
    [DataRow("\"standsStill\": true", DisplayName = "Stands still")]
    [DataRow("\"standsStill\": true, \"missEnds\": false", DisplayName = "Stands still and serves out the miss")]
    [DataRow("\"missEnds\": false", DisplayName = "Goes along")]
    [DataRow("\"missEnds\": false, \"runsIn\": { \"speed\": 6, \"to\": 1 }", DisplayName = "Runs in")]
    public void WhoeverIsThrownOutOfReachBeginsNoBlowUntilTheyAreBack(string with)
    {
        Start(enemyAt: 1.5f, Bite.Replace("\"standsStill\": true", with, StringComparison.Ordinal));
        Use("bite");
        RunUntil("started bite");
        Run(1);
        _told.Clear();
        _world.Attach(_user, new Fling(-MathF.PI / 2, 5, 1.5f));
        RunUntil("started bite");

        Assert.IsFalse(Has(_user, typeof(Fling)));
        Assert.IsGreaterThan(-1, View.GetPlace(_user).Position.X);
        RunUntil("used bite");
    }
}
