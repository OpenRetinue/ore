// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics.Tests;

[TestClass]
public sealed class BroadPhaseTests
{
    private const uint AllLayers = uint.MaxValue;

    [TestMethod]
    public void EntryRemovedWhileListedIsLeftOut()
    {
        BroadPhase broadPhase = AtPositions(1, 2, 3, 4);
        List<ulong> listed = [];

        foreach (BroadPhaseHit hit in broadPhase.OverlapSphere(Vector3.Zero, 10, AllLayers, BroadPhaseOrder.ByKey))
        {
            listed.Add(hit.Key);
            if (hit.Key == 1)
            {
                broadPhase.Remove(2);
                broadPhase.Remove(3);
                broadPhase.Add(3, UnitBoxAt(0), 0);
                broadPhase.Add(5, UnitBoxAt(0), 0);
            }
        }

        Assert.AreSequenceEqual(new ulong[] { 1, 4 }, listed, "3 is another entry now, and 5 came later");
        Assert.AreSequenceEqual(new ulong[] { 1, 3, 4, 5 }, Near(broadPhase, Vector3.Zero, 10));
    }

    [TestMethod]
    public void RemovedKeyCanBeUsedAgain()
    {
        BroadPhase broadPhase = AtPositions(1, 2, 3);

        Assert.ThrowsExactly<ArgumentException>(() => broadPhase.Add(1, UnitBoxAt(50), 0));
        Assert.IsTrue(broadPhase.Remove(1));
        Assert.IsFalse(broadPhase.Remove(1));
        broadPhase.Add(1, UnitBoxAt(50), 1);
        broadPhase.Move(3, UnitBoxAt(60));

        Assert.AreSequenceEqual(new ulong[] { 2 }, Near(broadPhase, Vector3.Zero, 10));
        Assert.AreSequenceEqual(new ulong[] { 1 }, Near(broadPhase, new(50, 0, 0), 1));
        Assert.AreSequenceEqual(new ulong[] { 3 }, Near(broadPhase, new(60, 0, 0), 1));
    }

    // The keys of entities have the slot in one half and a number that rises with it in the other.
    [TestMethod]
    public void KeysWhoseHalvesRiseTogetherHaveHashesOfTheirOwn()
    {
        ulong[] keys = [.. Enumerable.Range(1, 600).Select(static slot => ((ulong)(slot + 7) << 32) | (uint)slot)];

        Assert.HasCount(600, keys.Select(SpatialKeyComparer.Instance.GetHashCode).Distinct());
        Assert.IsLessThan(100, keys.Select(static key => key.GetHashCode()).Distinct().Count());
    }

    [TestMethod]
    public void NearestIsListedFirstAndEqualDistancesByKey()
    {
        BroadPhase broadPhase = new();
        broadPhase.Add(9, UnitBoxAt(4), 2);
        broadPhase.Add(7, UnitBoxAt(8), 0);
        broadPhase.Add(3, UnitBoxAt(4), 5);
        broadPhase.Add(5, UnitBoxAt(4), 2);

        Assert.AreSequenceEqual(
            new ulong[] { 3, 5, 9, 7 },
            Keys(broadPhase.OverlapSphere(Vector3.Zero, 10, AllLayers, BroadPhaseOrder.ByDistance)));
        Assert.AreSequenceEqual(
            new ulong[] { 3, 5, 9, 7 },
            Keys(broadPhase.SweepBox(UnitBoxAt(0), new(10, 0, 0), AllLayers, BroadPhaseOrder.ByDistance)));
    }

    [TestMethod]
    public void OnlyTheNamedLayersAreSearched()
    {
        BroadPhase broadPhase = new();
        broadPhase.Add(1, UnitBoxAt(0), 0);
        broadPhase.Add(2, UnitBoxAt(0), 31);

        Assert.AreSequenceEqual(new ulong[] { 2 }, Near(broadPhase, Vector3.Zero, 1, 1u << 31));
        Assert.IsEmpty(Near(broadPhase, Vector3.Zero, 1, 1u << 4));
        Assert.IsEmpty(Near(broadPhase, Vector3.Zero, 1, 0));
    }

    [TestMethod]
    public void SweepFindsWhatLiesOnTheWay()
    {
        BroadPhase broadPhase = new();
        broadPhase.Add(1, UnitBoxAt(5, 5), 0);
        broadPhase.Add(2, UnitBoxAt(5, 1), 0);
        broadPhase.Add(3, UnitBoxAt(12, 12), 0);

        List<BroadPhaseHit> hits = [];
        foreach (BroadPhaseHit hit in broadPhase.SweepBox(
            UnitBoxAt(0), new(10, 0, 10), AllLayers, BroadPhaseOrder.ByDistance))
        {
            hits.Add(hit);
        }

        Assert.HasCount(1, hits, "2 is beside the way, and 3 behind its end");
        Assert.AreEqual(1ul, hits[0].Key);
        Assert.AreEqual(UnitBoxAt(5, 5), hits[0].Bounds);
        Assert.IsInRange(0.399f, 0.4f, hits[0].Fraction, "never later than the bounds are touched");
    }

    [TestMethod]
    [DataRow(1f, true)]
    [DataRow(1.01f, false)]
    public void SweepOfLengthZeroFindsWhatTheBoxTouches(float position, bool found)
    {
        BroadPhase broadPhase = new();
        broadPhase.Add(1, UnitBoxAt(position), 0);

        var hits = Keys(broadPhase.SweepBox(UnitBoxAt(0), Vector3.Zero, AllLayers, BroadPhaseOrder.ByDistance));

        Assert.HasCount(found ? 1 : 0, hits);
    }

    [TestMethod]
    public void TouchIsFoundFarFromTheOrigin()
    {
        BroadPhase broadPhase = new();
        for (int i = 0; i < 1000; i++)
        {
            float edge = 4000 + (i * 0.37f);
            broadPhase.Add((ulong)i, new(new(edge, 0, 0), new(edge + 0.1f, 1, 1)), 0);
            BoundingBox point = new(new(edge - 0.7f, 0, 0), new(edge - 0.7f, 0, 0));

            var found = Keys(broadPhase.SweepBox(point, new(0.7f, 0, 0), AllLayers, BroadPhaseOrder.ByKey));

            Assert.Contains((ulong)i, found);
        }
    }

    [TestMethod]
    public void SphereFindsTheBoundsThatItTouches()
    {
        BroadPhase broadPhase = new();
        broadPhase.Add(1, UnitBoxAt(3.5f, 4.5f), 0);

        Assert.HasCount(1, Near(broadPhase, Vector3.Zero, 5), "the corner is at 3, 4");
        Assert.IsEmpty(Near(broadPhase, Vector3.Zero, 4.99f));
    }

    [TestMethod]
    [DataRow(float.NaN, 1f)]
    [DataRow(0f, float.PositiveInfinity)]
    [DataRow(1f, 0f)]
    public void BoundsThatCannotBeFoundAreRefused(float min, float max)
    {
        BroadPhase broadPhase = AtPositions(1);
        BoundingBox bounds = new(new(min, 0, 0), new(max, 1, 1));

        Assert.ThrowsExactly<ArgumentException>(() => broadPhase.Add(2, bounds, 0));
        Assert.ThrowsExactly<ArgumentException>(() => broadPhase.Move(1, bounds));
        Assert.ThrowsExactly<ArgumentException>(
            () => Keys(broadPhase.SweepBox(bounds, Vector3.Zero, AllLayers, BroadPhaseOrder.ByKey)));
    }

    [TestMethod]
    [DoNotParallelize]
    public void SteadyUseAllocatesNothing()
    {
        BroadPhase broadPhase = AtPositions([.. Enumerable.Range(1, 200).Select(i => (ulong)i)]);
        for (int step = 0; step < 100; step++)
        {
            Step(broadPhase, step);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 100; step++)
        {
            Step(broadPhase, step);
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // Searches again for each result, and replaces and moves entries meanwhile.
    private static void Step(BroadPhase broadPhase, int step)
    {
        ulong replaced = (ulong)(step % 100) + 1;
        foreach (BroadPhaseHit hit in broadPhase.OverlapSphere(Vector3.Zero, 100, AllLayers, BroadPhaseOrder.ByKey))
        {
            broadPhase.Move(hit.Key, UnitBoxAt((float)hit.Key + (step % 2)));
            foreach (BroadPhaseHit next in broadPhase.SweepBox(
                hit.Bounds, new(5, 0, 5), AllLayers, BroadPhaseOrder.ByDistance))
            {
                if (next.Key == replaced)
                {
                    broadPhase.Remove(replaced);
                    broadPhase.Add(replaced, hit.Bounds, step % 32);
                }
            }
        }
    }

    private static BoundingBox UnitBoxAt(float x, float z = 0) =>
        new(new(x - 0.5f, -0.5f, z - 0.5f), new(x + 0.5f, 0.5f, z + 0.5f));

    private static BroadPhase AtPositions(params ulong[] keys)
    {
        BroadPhase broadPhase = new();
        foreach (ulong key in keys)
        {
            broadPhase.Add(key, UnitBoxAt(key), 0);
        }
        return broadPhase;
    }

    private static List<ulong> Near(BroadPhase broadPhase, Vector3 center, float radius, uint layerMask = AllLayers) =>
        Keys(broadPhase.OverlapSphere(center, radius, layerMask, BroadPhaseOrder.ByKey));

    private static List<ulong> Keys(BroadPhase.Query query)
    {
        List<ulong> keys = [];
        foreach (BroadPhaseHit hit in query)
        {
            keys.Add(hit.Key);
        }
        return keys;
    }
}
