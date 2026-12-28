// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using CsCheck;
using Ore.Physics.Shapes;

namespace Ore.Physics.Tests.Shapes;

[TestClass]
public sealed class ShapeSweepTests
{
    private const float Fine = 1e-3f;

    // Where a shape stands far from the origin, positions are only known to a quarter of a millimetre.
    private static readonly Vector3[] Positions = [Vector3.Zero, new(4000, 20, -3000)];

    private static readonly Quaternion QuarterOfAPi = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4);

    [TestMethod]
    public void SweepMatchesManySmallStepsAlongTheWay()
    {
        int touching = 0;
        int missing = 0;
        Gen.Select(Shapes, Gen.Int[0, 1], Radius, Way)
            .Sample(
                (numbers, where, radius, way) =>
                {
                    (IConvexShape shape, Func<Vector3, float> distance) = Build(numbers);
                    Vector3 position = Positions[where];
                    (Vector3 start, Vector3 displacement) = way;

                    bool hits = ShapeSweep.SweepSphere(shape, position, position + start, displacement, radius, out SweepHit hit);

                    for (int step = 0; step <= 500; step++)
                    {
                        float fraction = step / 500f;
                        float gap = distance(start + (displacement * fraction)) - radius;
                        bool within = hits && fraction >= hit.EnterFraction && fraction <= hit.ExitFraction;
                        Assert.IsTrue(within ? gap < Fine : gap > -Fine, $"{shape} at {fraction}, gap {gap}, {hit}");
                    }
                    if (!hits)
                    {
                        Interlocked.Increment(ref missing);
                        return;
                    }
                    Interlocked.Increment(ref touching);
                    float enterGap = distance(start + (displacement * hit.EnterFraction)) - radius;
                    float exitGap = distance(start + (displacement * hit.ExitFraction)) - radius;
                    Assert.IsTrue(hit.EnterFraction == 0 || Math.Abs(enterGap) < Fine, $"{shape}, gap {enterGap}");
                    Assert.IsTrue(hit.ExitFraction == 1 || Math.Abs(exitGap) < Fine, $"{shape}, gap {exitGap}");
                },
                iter: 8000);

        Assert.IsGreaterThan(1000, touching);
        Assert.IsGreaterThan(1000, missing);
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(0.02f)]
    public void ThinTurnedGateIsCrossedWithinOneStep(float thickness)
    {
        BoxShape gate = new(new(4, 3, thickness), QuarterOfAPi);
        Vector3 across = Vector3.Transform(Vector3.UnitZ, QuarterOfAPi);
        foreach (Vector3 position in Positions)
        {
            Assert.IsTrue(ShapeSweep.SweepSphere(gate, position, position - across, across * 2, 0, out SweepHit hit));
            Assert.AreEqual(0.5f - (thickness / 4), hit.EnterFraction, Fine);
            Assert.AreEqual(0.5f + (thickness / 4), hit.ExitFraction, Fine);

            Vector3 past = Vector3.Transform(new(2.01f, 0, 0), QuarterOfAPi);
            Assert.IsFalse(ShapeSweep.SweepSphere(gate, position, position + past - across, across * 2, 0, out _));
        }
    }

    [TestMethod]
    public void WayAlongAFaceTouchesTheBox()
    {
        BoxShape box = new(new(2, 2, 2), QuarterOfAPi);
        Vector3 along = Vector3.Transform(Vector3.UnitX, QuarterOfAPi);
        Vector3 onFace = Vector3.Transform(Vector3.UnitZ, QuarterOfAPi);

        Assert.IsTrue(ShapeSweep.SweepSphere(box, Vector3.Zero, onFace - (along * 2), along * 4, 0, out SweepHit hit));
        Assert.AreEqual(0.25f, hit.EnterFraction, Fine);
        Assert.AreEqual(0.75f, hit.ExitFraction, Fine);
        Assert.IsFalse(
            ShapeSweep.SweepSphere(box, Vector3.Zero, (onFace * 1.001f) - (along * 2), along * 4, 0, out _));
    }

    [TestMethod]
    public void PointOnTheEdgeIsInside()
    {
        BoxShape box = new(new(2, 2, 2), QuarterOfAPi);
        Vector3 edge = Vector3.Transform(new(1, -1, 1), QuarterOfAPi);
        foreach (Vector3 position in Positions)
        {
            Assert.IsTrue(ShapeSweep.SweepSphere(box, position, position + edge, Vector3.Zero, 0, out SweepHit still));
            Assert.AreEqual(new SweepHit(0, 1), still);

            Assert.IsTrue(ShapeSweep.SweepSphere(box, position, position + edge, edge, 0, out SweepHit leaving));
            Assert.AreEqual(0, leaving.EnterFraction);
            Assert.AreEqual(0, leaving.ExitFraction, Fine);

            Assert.IsTrue(
                ShapeSweep.SweepSphere(box, position, position + (edge * 2), -edge, 0, out SweepHit arriving));
            Assert.AreEqual(1, arriving.EnterFraction, Fine);
            Assert.AreEqual(1, arriving.ExitFraction);
        }
    }

    [TestMethod]
    public void BoundsHoldTheWholeShape()
    {
        Vector3 position = new(10, 0, 0);
        float diagonal = MathF.Sqrt(2);

        BoundingBox box = new BoxShape(new(2, 4, 2), QuarterOfAPi).GetBounds(position);
        Assert.IsLessThan(Fine, Vector3.Distance(new(10 - diagonal, -2, -diagonal), box.Min));
        Assert.IsLessThan(Fine, Vector3.Distance(new(10 + diagonal, 2, diagonal), box.Max));
        Assert.AreEqual(new(new(9, -2, -1), new(11, 2, 1)), new CapsuleShape(1, 4).GetBounds(position));
        Assert.AreEqual(new(new(9, -1, -1), new(11, 1, 1)), new CapsuleShape(1, 1).GetBounds(position));
        Assert.AreEqual(new(new(9, -2, -1), new(11, 2, 1)), new CylinderShape(1, 4).GetBounds(position));
        Assert.AreEqual(new(new(9, -1, -1), new(11, 1, 1)), new SphereShape(1).GetBounds(position));
    }

    [TestMethod]
    [DataRow(-1f)]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    public void LengthThatNoShapeCanHaveIsRefused(float length)
    {
        Assert.Throws<ArgumentException>(() => new SphereShape(length));
        Assert.Throws<ArgumentException>(() => new CapsuleShape(length, 1));
        Assert.Throws<ArgumentException>(() => new CapsuleShape(1, length));
        Assert.Throws<ArgumentException>(() => new CylinderShape(length, 1));
        Assert.Throws<ArgumentException>(() => new CylinderShape(1, length));
        Assert.Throws<ArgumentException>(() => new BoxShape(new(length, 1, 1), Quaternion.Identity));
        Assert.Throws<ArgumentException>(() => new BoxShape(new(1, length, 1), Quaternion.Identity));
        Assert.Throws<ArgumentException>(() => new BoxShape(new(1, 1, length), Quaternion.Identity));
    }

    [TestMethod]
    [DataRow(0f, 0f, false)]
    [DataRow(0f, 2f, false)]
    [DataRow(0f, float.NaN, false)]
    [DataRow(0.7071f, 0.7071f, true)]
    public void OrientationOfABoxHasToBeNormalized(float y, float w, bool accepted)
    {
        Quaternion orientation = new(0, y, 0, w);
        if (accepted)
        {
            Assert.AreEqual(orientation, new BoxShape(Vector3.One, orientation).Orientation);
        }
        else
        {
            Assert.Throws<ArgumentException>(() => new BoxShape(Vector3.One, orientation));
        }
    }

    [TestMethod]
    public void ShapeReadFromJsonIsCheckedToo()
    {
        JsonSerializerOptions options = new() { IncludeFields = true };
        BoxShape box = new(new(1, 2, 3), QuarterOfAPi);

        Assert.AreEqual(box, Copy(box));
        Assert.AreEqual(new SphereShape(2), Copy(new SphereShape(2)));
        Assert.AreEqual(new CapsuleShape(1, 3), Copy(new CapsuleShape(1, 3)));
        Assert.AreEqual(new CylinderShape(1, 3), Copy(new CylinderShape(1, 3)));
        Assert.Throws<ArgumentException>(
            () => JsonSerializer.Deserialize<BoxShape>("""{"Size":{"X":1,"Y":2,"Z":3}}""", options));

        T Copy<T>(T shape) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(shape, options), options)!;
    }

    [TestMethod]
    public void DefaultShapeIsAPoint()
    {
        foreach (IConvexShape shape in new IConvexShape[]
            { default(SphereShape), default(CapsuleShape), default(CylinderShape), default(BoxShape) })
        {
            Assert.IsTrue(ShapeSweep.SweepSphere(shape, Vector3.One, Vector3.One, Vector3.Zero, 0, out _));
            Assert.IsFalse(ShapeSweep.SweepSphere(shape, Vector3.One, Vector3.Zero, Vector3.Zero, 0, out _));
        }
    }

    // The numbers of a shape: its kind, a length, another, a depth, and the turns of a box.
    private static readonly Gen<(int Kind, float Radius, float Height, float Depth, Vector3 Turns)> Shapes = Gen.Select(
        Gen.Int[0, 4], Gen.Float[0.1f, 3.1f], Gen.Float[0.1f, 6.1f], Gen.Float[0.1f, 1.1f], Vector(MathF.PI));

    // Two thirds of the spheres have a radius.
    private static readonly Gen<float> Radius = Gen.Select(Gen.Int[0, 2], Gen.Float[0, 1], static (part, radius) => part == 0 ? 0 : radius);

    // Where it starts and how far it goes, mostly from there across the middle, and sometimes only a little.
    private static readonly Gen<(Vector3 Start, Vector3 Displacement)> Way = Vector(4).SelectMany(start => Gen.Select(
        Gen.Int[0, 6], Vector(0.1f), Vector(2), Gen.Float[0, 1],
        (kind, small, wide, toward) => (start, kind == 0 ? small : (start * -2 * toward) + wide)));

    private static Gen<Vector3> Vector(float largest) =>
        Gen.Select(Gen.Float[-largest, largest], Gen.Float[-largest, largest], Gen.Float[-largest, largest], static (x, y, z) => new Vector3(x, y, z));

    // A shape, and the distance of a point from it, which is negative inside.
    private static (IConvexShape Shape, Func<Vector3, float> Distance) Build((int Kind, float Radius, float Height, float Depth, Vector3 Turns) numbers)
    {
        (int kind, float radius, float height, float depth, Vector3 turns) = numbers;
        switch (kind)
        {
            case 0:
                return (new SphereShape(radius), point => point.Length() - radius);
            case 1:
                float half = Math.Max(0, (height / 2) - radius);
                return (new CapsuleShape(radius, height), point =>
                    MathF.Sqrt((point.X * point.X) + (point.Z * point.Z)
                        + MathF.Pow(Math.Max(0, Math.Abs(point.Y) - half), 2)) - radius);
            case 2:
                return (new CylinderShape(radius, height), point =>
                    Outside(new(new Vector2(point.X, point.Z).Length(), point.Y, 0), new(radius, height / 2, 1)));
            default:
                Vector3 size = new(radius, height, kind == 3 ? 0.02f : depth);
                var orientation = Quaternion.CreateFromYawPitchRoll(turns.X, turns.Y, turns.Z);
                Matrix4x4.Invert(Matrix4x4.CreateFromQuaternion(orientation), out Matrix4x4 toBox);
                return (new BoxShape(size, orientation), point => Outside(Vector3.Transform(point, toBox), size / 2));
        }
    }

    private static float Outside(Vector3 point, Vector3 halfSize)
    {
        Vector3 gap = Vector3.Abs(point) - halfSize;
        return Vector3.Max(gap, Vector3.Zero).Length() + Math.Min(0, Math.Max(gap.X, Math.Max(gap.Y, gap.Z)));
    }
}
