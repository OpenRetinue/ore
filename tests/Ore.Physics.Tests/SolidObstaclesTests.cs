// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using CsCheck;
using Ore.Physics.Shapes;

namespace Ore.Physics.Tests;

[TestClass]
public sealed class SolidObstaclesTests
{
    private const ulong Door = 7;
    private const ulong Crate = 8;

    private static readonly BoxShape Panel = new(new(0.2f, 2, 2), Quaternion.Identity);
    private static readonly Vector3 Left = new(-3, 0, 0);
    private static readonly Vector3 Right = new(3, 0, 0);

    [TestMethod]
    public void DoorBlocksTheViewOnlyWhileItIsClosed()
    {
        SolidObstacles level = new(new WallAt(100));
        level.Set(Door, Panel, Vector3.Zero);
        Assert.IsFalse(level.IsClear(Left, Right));

        level.SetClosed(Door, false);
        Assert.IsTrue(level.IsClear(Left, Right));

        level.SetClosed(Door, true);
        Assert.IsFalse(level.IsClear(Left, Right));

        Assert.ThrowsExactly<ArgumentException>(() => level.Set(Door, Panel, new(float.NaN, 0, 0), isClosed: false));
        Assert.IsFalse(level.IsClear(Left, Right), "what is refused changes nothing");

        Assert.IsTrue(level.Remove(Door));
        Assert.IsTrue(level.IsClear(Left, Right));
        Assert.IsFalse(level.Remove(Door));
    }

    [TestMethod]
    public void ObstacleThatMovesBlocksWhereItIsNow()
    {
        SolidObstacles level = new(new WallAt(100));
        level.Set(Crate, Panel, new(0, 0, 5));
        Assert.IsTrue(level.IsClear(Left, Right));

        level.Set(Crate, Panel, Vector3.Zero);
        Assert.IsFalse(level.IsClear(Left, Right));

        level.Set(Crate, Panel with { }, new(0, 0, 5));
        Assert.IsTrue(level.IsClear(Left, Right));
    }

    [TestMethod]
    public void TurnedBoxBlocksByItsShapeAndNotByItsBounds()
    {
        SolidObstacles level = new(new WallAt(100));
        level.Set(Crate, new(new(4, 2, 0.1f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4)), Vector3.Zero);

        Assert.IsTrue(level.IsClear(new(0.5f, 0, 1.4f), new(1.4f, 0, 1.4f)), "a corner of the bounds");
        Assert.IsFalse(level.IsClear(new(-1, 0, -1), new(1, 0, 1)));
    }

    [TestMethod]
    public void WhoeverLooksAtAnObstacleSeesItButNothingBehindAnother()
    {
        SolidObstacles level = new(new WallAt(100));
        level.Set(Crate, Panel, Vector3.Zero);

        Assert.IsFalse(level.IsClear(Left, Vector3.Zero));
        Assert.IsTrue(level.IsClear(Left, Vector3.Zero, Crate));

        level.Set(Door, Panel, new(-1, 0, 0));
        Assert.IsFalse(level.IsClear(Left, Vector3.Zero, Crate));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhoeverStandsInAnObstacleSeesOutOnlyIfItSaysSo(bool hitsFromInside)
    {
        SolidObstacles level = new(new WallAt(100));
        level.Set(Crate, Panel, Vector3.Zero, hitsFromInside: hitsFromInside);
        level.SetClosed(Crate, false);
        level.SetClosed(Crate, true);

        Assert.AreEqual(!hitsFromInside, level.IsClear(new(0.05f, 0.5f, 0), Right));
        Assert.IsFalse(level.IsClear(Left, Right));
    }

    [TestMethod]
    [DataRow(SolidFor.Everything, false)]
    [DataRow(SolidFor.Sight, true)]
    [DataRow(SolidFor.Shots, true)]
    public void PointerPassesWhatStopsOnlySightOrOnlyShots(SolidFor stops, bool passes)
    {
        SolidObstacles level = new(new WallAt(100));
        level.Set(Crate, Panel, Vector3.Zero, stops: stops);
        Assert.AreEqual(passes, level.IsClear(Left, Right, SolidFor.Walls));
    }

    [TestMethod]
    public void WallOfTheLevelStillBlocks()
    {
        SolidObstacles level = new(new WallAt(1));

        Assert.IsFalse(level.IsClear(Left, Right));
        Assert.IsTrue(level.IsClear(Left, Vector3.Zero));
    }

    [TestMethod]
    [DataRow(5f, Door, 2.9f, DisplayName = "The door comes first")]
    [DataRow(-1f, 0ul, 2f, DisplayName = "The wall comes first")]
    public void ShotHitsWhateverComesFirst(float wall, ulong piece, float distance)
    {
        SolidObstacles level = new(new WallAt(wall));
        level.Set(Crate, Panel, new(2, 0, 0));
        level.Set(Door, Panel, Vector3.Zero);

        Assert.IsTrue(level.SweepSphere(Left, new(10, 0, 0), 0, out SolidHit hit));

        Assert.AreEqual(piece, hit.Piece);
        Assert.AreEqual(distance, hit.Fraction * 10, 0.01f);
        Assert.AreEqual(-1, hit.Normal.X, 0.01f);
    }

    [TestMethod]
    public void AShotIsToldWhichWayTheSideFacesThatItHits()
    {
        Quaternion turn = Quaternion.CreateFromYawPitchRoll(0.7f, 0.4f, 0.2f);
        Vector3 up = Vector3.Transform(Vector3.UnitY, turn);
        SolidObstacles level = new(new WallAt(100));
        level.Set(Crate, new(new(8, 1, 8), turn), Vector3.Zero);
        Gen<float> across = Gen.Float[-1.5f, 1.5f];
        Gen.Select(across, across, across, across, across).Sample(
            (x, rise, z, wayX, wayZ) =>
            {
                Vector3 start = Vector3.Transform(new(x, 1 + (rise / 4), z), turn);
                Vector3 way = Vector3.Transform(new(wayX, -1.5f, wayZ), turn);

                Assert.IsTrue(level.SweepSphere(start, way, 0, out SolidHit hit));

                Assert.AreEqual(0, Vector3.Distance(up, hit.Normal), 0.02f, $"from {start} by {way}");

                // The step before has ended right at it.
                Assert.IsTrue(level.SweepSphere(start + (way * hit.Fraction), way, 0, out hit));
                Assert.AreEqual(0, Vector3.Distance(up, hit.Normal), 0.02f, $"from {start} by {way}, at the side");
            },
            iter: 3000,
            threads: 1);
    }

    [TestMethod]
    public void WideShotIsCaughtByADoorThatAThinOnePasses()
    {
        SolidObstacles level = new(new WallAt(100));
        level.Set(Door, Panel, new(0, 0, 1.3f));

        Assert.IsFalse(level.SweepSphere(Left, new(6, 0, 0), 0.1f, out _));
        Assert.IsTrue(level.SweepSphere(Left, new(6, 0, 0), 0.5f, out SolidHit hit));
        Assert.AreEqual(Door, hit.Piece);
    }

    [TestMethod]
    [DoNotParallelize]
    public void ShotsAndLooksAllocateNothing()
    {
        SolidObstacles level = new(new WallAt(100));
        for (ulong i = 0; i < 50; i++)
        {
            level.Set(i, Panel, new(i, 0, i % 7));
        }

        Assert.AreEqual(0, Allocations.WhenWarm(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                Ask(level);
            }
        }));

        static void Ask(SolidObstacles level)
        {
            level.IsClear(Left, Right);
            level.SweepSphere(Left, new(60, 0, 3), 0.3f, out _);
        }
    }

    // Solid from a distance along X on.
    private sealed class WallAt(float x) : ISolidGround
    {
        private readonly float _x = x;

        public bool TryFindGround(Vector3 point, float reach, out GroundHit ground)
        {
            ground = default;
            return false;
        }

        public bool IsClear(Vector3 start, Vector3 target) => start.X < _x && target.X < _x;

        public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit)
        {
            float fraction = (_x - radius - start.X) / displacement.X;
            hit = new SolidHit(0, fraction, -Vector3.UnitX);
            return fraction is >= 0 and <= 1;
        }
    }
}
