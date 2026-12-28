// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics.Shapes;

namespace Ore.Physics.Tests.Shapes;

[TestClass]
public sealed class AreaShapesTests
{
    private static readonly CylinderShape Body = new(0.4f, 1.8f);

    [TestMethod]
    public void TheClosestPointOfAConeIsInItAndNoneIsNearer()
    {
        Vector3 axis = new(3, 1, -2);
        Vector3 across = Vector3.Normalize(Vector3.Cross(axis, Vector3.UnitY));
        Vector3 up = Vector3.Normalize(Vector3.Cross(axis, across));
        foreach ((float start, float end) in new[] { (0f, 2f), (0.5f, 1.5f), (1.5f, 0.5f), (1f, 1f) })
        {
            CheckClosestPoints(new ConeShape(axis, start, end), random =>
            {
                float along = random.NextSingle();
                (float sine, float cosine) = MathF.SinCos(random.NextSingle() * MathF.Tau);
                float radius = float.Lerp(start, end, along) * MathF.Sqrt(random.NextSingle());
                return (axis * along) + (radius * ((across * cosine) + (up * sine)));
            });
        }
    }

    [TestMethod]
    [DataRow(0.3f)]
    [DataRow(1.5f)]
    [DataRow(MathF.PI)]
    public void TheClosestPointOfASectorIsInItAndNoneIsNearer(float angle)
    {
        const float Facing = 2.5f;
        CheckClosestPoints(new SectorShape(3, 2, Facing, angle), random =>
        {
            (float sine, float cosine) = MathF.SinCos(Facing + (angle * (random.NextSingle() - 0.5f)));
            float radius = 3 * MathF.Sqrt(random.NextSingle());
            return new(radius * sine, (2 * random.NextSingle()) - 1, radius * cosine);
        });
    }

    [TestMethod]
    public void AConeReachesWhoeverStandsInItWithAnyPartOfTheBody()
    {
        ConeShape breath = new(new(0, 0, 6), 0.2f, 2);

        Assert.IsTrue(ShapeReach.Touches(breath, default, Body, new(0, 0, 3)));
        Assert.IsTrue(ShapeReach.Touches(breath, default, Body, new(1.4f, 0, 3)));
        Assert.IsFalse(ShapeReach.Touches(breath, default, Body, new(1.7f, 0, 3)));
        Assert.IsFalse(ShapeReach.Touches(breath, default, Body, new(0, 0, -0.5f)));
    }

    // The other cube is turned by an eighth about two axes, so that it comes nearest with an edge. For the last, only an axis square to an edge of each
    // separates them.
    [TestMethod]
    [DataRow(1.3f, 0f, true)]
    [DataRow(1.4f, 0f, false)]
    [DataRow(0.98f, 0.98f, true)]
    [DataRow(1.05f, 1.05f, false)]
    public void TwoBoxesTouchUnlessAnAxisSeparatesThem(float x, float y, bool touch)
    {
        BoxShape cube = new(Vector3.One, Quaternion.Identity);
        BoxShape turned = new(Vector3.One, Quaternion.CreateFromYawPitchRoll(MathF.PI / 4, MathF.PI / 4, 0));

        Assert.AreEqual(touch, ShapeReach.Touches(cube, default, turned, new(x, y, 0)));
        Assert.AreEqual(touch, ShapeReach.Touches(turned, new(x, y, 0), cube, default));
    }

    [TestMethod]
    public void ASweepReachesWhoeverStandsCloseBesideTheAttackerButNotBehind()
    {
        SectorShape sweep = new(2, 1, 0, MathF.PI / 2);

        // Their middle is outside the angle, as it easily is when somebody stands close.
        Assert.IsTrue(ShapeReach.Touches(sweep, default, Body, new(0.6f, 0, 0.3f)));
        Assert.IsFalse(ShapeReach.Touches(sweep, default, Body, new(0, 0, -0.5f)));
        Assert.IsFalse(ShapeReach.Touches(sweep, default, Body, new(0, 2, 1)));
    }

    [TestMethod]
    public void ALineReachesAlongItsWayAlsoWhenItIsSteep()
    {
        foreach (Vector3 way in new[] { new Vector3(4, 0, 3), new Vector3(0, 5, 0), new Vector3(1, -5, 2) })
        {
            BoxShape line = LineShape.Create(way, 0.5f, 0.5f);

            Assert.AreEqual(0, Vector3.Distance(way / 2, line.GetClosestPoint(way)), 0.001f);
            Assert.AreEqual(way.Length() * 0.2f, Vector3.Distance(way * 0.7f, line.GetClosestPoint(way * 0.7f)), 0.001f);
        }
    }

    private static void CheckClosestPoints<TShape>(TShape shape, Func<Random, Vector3> pickInside)
        where TShape : IConvexShape
    {
        Random random = new(5);
        Vector3[] inside = [.. Enumerable.Range(0, 3000).Select(_ => pickInside(random))];
        BoundingBox bounds = shape.GetBounds(default);
        foreach (Vector3 point in inside)
        {
            Assert.AreEqual(0, Vector3.Distance(point, shape.GetClosestPoint(point)), 0.001f);
            Assert.AreEqual(0, Vector3.Distance(point, Vector3.Clamp(point, bounds.Min, bounds.Max)), 0.001f);
        }
        for (int i = 0; i < 500; i++)
        {
            Vector3 point = new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) * 12 - new Vector3(6);
            Vector3 closest = shape.GetClosestPoint(point);
            float distance = Vector3.Distance(point, closest);
            Assert.AreEqual(0, Vector3.Distance(closest, shape.GetClosestPoint(closest)), 0.001f);
            Assert.IsLessThanOrEqualTo(inside.Min(other => Vector3.Distance(point, other)) + 0.001f, distance);
        }
    }
}
