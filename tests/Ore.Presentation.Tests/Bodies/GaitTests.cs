// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Presentation.Bodies;

namespace Ore.Presentation.Tests.Bodies;

[TestClass]
public sealed class GaitTests
{
    private static readonly GaitClip Walk = new(1.5f, 1.1f);
    private static readonly GaitClip Run = new(4, 0.7f);
    private static readonly GaitClip Sprint = new(7, 0.6f);
    private static readonly Gait Gait = new([Walk, Run, Sprint]);

    [TestMethod]
    [DataRow(0.5f, 1f)]
    [DataRow(1.5f, 1f)]
    [DataRow(2.5f, 1f)]
    [DataRow(-2.5f, 1f)]
    [DataRow(4f, 1f)]
    [DataRow(5f, 1f)]
    [DataRow(9f, 1f)]
    [DataRow(5f, 2f)]
    public void FootOnTheGroundDoesNotSlide(float speed, float scale)
    {
        GaitPace pace = Gait.GetPace(speed, scale);

        // Where each clip has a foot that stands, as seen from the body, a tenth of a cycle later.
        const float Part = 0.1f;
        GaitClip[] clips = [Walk, Run, Sprint];
        float foot = float.Lerp(clips[pace.Slower].Stride, clips[pace.Faster].Stride, pace.Share) * Part * scale;
        float body = MathF.Abs(speed) * Part / pace.CyclesPerSecond;
        Assert.AreEqual(body, foot, 1e-4f);
    }

    [TestMethod]
    [DataRow(0.5f, 0, 0, 0f)]
    [DataRow(2.75f, 0, 1, 0.5f)]
    [DataRow(4f, 1, 1, 0f)]
    [DataRow(6.25f, 1, 2, 0.75f)]
    [DataRow(9f, 2, 2, 0f)]
    public void ClipsNextToTheSpeedAreBlended(float speed, int slower, int faster, float share)
    {
        GaitPace pace = Gait.GetPace(speed);

        Assert.AreEqual((slower, faster), (pace.Slower, pace.Faster));
        Assert.AreEqual(share, pace.Share, 1e-5f);
    }

    [TestMethod]
    public void WhoeverStandsTakesNoSteps() => Assert.AreEqual(0, Gait.GetPace(0).CyclesPerSecond);

    [TestMethod]
    public void ClipsThatAreNoGaitAreRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new Gait([]));
        Assert.ThrowsExactly<ArgumentException>(() => new Gait([Run, Walk]));
        Assert.ThrowsExactly<ArgumentException>(() => new Gait([new GaitClip(0, 1)]));
        Assert.ThrowsExactly<ArgumentException>(() => new Gait([new GaitClip(1, 0)]));
    }
}
