// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Presentation.Bodies;

namespace Ore.Presentation.Tests.Bodies;

[TestClass]
public sealed class ActionTimingTests
{
    [TestMethod]
    [DataRow(0.2f, 0f)]
    [DataRow(0.4f, 0f)]
    [DataRow(1f, 0f)]
    [DataRow(0f, 0f)]
    [DataRow(0.3f, 2f)]
    public void MarkFallsOnTheEffectAndWaitsWhileTheActionLasts(float windUp, float lasts)
    {
        ActionTiming timing = new(clipSeconds: 1, mark: 0.4f, windUp, lasts, recovery: 0.5f);

        Assert.AreEqual(0.4f, timing.GetPosition(windUp), 1e-5f);
        Assert.AreEqual(0.4f, timing.GetPosition(windUp + lasts), 1e-5f);
        Assert.IsGreaterThan(0.4f, timing.GetPosition(windUp + lasts + 0.1f));
    }

    [TestMethod]
    [DataRow(0.3f, 2f, 0.3f, DisplayName = "Shorter, so it is faster")]
    [DataRow(2f, 1f, 0.6f, DisplayName = "Longer, so the body is ready early")]
    [DataRow(0f, 1f, 0.6f, DisplayName = "None, so the clip plays out unless something else begins")]
    public void RestIsNeverSlowed(float recovery, float rate, float seconds)
    {
        ActionTiming timing = new(clipSeconds: 1, mark: 0.4f, windUp: 0.5f, lasts: 0, recovery);

        Assert.AreEqual(rate, timing.RecoveryRate, 1e-5f);
        Assert.AreEqual(0.5f + seconds, timing.End, 1e-5f);
        Assert.AreEqual(1, timing.GetPosition(timing.End + 5));
    }

    [TestMethod]
    [DataRow(false, 0.4f)]
    [DataRow(true, 0.7f)]
    public void TheClipOfASwingWithLaterBlowsGoesOnThroughThem(bool hasLaterBlows, float seconds)
    {
        BodyAction action = new(default, WindUp: 0.4f, Lasts: 0.5f, Recovery: 0.4f, Elapsed: 0) { HasLaterBlows = hasLaterBlows };
        ActionPhases phases = new(action, mainSeconds: 1.2f, hitAt: 0.4f, recoverSeconds: null, enterSeconds: null, hasHold: false);

        Assert.AreEqual(seconds, phases.At(0.7f).Seconds, 1e-5f);
    }

    // A body that plays the clip on and one that comes into view later have to look alike.
    [TestMethod]
    public void PlayingOnAndComingLaterGiveTheSame()
    {
        ActionTiming timing = new(clipSeconds: 1.2f, mark: 0.5f, windUp: 0.8f, lasts: 0.4f, recovery: 0.3f);
        const float Step = 1f / 1024;
        float played = 0;
        for (int step = 0; step < 2048; step++)
        {
            Assert.AreEqual(played, timing.GetPosition(step * Step), 0.01f);
            played += timing.GetRate(step * Step) * Step;
        }
    }
}
