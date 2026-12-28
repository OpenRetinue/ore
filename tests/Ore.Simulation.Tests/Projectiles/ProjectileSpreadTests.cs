// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Projectiles;

namespace Ore.Simulation.Tests.Projectiles;

[TestClass]
public sealed class ProjectileSpreadTests
{
    [TestMethod]
    public void AShotScattersEvenlyWithinTheAngleAndKeepsItsSpeed()
    {
        RandomNumbers random = new(7);
        Vector3 aimed = new(3, 4, 12);
        const float Widest = 0.2f;
        const int Count = 20_000;
        int inner = 0;
        Vector3 sum = Vector3.Zero;
        for (int i = 0; i < Count; i++)
        {
            Vector3 shot = ProjectileSpread.Scatter(aimed, Widest, random);
            float angle = MathF.Acos(Math.Min(1, Vector3.Dot(shot, aimed) / aimed.LengthSquared()));
            Assert.AreEqual(13, shot.Length(), 0.001f);
            Assert.IsLessThanOrEqualTo(Widest + 0.001f, angle);
            inner += angle < Widest / 2 ? 1 : 0;
            sum += shot;
        }

        // Half of the angle is a quarter of the area.
        Assert.AreEqual(0.25f, (float)inner / Count, 0.015f);
        Assert.AreEqual(0, Vector3.Distance(Vector3.Normalize(aimed), Vector3.Normalize(sum)), 0.005f);
    }

    [TestMethod]
    public void AFanIsEvenAboutTheMiddle()
    {
        Vector3 middle = new(0, 5, 10);

        float[] angles = [.. Enumerable.Range(0, 5).Select(i => GetFacing(ProjectileSpread.Fan(middle, i, 5, 1)))];

        CollectionAssert.AreEqual(new[] { -0.5f, -0.25f, 0, 0.25f, 0.5f }, angles, Comparer<float>.Create(Compare));
        Assert.AreEqual(middle, ProjectileSpread.Fan(middle, 0, 1, 1));
    }

    [TestMethod]
    public void AFullTurnGoesAllAroundWithoutTwoInOneDirection()
    {
        Vector3[] shots = [.. Enumerable.Range(0, 4).Select(i => ProjectileSpread.Fan(Vector3.UnitZ, i, 4, MathF.Tau))];

        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(0, Vector3.Dot(shots[i], shots[(i + 1) % 4]), 0.001f);
        }
    }

    private static float GetFacing(Vector3 velocity) => MathF.Atan2(velocity.X, velocity.Z);

    private static int Compare(float one, float other) => Math.Abs(one - other) < 0.001f ? 0 : one.CompareTo(other);
}
