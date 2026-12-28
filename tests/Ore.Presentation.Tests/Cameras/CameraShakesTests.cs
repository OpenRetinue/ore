// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Presentation.Cameras;
using Ore.Simulation.Things;

namespace Ore.Presentation.Tests.Cameras;

[TestClass]
public sealed class CameraShakesTests
{
    private static readonly CameraShaken Near = new(default, Vector3.Zero, Strength: 2, Seconds: 1, Reach: 10);

    [TestMethod]
    public void AShakeFadesWithTheDistanceAndWithTime()
    {
        float close = Measure(Near, at: 0), farther = Measure(Near, at: 5);

        Assert.IsGreaterThan(0.5f, close);
        Assert.AreEqual(close / 2, farther, 0.01f);
        Assert.AreEqual(0, Measure(Near, at: 10));
        Assert.AreEqual(close, Measure(Near with { Point = null, Reach = null }, at: 50), 0.01f);
        Assert.IsLessThan(close / 2, Measure(Near, at: 0, after: 0.7f));
        Assert.AreEqual(0, Measure(Near, at: 0, after: 1));
    }

    [TestMethod]
    public void SeveralShakesAddUp()
    {
        CameraShaken none = Near with { Strength = 0 };

        Vector3 still = -Vector3.UnitZ, both = Look(Near, Near), first = Look(Near, none), second = Look(none, Near);

        Assert.IsGreaterThan(0.005f, Vector3.Distance(still, first));
        Assert.IsGreaterThan(0.005f, Vector3.Distance(still, second));
        Assert.AreEqual(0, Vector3.Distance(both + still, first + second), 0.002f);
    }

    // From 10 to 20 m it fades, and it moves along one axis of the world only, however the camera is turned.
    [TestMethod]
    public void ARumbleMovesTheCameraSwellsAndDiesAway()
    {
        CameraShaken rumble = new(default, Vector3.Zero, Strength: 0, Seconds: 2, Reach: 20) { Move = new(0, 0.2f, 0), Axes = ShakeAxes.World, InnerReach = 10, Swells = 1 };

        float[] near = MeasureParts(10, rumble, at: 5), farther = MeasureParts(10, rumble, at: 15), thumps = MeasureParts(30, rumble with { Seconds = 3, Swells = 3 }, at: 5);

        Assert.IsInRange(0.1f, 0.2f, near.Max());
        Assert.IsLessThan(0.02f, Math.Max(near[0], near[9]));
        Assert.IsGreaterThan(Math.Max(near[1], near[8]), Math.Max(near[4], near[5]));
        Assert.AreEqual(near.Max() / 2, farther.Max(), 0.001f);
        Assert.AreEqual(0, MeasureParts(10, rumble, at: 20).Max());
        Assert.IsLessThan(0.02f, new[] { thumps[9], thumps[10], thumps[19], thumps[20] }.Max());
        Assert.IsGreaterThan(thumps[10..20].Max(), thumps[..10].Max());
        Assert.IsGreaterThan(thumps[20..].Max(), thumps[10..20].Max());
        Assert.AreEqual(near.Max(), MeasureParts(10, rumble with { MeasuredFrom = ShakeDistance.Focus }, at: 50, focus: 5).Max(), 0.001f);
    }

    [TestMethod]
    public void AllShakesTogetherHaveALimitAndAStrength()
    {
        CameraShaken strong = new(default, null, Strength: 40, Seconds: 1) { Move = new(3, 3, 3) };
        using CameraShakes shakes = new() { MostDegrees = 4, MostMetres = 0.3f }, half = new() { MostDegrees = 4, MostMetres = 0.3f, Strength = 0.5f };
        shakes.Add(strong);
        half.Add(strong);

        (Vector3 position, Quaternion orientation) = shakes.Shake(default, Quaternion.Identity, 0.05f);
        (Vector3 halfway, Quaternion halfTurned) = half.Shake(default, Quaternion.Identity, 0.05f);

        Assert.AreEqual(0.3f, position.Length(), 0.001f);
        Assert.AreEqual(0.15f, halfway.Length(), 0.001f);
        float degrees = float.RadiansToDegrees(2 * MathF.Acos(orientation.W));
        Assert.IsInRange(3.9f, 7, degrees);
        Assert.AreEqual(degrees / 2, float.RadiansToDegrees(2 * MathF.Acos(halfTurned.W)), 0.05f);
    }

    // The most metres by which it is moved in each of some equal parts of its time.
    private static float[] MeasureParts(int parts, CameraShaken shake, float at, float? focus = null)
    {
        const int Pictures = 40;
        using CameraShakes shakes = new();
        shakes.Add(shake);
        Vector3 place = new(at, 0, 0);
        Quaternion turned = Quaternion.CreateFromYawPitchRoll(1, -0.7f, 0);
        float[] most = new float[parts];
        for (int picture = 0; picture < parts * Pictures; picture++)
        {
            (Vector3 position, Quaternion orientation) = shakes.Shake(place, turned, shake.Seconds / (parts * Pictures), focus is { } x ? new(x, 0, 0) : null);
            Assert.AreEqual(turned, orientation);
            Assert.AreEqual((place.X, place.Z), (position.X, position.Z));
            most[picture / Pictures] = Math.Max(most[picture / Pictures], Math.Abs(position.Y));
        }
        Assert.AreEqual((place, turned), shakes.Shake(place, turned, 0.1f));
        return most;
    }

    private static Vector3 Look(params CameraShaken[] all)
    {
        using CameraShakes shakes = new();
        foreach (CameraShaken shake in all)
        {
            shakes.Add(shake);
        }
        return Vector3.Transform(-Vector3.UnitZ, shakes.Shake(default, Quaternion.Identity, 0.05f).Orientation);
    }

    // The most degrees by which it turns within a fifth of a second.
    private static float Measure(CameraShaken shake, float at, float after = 0)
    {
        using CameraShakes shakes = new();
        shakes.Add(shake);
        Vector3 position = new(at, 0, 0);
        shakes.Shake(position, Quaternion.Identity, after);
        float most = 0;
        for (int picture = 0; picture < 20; picture++)
        {
            Vector3 look = Vector3.Transform(-Vector3.UnitZ, shakes.Shake(position, Quaternion.Identity, 0.01f).Orientation);
            most = Math.Max(most, float.RadiansToDegrees(MathF.Atan2(new Vector2(look.X, look.Y).Length(), -look.Z)));
        }
        return most;
    }
}
