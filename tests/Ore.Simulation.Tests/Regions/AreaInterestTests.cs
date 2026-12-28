// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Regions;

namespace Ore.Simulation.Tests.Regions;

[TestClass]
public sealed class AreaInterestTests
{
    // Three areas in a row along X, joined at x = 100 and x = 125, and a cellar under the first, whose stairs end 8 m down.
    private static readonly Areas Row = new(4, (0, 1, new(100, 0, 0)), (1, 2, new(125, 0, 0)), (0, 3, new(50, -8, 0)));

    private static readonly InterestSettings Settings = new(
        Loaded: new ReachShape(30, 5, 5),
        Kept: new ReachShape(70, 15, 15),
        KeptSeconds: 5,
        RecheckDistance: 1);

    [TestMethod]
    public void ACellarRightBelowIsNotReachedWhenItIsTooDeep()
    {
        AreaInterest interest = Standing(new(50, 0, 0), 0);

        Assert.DoesNotContain(3, interest.InReach);
        Assert.Contains(3, interest.Kept);
    }

    [TestMethod]
    public void AnAreaIsLetGoOnlyAfterTheDelayAndWhenNothingNeedsIt()
    {
        AreaInterest interest = Standing(new(50, 0, 0), 0);
        interest.MarkLoaded(1, now: 0);

        interest.SetSource(0, new(20, 0, 0), 0);
        interest.Update(Row, now: 1);

        Assert.IsFalse(interest.TryLetGo(5.9, _ => false, out _));
        Assert.IsFalse(interest.TryLetGo(6, _ => true, out _));
        Assert.IsTrue(interest.TryLetGo(6, _ => false, out int area));
        Assert.AreEqual(1, area);
        Assert.IsFalse(interest.TryLetGo(100, _ => false, out _));
    }

    [TestMethod]
    [DataRow(2, 3)]
    [DataRow(3, 2)]
    public void AreasAreLetGoInAnOrderThatDoesNotDependOnWhichWasToldFirst(int first, int second)
    {
        AreaInterest interest = Standing(new(-50, 0, 0), 0);
        interest.MarkLoaded(1, now: 1);
        interest.MarkLoaded(first, now: 0);
        interest.MarkLoaded(second, now: 0);

        List<int> gone = [];
        while (interest.TryLetGo(100, _ => false, out int area))
        {
            gone.Add(area);
        }

        Assert.AreSequenceEqual([2, 3, 1], gone);
    }

    [TestMethod]
    public void WhoeverTurnsBackFindsTheAreaStillThere()
    {
        AreaInterest interest = Standing(new(20, 0, 0), 0);
        interest.MarkLoaded(1, now: 0);

        interest.SetSource(0, new(50, 0, 0), 0);
        interest.Update(Row, now: 3);

        Assert.IsFalse(interest.TryLetGo(100, _ => false, out _));
    }

    [TestMethod]
    public void NothingIsLetGoWhileASourceStandsOnGroundThatIsNotThere()
    {
        AreaInterest interest = Standing(new(50, 0, 0), 0);
        interest.MarkLoaded(1, now: 0);

        interest.SetSource(0, new(20, 0, 0), 0);
        interest.SetSource(1, new(900, 0, 0), -1);
        interest.Update(Row, now: 1);

        Assert.IsFalse(interest.IsKnown);
        Assert.Contains(1, interest.Kept);
        Assert.IsFalse(interest.TryLetGo(100, _ => false, out _));
    }

    [TestMethod]
    public void ASourceWalksOnThroughAreasThatAnotherSourceReached()
    {
        AreaInterest interest = new(Settings);
        interest.SetSource(0, new(75, 0, 0), 0);
        interest.SetSource(1, new(99, 0, 0), 0);

        interest.Update(Row, now: 0);

        Assert.AreEqual("0 1 2", Listed(interest.InReach));
    }

    [TestMethod]
    public void ASourceThatStepsIntoAnotherAreaIsWorkedOutAtOnce()
    {
        AreaInterest interest = Standing(new(94.5f, 0, 0), 0);
        Assert.DoesNotContain(2, interest.InReach);

        interest.SetSource(0, new(95.2f, 0, 0), 1);
        interest.Update(Row, now: 1);

        Assert.Contains(2, interest.InReach);
    }

    [TestMethod]
    public void ReachDependsOnWhereTheSourceIsAndNotOnWhereItWas()
    {
        AreaInterest moved = Standing(new(69.4f, 0, 0), 0);
        moved.SetSource(0, new(70.2f, 0, 0), 0);
        moved.Update(Row, now: 0);

        Assert.AreEqual(Listed(Standing(new(70.2f, 0, 0), 0).InReach), Listed(moved.InReach));
    }

    // Four areas in a row, joined at x = 10, 20 and 30, of which the first and the last are apart.
    [TestMethod]
    public void OfTwoAreasThatAreApartTheOtherComesOnceWhenTheSourceGoesOnAndNotWhileItStepsToAndFro()
    {
        AreaInterest interest = Apart(out Areas areas);
        interest.MarkLoaded(1, now: 0);
        interest.MarkLoaded(2, now: 0);
        HashSet<int> there = [1, 2];
        List<string> changes = [];
        Go(9.5f);

        foreach (float x in (float[])[14, 19, 21, 19, 23, 18, 20.5f, 19.5f])
        {
            Go(x);
        }
        Assert.AreSequenceEqual(["+0"], changes);

        foreach (float x in (float[])[23, 25, 21, 19, 17, 19, 21])
        {
            Go(x);
        }
        Assert.AreSequenceEqual(["+0", "-0", "+3"], changes);

        foreach (float x in (float[])[17, 15, 19, 21])
        {
            Go(x);
        }
        Assert.AreSequenceEqual(["+0", "-0", "+3", "-3", "+0"], changes);

        // As a host does, which brings what is wanted and then lets go.
        void Go(float x)
        {
            for (int step = 0; step < 3; step++)
            {
                interest.SetSource(0, new(x, 0, 0), (int)(x / 10));
                interest.Update(areas, now: 0);
                foreach (int area in interest.InReach.Where(there.Add).ToList())
                {
                    interest.MarkLoaded(area, now: 0);
                    changes.Add($"+{area}");
                }
                Assert.IsFalse(there.Contains(0) && there.Contains(3));
                while (interest.TryLetGo(0, static _ => false, out int gone))
                {
                    there.Remove(gone);
                    changes.Add($"-{gone}");
                }
            }
        }
    }

    [TestMethod]
    public void OfTwoAreasThatAreApartTheOneOfWhoeverLeadsIsThereUnlessSomebodyStandsInTheOther()
    {
        AreaInterest interest = Apart(out Areas areas);
        interest.SetSource(0, new(15, 0, 0), 1);
        interest.SetSource(1, new(25, 0, 0), 2, SourceRank.Leads);
        interest.Update(areas, now: 0);
        Assert.AreEqual("1 2 3", Listed(interest.InReach));

        interest.SetSource(0, new(5, 0, 0), 0);
        interest.Update(areas, now: 0);
        Assert.AreEqual("0 1 2", Listed(interest.InReach));
        Assert.IsTrue(interest.TryGetWaitsFor(3, out int other));
        Assert.AreEqual(0, other);

        interest.SetSource(0, new(5, 0, 0), 0, SourceRank.Away);
        interest.Update(areas, now: 0);
        Assert.AreEqual("1 2 3", Listed(interest.InReach));
    }

    private static AreaInterest Apart(out Areas areas)
    {
        areas = new Areas(4, (0, 1, new(10, 0, 0)), (1, 2, new(20, 0, 0)), (2, 3, new(30, 0, 0)));
        return new AreaInterest(Settings with { Loaded = ReachShape.Round(40), Kept = ReachShape.Round(50) }, [(0, 3)], changeBeyondMeters: 4);
    }

    [TestMethod]
    public void BandsThatDoNotNestAreRefused() =>
        Assert.ThrowsExactly<ArgumentException>(() => new AreaInterest(Settings with { Loaded = ReachShape.Round(100) }));

    private static string Listed(IReadOnlySet<int> areas) => string.Join(' ', areas.Order());

    private static AreaInterest Standing(Vector3 position, int area)
    {
        AreaInterest interest = new(Settings);
        interest.SetSource(0, position, area);
        interest.Update(Row, now: 0);
        return interest;
    }

    private sealed class Areas : IJoinedAreas
    {
        private readonly List<AreaLink>[] _links;

        public Areas(int count, params (int First, int Second, Vector3 Point)[] links)
        {
            _links = new List<AreaLink>[count];
            for (int area = 0; area < count; area++)
            {
                _links[area] = [];
            }
            foreach ((int first, int second, Vector3 point) in links)
            {
                _links[first].Add(new AreaLink(second, point));
                _links[second].Add(new AreaLink(first, point));
            }
        }

        public int Count => _links.Length;

        public int GetLinkCount(int area) => _links[area].Count;

        public AreaLink GetLink(int area, int index) => _links[area][index];
    }
}
