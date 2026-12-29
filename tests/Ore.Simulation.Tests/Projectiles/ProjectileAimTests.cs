// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Projectiles;

namespace Ore.Simulation.Tests.Projectiles;

[TestClass]
public sealed class ProjectileAimTests
{
    private const float Speed = 20;
    private const float Gravity = 9.81f;

    [TestMethod]
    [DataRow(10f, 0f, 5f, Gravity)]
    [DataRow(-12f, 6f, 3f, Gravity)]
    [DataRow(15f, -8f, 0f, Gravity)]
    [DataRow(0f, 9f, 0f, Gravity)]
    [DataRow(0f, -9f, 0f, Gravity)]
    [DataRow(30f, 4f, -7f, 0f)]
    [DataRow(0.01f, 0f, 0f, Gravity)]
    public void ItArrivesAtThePointWithTheSpeedItWasGiven(float x, float y, float z, float gravity)
    {
        Vector3 from = new(3, 1, -2);
        Vector3 to = from + new Vector3(x, y, z);

        Assert.IsTrue(ProjectileAim.TryFind(from, to, Speed, gravity, out Vector3 velocity, out float seconds));

        Assert.AreEqual(Speed, velocity.Length(), 0.001f);
        Assert.AreEqual(0, Vector3.Distance(to, Fly(from, velocity, gravity, seconds)), 0.001f);
    }

    [TestMethod]
    public void OfTheTwoArcsItTakesTheFlatterOne()
    {
        Assert.IsTrue(ProjectileAim.TryFind(Vector3.Zero, new(20, 0, 0), Speed, Gravity, out Vector3 velocity, out _));

        Assert.IsLessThan(velocity.X, velocity.Y);
    }

    [TestMethod]
    public void APointBeyondTheFarthestArcIsOutOfReach()
    {
        float farthest = Speed * Speed / Gravity;

        Assert.IsTrue(ProjectileAim.TryFind(Vector3.Zero, new(farthest - 0.01f, 0, 0), Speed, Gravity, out _, out _));
        Assert.IsFalse(ProjectileAim.TryFind(Vector3.Zero, new(farthest + 0.01f, 0, 0), Speed, Gravity, out _, out _));
        Assert.IsFalse(ProjectileAim.TryFind(Vector3.One, Vector3.One, Speed, Gravity, out _, out _));
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(0.5f)]
    [DataRow(-0.5f)]
    public void TheFarthestArcComesFartherUpOrDownASlopeThanOthers(float slope)
    {
        Vector3 to = new(1000, 1000 * slope, 0);
        Vector3 best = ProjectileAim.FindFarthest(Vector3.Zero, to, Speed);

        Assert.AreEqual(Speed, best.Length(), 0.001f);
        float reach = GetReach(best);
        Assert.IsGreaterThan(GetReach(Turn(best, 0.05f)), reach);
        Assert.IsGreaterThan(GetReach(Turn(best, -0.05f)), reach);

        // Where the arc meets the slope: speed.Y * t - g * t^2 / 2 = slope * speed.X * t.
        float GetReach(Vector3 velocity) => velocity.X * 2 * (velocity.Y - (slope * velocity.X)) / Gravity;
    }

    [TestMethod]
    [DataRow(0f, 0f)]
    [DataRow(-5f, 1f, DisplayName = "On a platform that carries them back and up")]
    public void AheadOfSomebodyWhoWalksAroundACornerItMeetsThemThere(float x, float y)
    {
        NavigationPlace[] way = [new(new(20, 0, 0)), new(new(20, 0, 2)), new(new(30, 0, 2))];
        Vector3 chest = new(0, 1.2f, 0);
        Vector3 from = new(0, 1.5f, 0);

        Assert.IsTrue(ProjectileAim.TryFindAhead(from, way, 5, new(x, y, 0), chest, Speed, Gravity, out Vector3 velocity, out float seconds));

        Assert.IsGreaterThan(2f, seconds * 5);
        Vector3 walked = new Vector3(20 + (seconds * 5) - 2, 0, 2) + (new Vector3(x, y, 0) * seconds);
        Assert.AreEqual(0, Vector3.Distance(walked + chest, Fly(from, velocity, Gravity, seconds)), 0.02f);
    }

    [TestMethod]
    public void WhoeverStopsAtTheEndOfTheirWayIsMetThere()
    {
        NavigationPlace[] way = [new(new(20, 0, 0)), new(new(20, 0, 1))];

        Assert.IsTrue(ProjectileAim.TryFindAhead(default, way, 5, Vector3.Zero, default, Speed, 0, out Vector3 velocity, out float seconds));

        Assert.AreEqual(0, Vector3.Distance(way[1].Position, velocity * seconds), 0.001f);
    }

    [TestMethod]
    public void SomebodyWhoWalksAwayFasterIsNotCaught()
    {
        NavigationPlace[] way = [new(new(20, 0, 0)), new(new(100_000, 0, 0))];

        Assert.IsFalse(ProjectileAim.TryFindAhead(default, way, Speed + 1, Vector3.Zero, default, Speed, 0, out _, out _));
    }

    private static Vector3 Fly(Vector3 from, Vector3 velocity, float gravity, float seconds) =>
        from + (velocity * seconds) - new Vector3(0, gravity * seconds * seconds / 2, 0);

    private static Vector3 Turn(Vector3 velocity, float radians) =>
        Vector3.Transform(velocity, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, radians));
}
