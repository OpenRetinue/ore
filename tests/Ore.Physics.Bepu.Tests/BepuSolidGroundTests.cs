// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics.Bepu.Tests;

[TestClass]
public sealed class BepuSolidGroundTests : IDisposable
{
    private const ulong Floor = 1;
    private const ulong Deck = 2;

    private readonly BepuSolidGround _ground = new();
    private readonly List<GroundTriangle> _triangles = [];

    public void Dispose() => _ground.Dispose();

    [TestMethod]
    public void GroundNearestToTheHeightIsFound()
    {
        AddSquare(Floor, default);
        AddSquare(Deck, new(0, 3, 0));

        Assert.IsTrue(_ground.TryFindGround(new(1, 1.4f, 1), 5, out GroundHit below));
        Assert.IsTrue(_ground.TryFindGround(new(1, 1.6f, 1), 5, out GroundHit above));

        Assert.AreEqual(new(Floor, 0, Vector3.UnitY), Round(below));
        Assert.AreEqual(new(Deck, 3, Vector3.UnitY), Round(above));
        Assert.IsFalse(_ground.TryFindGround(new(1, 1.5f, 1), 1, out _), "out of reach");
        Assert.IsFalse(_ground.TryFindGround(new(9, 0, 1), 5, out _), "beside the ground");
    }

    // Level tools export triangles whose corners lie in a line.
    [TestMethod]
    public void SphereStopsAtATriangleWithoutWidth()
    {
        Random random = new(1);
        for (int index = 0; index < 2000; index++)
        {
            float turn = random.NextSingle() * MathF.Tau;
            Vector3 way = new(MathF.Cos(turn), 0, MathF.Sin(turn));
            Vector3 start = new(Next(20), Next(3), Next(20));
            Vector3[] corners = [start, start + (way * 8), start + (way * 8 * random.NextSingle())];
            random.Shuffle(corners);
            Vector3 below = start + (way * (1 + (6 * random.NextSingle())));
            _ground.Add(Floor, corners, [0, 1, 2], default, Quaternion.Identity);

            Assert.IsTrue(_ground.SweepSphere(below + new Vector3(0, 4, 0), new(0, -6, 0), 0.5f, out SolidHit hit), $"{index}");
            Assert.AreEqual(3.5f / 6, hit.Fraction, 0.002f, $"{index}");
            _ground.Remove(Floor);
        }

        float Next(float most) => ((2 * random.NextSingle()) - 1) * most;
    }

    [TestMethod]
    public void APieceMadeOnAnotherThreadIsTheSameGroundAsOneThatWasAddedAtOnce()
    {
        (Vector3[] vertices, int[] triangles) = MakeHills(60);
        using BepuSolidGround atOnce = new();
        atOnce.Add(Floor, vertices, triangles, default, Quaternion.Identity);
        AddSquare(Deck, new(0, 50, 0));
        Task<BepuGroundPiece> making = Task.Run(() => new BepuGroundPiece(vertices, triangles));
        while (!making.IsCompleted)
        {
            Assert.IsTrue(_ground.TryFindGround(new(1, 50, 1), 5, out _));
        }
        _ground.Add(Floor, making.Result, default, Quaternion.Identity);

        Random random = new(1);
        for (int index = 0; index < 500; index++)
        {
            Vector3 point = new(random.NextSingle() * 60, 0, random.NextSingle() * 60);
            Assert.AreEqual(atOnce.TryFindGround(point, 5, out GroundHit expected), _ground.TryFindGround(point, 5, out GroundHit found));
            Assert.AreEqual(expected, found);
        }
    }

    [TestMethod]
    public void APieceBelongsToTheGroundFromWhenItIsAddedAndIsGoneWhenItIsRemoved()
    {
        (Vector3[] vertices, int[] triangles) = MakeHills(4);
        BepuGroundPiece piece = new BepuGroundPiece(vertices, triangles);
        _ground.Add(Floor, piece, default, Quaternion.Identity);
        Assert.ThrowsExactly<InvalidOperationException>(piece.Dispose);
        Assert.ThrowsExactly<ArgumentException>(() => _ground.Add(Deck, piece, default, Quaternion.Identity));

        Assert.IsTrue(_ground.Remove(Floor, out BepuGroundPiece? back));
        Assert.AreSame(piece, back);
        Assert.IsFalse(_ground.TryFindGround(new(1, 0, 1), 5, out _));
        _ground.Add(Floor, back, default, Quaternion.Identity);
        Assert.IsTrue(_ground.TryFindGround(new(1, 0, 1), 5, out _));

        _ground.Remove(Floor);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ground.Add(Floor, piece, default, Quaternion.Identity));

        BepuGroundPiece cancelled = new BepuGroundPiece(vertices, triangles);
        cancelled.Dispose();
        cancelled.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ground.Add(Floor, cancelled, default, Quaternion.Identity));
    }

    private static (Vector3[] Vertices, int[] Triangles) MakeHills(int side)
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        for (int z = 0; z <= side; z++)
        {
            for (int x = 0; x <= side; x++)
            {
                vertices.Add(new(x, MathF.Sin(x * 0.3f) + MathF.Cos(z * 0.2f), z));
                int at = vertices.Count - 1;
                if (x < side && z < side)
                {
                    triangles.AddRange([at, at + side + 1, at + side + 2, at, at + side + 2, at + 1]);
                }
            }
        }
        return ([.. vertices], [.. triangles]);
    }

    [TestMethod]
    public void ALineIsClearIfASweepAlongItMeetsNothingAlsoFromInsideSomethingSolid()
    {
        Random random = new(1);
        (Vector3[] vertices, int[] triangles) = MakeHills(40);
        _ground.Add(Floor, vertices, triangles, default, Quaternion.Identity);
        Vector3[] corners = [.. Enumerable.Range(0, 8).Select(index => new Vector3((index & 1) * 4, (index >> 1 & 1) * 5, index >> 2))];
        int[] sides = [0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5];
        for (ulong wall = 10; wall < 60; wall++)
        {
            _ground.Add(wall, corners, sides, Next() - new Vector3(0, 3, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, random.NextSingle() * MathF.Tau));
        }
        int clear = 0;
        for (int index = 0; index < 20_000; index++)
        {
            (Vector3 start, Vector3 target) = (Next(), Next());
            bool isClear = _ground.IsClear(start, target);
            Assert.AreEqual(!_ground.SweepSphere(start, target - start, 0, out _), isClear, $"{start} {target}");
            clear += isClear ? 1 : 0;
        }
        Assert.IsInRange(1000, 19_000, clear);

        Vector3 Next() => new(random.NextSingle() * 40, random.NextSingle() * 5, random.NextSingle() * 40);
    }

    [TestMethod]
    public void UndersideIsNotGround()
    {
        AddSquare(Floor, default);
        AddSquare(Deck, new(0, 3, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI));

        Assert.IsTrue(_ground.TryFindGround(new(1, 2.9f, 1), 5, out GroundHit hit));

        Assert.AreEqual(Floor, hit.Piece);
    }

    [TestMethod]
    public void GroundOnASlopeIsFoundExactly()
    {
        const float Gap = 0.1f;
        var slope = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4);
        AddSquare(Floor, default, slope);
        AddSquare(Deck, new(0, Gap, 0), slope);

        Assert.IsTrue(_ground.TryFindGround(new(1.5f, 1.5f + (Gap * 0.6f), 0), 1, out GroundHit hit));

        Assert.AreEqual(Deck, hit.Piece);
        Assert.AreEqual(1.5f + Gap, hit.Height, 0.001f);
        Assert.AreEqual(0, Vector3.Distance(Vector3.Normalize(new(-1, 1, 0)), hit.Normal), 0.001f);
    }

    [TestMethod]
    public void NothingSlipsThroughBetweenTriangles()
    {
        const int Size = 40;
        Random random = new(1);
        List<Vector3> vertices = [];
        List<int> triangles = [];
        for (int i = 0; i < Size * Size; i++)
        {
            vertices.Add(new(1000 + (i / Size * 0.7f), random.NextSingle() * 0.5f, 1000 + (i % Size * 0.7f)));
            if (i / Size < Size - 1 && i % Size < Size - 1)
            {
                triangles.AddRange([i, i + 1, i + Size + 1, i, i + Size + 1, i + Size]);
            }
        }
        _ground.Add(Floor, vertices.ToArray(), triangles.ToArray(), default, Quaternion.Identity);

        for (int i = Size; i < Size * (Size - 1); i++)
        {
            if (i % Size % (Size - 1) == 0)
            {
                continue;
            }
            Vector3 corner = vertices[i];
            var onEdge = Vector3.Lerp(corner, vertices[i + Size], random.NextSingle());
            Vector3 slanted = new(random.NextSingle() - 0.5f, 1, random.NextSingle() - 0.5f);

            Assert.IsTrue(_ground.TryFindGround(onEdge, 1, out GroundHit hit));
            Assert.AreEqual(onEdge.Y, hit.Height, 0.01f);
            Assert.IsFalse(_ground.IsClear(corner + slanted, corner - slanted));
            Assert.IsFalse(_ground.IsClear(onEdge + slanted, onEdge - slanted));
            Assert.IsTrue(_ground.SweepSphere(corner + Vector3.UnitY, -2 * Vector3.UnitY, 0.01f, out SolidHit touch));
            Assert.AreEqual(0.5f, touch.Fraction, 0.01f);
        }
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(0.2f)]
    public void NothingLiesBeforeTheFirstHit(float radius)
    {
        const float Size = 40;
        Random random = new(3);
        Vector3 Place(float size) => new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) * size;
        int[] triangles = Enumerable.Range(0, 30).ToArray();
        for (ulong piece = 0; piece < 400; piece++)
        {
            Vector3[] vertices = triangles.Select(_ => Place(6)).ToArray();
            _ground.Add(piece, vertices, triangles, Place(Size), Quaternion.Identity);
        }

        for (int i = 0; i < 20_000; i++)
        {
            Vector3 start = Place(Size);
            Vector3 displacement = Place(Size) - start;
            if (_ground.SweepSphere(start, displacement, radius, out SolidHit hit) && hit.Fraction > 0.01f)
            {
                Vector3 before = displacement * (hit.Fraction - 0.005f);
                Assert.IsFalse(_ground.SweepSphere(start, before, radius, out _), $"from {start} along {displacement}");
            }
        }
    }

    [TestMethod]
    public void SurfaceIsSolidFromBothSides()
    {
        AddSquare(Floor, default);
        Vector3 above = new(1, 2, 1);
        Vector3 below = new(1, -2, 1);

        Assert.IsFalse(_ground.IsClear(above, below));
        Assert.IsFalse(_ground.IsClear(below, above));
        Assert.IsTrue(_ground.IsClear(above, new(-1, 0.1f, -1)));
        Assert.IsTrue(_ground.IsClear(above, above));
        foreach (float radius in new[] { 0, 0.5f })
        {
            Assert.IsTrue(_ground.SweepSphere(below, above - below, radius, out SolidHit hit));
            Assert.AreEqual(-1, hit.Normal.Y, 0.001f);
        }
    }

    [TestMethod]
    [DataRow(0f, 0.5f)]
    [DataRow(0.4f, 0.4f)]
    public void FirstSurfaceOnTheWayIsHit(float radius, float fraction)
    {
        AddSquare(Floor, default);
        AddSquare(Deck, new(0, 3, 0));

        Assert.IsTrue(_ground.SweepSphere(new(1, 5, 1), new(0, -4, 0), radius, out SolidHit hit));

        Assert.AreEqual(Deck, hit.Piece);
        Assert.AreEqual(fraction, hit.Fraction, 0.001f);
        Assert.AreEqual(1, hit.Normal.Y, 0.001f);
        Assert.IsFalse(_ground.SweepSphere(new(1, 5, 1), new(0, -1.5f, 0), radius, out _));
    }

    [TestMethod]
    public void SweepMeetsATurnedPieceWhereItStands()
    {
        AddSquare(Floor, new(10, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2));

        Assert.IsTrue(_ground.SweepSphere(new(5, 1, 1), new(10, 0, 0), 0.5f, out SolidHit hit));

        Assert.AreEqual(0.45f, hit.Fraction, 0.001f);
        Assert.AreEqual(0, Vector3.Distance(-Vector3.UnitX, hit.Normal), 0.001f);
    }

    [TestMethod]
    public void NothingIsHitFromBehindByLeavingIt()
    {
        AddSquare(Floor, default);
        for (float turn = 0; turn < MathF.Tau; turn += 0.1f)
        {
            Vector3 way = new(MathF.Cos(turn), 0.5f, MathF.Sin(turn));
            Assert.IsFalse(_ground.SweepSphere(new(1, 1e-4f, 1), way, 0, out _), $"{way}");
        }
    }

    [TestMethod]
    public void SphereThatTouchesAtTheStartHitsThere()
    {
        AddSquare(Floor, default);

        Assert.IsTrue(_ground.SweepSphere(new(1, 0.2f, 1), new(0, 4, 0), 0.5f, out SolidHit hit));

        Assert.AreEqual(new(Floor, 0, Vector3.Zero), hit);
    }

    [TestMethod]
    public void PieceIsFoundWhereItWasMovedUntilItIsRemoved()
    {
        AddSquare(Floor, default);
        Vector3 oldPlace = new(1, 0, 1);
        Vector3 newPlace = new(21, 7, 1);

        Assert.IsTrue(_ground.Move(Floor, new(20, 7, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1)));

        Assert.IsFalse(_ground.TryFindGround(oldPlace, 1, out _));
        Assert.IsTrue(_ground.TryFindGround(newPlace, 1, out _));
        Assert.IsTrue(_ground.Remove(Floor));
        Assert.IsFalse(_ground.TryFindGround(newPlace, 1, out _));
        Assert.IsFalse(_ground.Remove(Floor));
        Assert.IsFalse(_ground.Move(Floor, default, Quaternion.Identity));
        AddSquare(Floor, default);
        Assert.IsTrue(_ground.TryFindGround(oldPlace, 1, out _));
    }

    [TestMethod]
    public void NothingFindsAPieceThatIsAwayAndItComesBackWhereItWasMovedSince()
    {
        AddSquare(Floor, default);
        Assert.IsTrue(_ground.SetAway(Floor, true));
        Assert.IsTrue(_ground.SetAway(Floor, true));

        Assert.IsFalse(_ground.TryFindGround(new(1, 0, 1), 1, out _));
        Assert.IsTrue(_ground.IsClear(new(1, 2, 1), new(1, -2, 1)));
        _ground.FindTriangles(new(new(-50), new(50)), _triangles);
        Assert.IsEmpty(_triangles);
        Assert.Throws<ArgumentException>(() => AddSquare(Floor, default));

        Assert.IsTrue(_ground.Move(Floor, new(20, 7, 0), Quaternion.Identity));
        Assert.IsFalse(_ground.TryFindGround(new(21, 7, 1), 1, out _));
        Assert.IsTrue(_ground.SetAway(Floor, false));
        Assert.IsTrue(_ground.TryFindGround(new(21, 7, 1), 1, out _));

        _ground.SetAway(Floor, true);
        Assert.IsTrue(_ground.Remove(Floor));
        Assert.IsFalse(_ground.SetAway(Floor, false));
        AddSquare(Floor, default);
        Assert.IsTrue(_ground.TryFindGround(new(1, 0, 1), 1, out _));
    }

    [TestMethod]
    public void EdgeIsSolidWhicheverCornersOfATriangleAreTheSame()
    {
        foreach (int[] corners in new int[][] { [0, 0, 1], [0, 1, 0], [1, 0, 0] })
        {
            _ground.Add(Floor, [new(-4, 0, 0), new(4, 0, 0)], corners, default, Quaternion.Identity);
            Assert.IsTrue(_ground.SweepSphere(new(1, 2, 0), new(0, -4, 0), 1, out SolidHit hit));
            Assert.AreEqual(0.25f, hit.Fraction, 0.001f);
            _ground.Remove(Floor);
        }
    }

    [TestMethod]
    public void NumbersThatAreNoPlaceAreRefused()
    {
        AddSquare(Floor, default);
        Vector3 nowhere = new(float.NaN, 0, 0);

        Assert.Throws<ArgumentException>(() => _ground.IsClear(new(1, 2, 1), nowhere));
        Assert.Throws<ArgumentException>(() => _ground.TryFindGround(nowhere, 1, out _));
        Assert.Throws<ArgumentException>(() => _ground.Move(Floor, nowhere, Quaternion.Identity));
        Assert.Throws<ArgumentException>(() => _ground.Move(Floor, default, default));

        _ground.Move(Floor, default, new(0, 0, 0, 2));
        Assert.IsTrue(_ground.SweepSphere(new(1, 2, 1), new(0, -4, 0), 0.5f, out SolidHit hit));
        Assert.AreEqual(1, hit.Normal.Length(), 0.001f);
    }

    [TestMethod]
    public void TrianglesThatTouchABoxAreFoundOnceUntilTheirPieceIsRemoved()
    {
        Vector3[] corners = [new(-4, 0, -4), new(-4, 0, 4), new(4, 0, 4), new(4, 0, -4)];
        _ground.Add(Floor, corners, [0, 1, 2, 0, 2, 3], default, Quaternion.Identity);
        _ground.Add(Deck, corners, [0, 1, 2, 0, 2, 3], new(8, 1, 0), Quaternion.Identity);
        BoundingBox box = new(new(1, -1, 2), new(5, 2, 3));
        GroundTriangle[] ofFloor = [new(Floor, corners[0], corners[1], corners[2]), new(Floor, corners[0], corners[2], corners[3])];
        List<GroundTriangle> found = [];

        _ground.FindTriangles(box, found);

        // The bounds of the other triangle of the deck touch the box too.
        CollectionAssert.AreEquivalent((GroundTriangle[])[.. ofFloor, new(Deck, new(4, 1, -4), new(4, 1, 4), new(12, 1, 4))], found);

        _ground.Remove(Deck);
        found.Clear();
        _ground.FindTriangles(box, found);
        CollectionAssert.AreEquivalent(ofFloor, found);
    }

    [TestMethod]
    public void ATurnedTriangleIsFoundWhereItIsCutByTheBox()
    {
        Random random = new(1);
        BoundingBox box = new(new(-1, -0.5f, -2), new(1, 0.5f, 2));
        int[] counts = [0, 0];
        for (int index = 0; index < 2000; index++)
        {
            Vector3[] corners = [Next(3), Next(3), Next(3)];
            Vector3 position = Next(2);
            var orientation = Quaternion.Normalize(new(Next(1), random.NextSingle()));
            Vector3[] placed = [.. corners.Select(corner => position + Vector3.Transform(corner, orientation))];
            bool touches = IsCut(placed, box, -0.001f);
            if (touches != IsCut(placed, box, 0.001f))
            {
                continue;
            }
            List<GroundTriangle> found = [];
            _ground.Add(Floor, corners, [0, 1, 2], position, orientation);

            _ground.FindTriangles(box, found);

            _ground.Remove(Floor);
            Assert.HasCount(touches ? 1 : 0, found, $"{index}");
            counts[found.Count]++;
            if (touches)
            {
                Assert.IsLessThan(1e-4f, Vector3.Distance(placed[0], found[0].A) + Vector3.Distance(placed[1], found[0].B) + Vector3.Distance(placed[2], found[0].C), $"{index}");
            }
        }
        Assert.IsGreaterThan(200, counts.Min());

        Vector3 Next(float most) => new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 2 * most;
    }

    // Cuts off what lies outside each side of the box, and tells whether anything is left.
    private static bool IsCut(Vector3[] corners, BoundingBox box, float wider)
    {
        List<Vector3> left = [.. corners];
        for (int side = 0; side < 6; side++)
        {
            int axis = side / 2;
            float sign = side % 2 == 0 ? 1 : -1;
            float limit = (side % 2 == 0 ? box.Max[axis] : -box.Min[axis]) + wider;
            List<Vector3> kept = [];
            for (int index = 0; index < left.Count; index++)
            {
                Vector3 from = left[index];
                Vector3 to = left[(index + 1) % left.Count];
                float before = (sign * from[axis]) - limit;
                float after = (sign * to[axis]) - limit;
                if (before <= 0)
                {
                    kept.Add(from);
                }
                if (before * after < 0)
                {
                    kept.Add(Vector3.Lerp(from, to, before / (before - after)));
                }
            }
            left = kept;
        }
        return left.Count > 0;
    }

    [TestMethod]
    [DoNotParallelize]
    public void QuestionsAllocateNothing()
    {
        AddSquare(Floor, default);

        Assert.AreEqual(0, Allocations.WhenWarm(AskEverything));
    }

    private static GroundHit Round(GroundHit hit) =>
        new(hit.Piece, MathF.Round(hit.Height, 3), Vector3.Round(hit.Normal * 1000) / 1000);

    private void AskEverything()
    {
        _ground.TryFindGround(new(1, 0, 1), 1, out _);
        _ground.IsClear(new(1, 2, 1), new(1, -2, 1));
        _ground.SweepSphere(new(1, 2, 1), new(0, -4, 0), 0.5f, out _);
        _triangles.Clear();
        _ground.FindTriangles(new(new(0, -1, 0), new(1, 1, 1)), _triangles);
    }

    private void AddSquare(ulong key, Vector3 position, Quaternion? orientation = null, float halfSize = 4)
    {
        Vector3[] corners =
        [
            new(-halfSize, 0, -halfSize),
            new(-halfSize, 0, halfSize),
            new(halfSize, 0, halfSize),
            new(halfSize, 0, -halfSize),
        ];
        // The last triangle has no area, as happens in real levels.
        _ground.Add(key, corners, [0, 1, 2, 0, 2, 3, 1, 1, 2], position, orientation ?? Quaternion.Identity);
    }
}
