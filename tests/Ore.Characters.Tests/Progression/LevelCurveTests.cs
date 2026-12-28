// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Progression;

namespace Ore.Characters.Tests.Progression;

[TestClass]
public sealed class LevelCurveTests
{
    private static readonly LevelCurve Curve = new(1, [0, 100, 400]);

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(25, 1.25)]
    [DataRow(100, 2)]
    [DataRow(250, 2.5)]
    [DataRow(400, 3)]
    public void ExperienceAndLevelGrowTogether(double experience, double level)
    {
        Assert.AreEqual(level, Curve.GetLevel(experience));
        Assert.AreEqual(experience, Curve.GetExperience(level));
    }

    [TestMethod]
    public void LevelEndsWithTheTable()
    {
        Assert.AreEqual(3, Curve.MaxLevel);
        Assert.AreEqual(3, Curve.GetLevel(5000));
        Assert.AreEqual(1, new LevelCurve(1, [0]).GetLevel(5000));
    }

    // The part of the level that is missing here is too small for the number.
    [TestMethod]
    public void LevelIsNotReachedBeforeItsExperience()
    {
        LevelCurve curve = new(90, [0, 1e15]);

        Assert.AreEqual(90, Math.Floor(curve.GetLevel(Math.BitDecrement(1e15))));
        Assert.AreEqual(91, curve.GetLevel(1e15));
    }

    [TestMethod]
    [DataRow(new double[0], DisplayName = "No level")]
    [DataRow(new double[] { 5, 10 }, DisplayName = "First level costs something")]
    [DataRow(new double[] { 0, 10, 10 }, DisplayName = "Level for nothing")]
    [DataRow(new double[] { 0, double.NaN }, DisplayName = "Not a number")]
    [DataRow(new double[] { 0, double.PositiveInfinity }, DisplayName = "Level out of reach")]
    public void TableThatDoesNotRiseIsRefused(double[] experienceAtLevel) =>
        Assert.ThrowsExactly<ArgumentException>(() => new LevelCurve(1, [.. experienceAtLevel]));

    [TestMethod]
    public void ValuesOutsideTheCurveAreRefused()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Curve.GetLevel(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Curve.GetLevel(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Curve.GetLevel(double.CopySign(double.NaN, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Curve.GetExperience(0.5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Curve.GetExperience(3.5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Curve.GetExperience(double.NaN));
    }
}
