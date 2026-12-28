// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using CsCheck;

namespace Ore.Physics.Bepu.Tests;

[TestClass]
public sealed class BepuSpatialIndexTests
{
    [TestMethod]
    public void FindsWhatTheScanFindsThroughAddsMovesAndRemoves() =>
        Gen.UInt.Array[60000].Sample(numbers => CompareWithTheScan(new Draws(numbers)), iter: 1, print: static _ => "draws");

    private static void CompareWithTheScan(Draws random)
    {
        using BepuSpatialIndexProvider provider = new();
        BroadPhase scan = new();
        BroadPhase tree = new(provider.CreateIndex());
        Dictionary<ulong, Vector3> placed = [];
        ulong nextKey = 1;
        for (int step = 0; step < 400; step++)
        {
            for (int change = 0; change < 20; change++)
            {
                int what = random.Next(10);
                if (what < 3 || placed.Count < 5)
                {
                    Vector3 at = RandomPoint(random);
                    int layer = random.Next(4);
                    scan.Add(nextKey, Box(at), layer);
                    tree.Add(nextKey, Box(at), layer);
                    placed.Add(nextKey++, at);
                }
                else if (what < 4)
                {
                    ulong key = placed.Keys.ElementAt(random.Next(placed.Count));
                    Assert.IsTrue(scan.Remove(key));
                    Assert.IsTrue(tree.Remove(key));
                    placed.Remove(key);
                }
                else
                {
                    ulong key = placed.Keys.ElementAt(random.Next(placed.Count));
                    Vector3 at = placed[key] + new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f);
                    scan.Move(key, Box(at));
                    tree.Move(key, Box(at));
                    placed[key] = at;
                }
            }
            uint mask = (uint)random.Next(1, 16);
            Vector3 center = RandomPoint(random);
            float radius = random.NextSingle() * 6;
            Vector3 way = new(random.NextSingle() * 8 - 4, 0, random.NextSingle() * 8 - 4);
            foreach (BroadPhaseOrder order in (BroadPhaseOrder[])[BroadPhaseOrder.ByKey, BroadPhaseOrder.ByDistance])
            {
                Assert.AreSequenceEqual(Hits(scan.OverlapSphere(center, radius, mask, order)), Hits(tree.OverlapSphere(center, radius, mask, order)));
                Assert.AreSequenceEqual(Hits(scan.SweepBox(Box(center), way, mask, order)), Hits(tree.SweepBox(Box(center), way, mask, order)));
            }
            Assert.AreSequenceEqual(
                Hits(scan.OverlapSphere(center, radius, mask, BroadPhaseOrder.None)).OrderBy(hit => hit.Key).ToList(),
                Hits(tree.OverlapSphere(center, radius, mask, BroadPhaseOrder.None)).OrderBy(hit => hit.Key).ToList());
        }
    }

    [TestMethod]
    public void AnIndexCannotBeUsedOnceItsProviderIsDisposed()
    {
        BepuSpatialIndexProvider provider = new();
        ISpatialIndex index = provider.CreateIndex();
        index.Add(1, Box(Vector3.Zero), 0);
        provider.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => index.Move(1, Box(Vector3.One)));
    }

    [TestMethod]
    [DataRow("scan")]
    [DataRow("tree")]
    public void AnUnusedKeyIsRefusedAndChangesNothing(string kind)
    {
        using BepuSpatialIndexProvider provider = new();
        ISpatialIndex index = Create(kind, provider);
        index.Add(10, Box(Vector3.Zero), 0);
        index.Add(20, Box(Vector3.One), 0);

        Assert.ThrowsExactly<ArgumentException>(() => index.Remove(999));
        Assert.ThrowsExactly<ArgumentException>(() => index.Move(999, Box(Vector3.Zero)));
        index.Remove(10);

        Assert.AreSequenceEqual([(20ul, Box(Vector3.One))], FindAll(index));
    }

    [TestMethod]
    [DataRow("scan")]
    [DataRow("tree")]
    public void AKeyInUseIsRefusedAndChangesNothing(string kind)
    {
        using BepuSpatialIndexProvider provider = new();
        ISpatialIndex index = Create(kind, provider);
        index.Add(1, Box(Vector3.Zero), 0);

        Assert.ThrowsExactly<ArgumentException>(() => index.Add(1, Box(Vector3.One), 0));
        Assert.AreSequenceEqual([(1ul, Box(Vector3.Zero))], FindAll(index));
        index.Remove(1);
        Assert.IsEmpty(FindAll(index));
    }

    [TestMethod]
    [DataRow("scan")]
    [DataRow("tree")]
    public void AnEnumeratorDisposedTwiceGivesItsBufferBackOnce(string kind)
    {
        using BepuSpatialIndexProvider provider = new();
        BroadPhase places = new(Create(kind, provider));
        places.Add(1, Box(Vector3.Zero), 0);
        places.Add(3, Box(Vector3.Zero), 0);
        places.Add(2, Box(new Vector3(10, 0, 0)), 0);
        places.Add(4, Box(new Vector3(10, 0, 0)), 0);
        BroadPhase.Enumerator first = places.OverlapSphere(Vector3.Zero, 1, 1, BroadPhaseOrder.ByKey).GetEnumerator();
        first.Dispose();
        first.Dispose();
        default(BroadPhase.Enumerator).Dispose();

        List<ulong> near = [];
        List<ulong> far = [];
        foreach (BroadPhaseHit hit in places.OverlapSphere(Vector3.Zero, 1, 1, BroadPhaseOrder.ByKey))
        {
            near.Add(hit.Key);
            foreach (BroadPhaseHit other in places.OverlapSphere(new Vector3(10, 0, 0), 1, 1, BroadPhaseOrder.ByKey))
            {
                far.Add(other.Key);
            }
        }

        Assert.AreSequenceEqual([1ul, 3ul], near);
        Assert.AreSequenceEqual([2ul, 4ul, 2ul, 4ul], far);
    }

    [TestMethod]
    public void ABroadPhaseKeepsInStepWithAnIndexThatRefuses()
    {
        BepuSpatialIndexProvider provider = new();
        BroadPhase places = new(provider.CreateIndex());
        places.Add(1, Box(Vector3.Zero), 0);
        provider.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => places.Add(2, Box(Vector3.Zero), 0));
        Assert.IsFalse(places.Remove(2));
        Assert.ThrowsExactly<ObjectDisposedException>(() => places.Remove(1));
        Assert.ThrowsExactly<ObjectDisposedException>(() => places.Remove(1));
    }

    private static ISpatialIndex Create(string kind, BepuSpatialIndexProvider provider) =>
        kind == "scan" ? new ScanSpatialIndex() : provider.CreateIndex();

    private static List<(ulong, BoundingBox)> FindAll(ISpatialIndex index)
    {
        Everything found = new() { All = [] };
        index.FindOverlaps(new BoundingBox(new Vector3(-100), new Vector3(100)), uint.MaxValue, ref found);
        return [.. found.All.OrderBy(static one => one.Item1)];
    }

    private struct Everything : ISpatialIndexFound
    {
        public List<(ulong, BoundingBox)> All;

        public readonly void Found(ulong key, in BoundingBox bounds) => All.Add((key, bounds));
    }

    private static Vector3 RandomPoint(Draws random) => new(random.NextSingle() * 40, random.NextSingle() * 2, random.NextSingle() * 40);

    private static BoundingBox Box(Vector3 at) => new(at - new Vector3(0.4f, 0, 0.4f), at + new Vector3(0.4f, 1.8f, 0.4f));

    private static List<BroadPhaseHit> Hits(BroadPhase.Query query)
    {
        List<BroadPhaseHit> hits = [];
        foreach (BroadPhaseHit hit in query)
        {
            hits.Add(hit);
        }
        return hits;
    }
}
