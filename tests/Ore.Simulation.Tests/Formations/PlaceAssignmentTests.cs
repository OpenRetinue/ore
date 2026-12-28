// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using CsCheck;
using Ore.Simulation.Formations;

namespace Ore.Simulation.Tests.Formations;

[TestClass]
public sealed class PlaceAssignmentTests
{
    [TestMethod]
    public void NoOtherAssignmentIsShorter()
    {
        int[][] permutations = [.. Permutations([0, 1, 2, 3, 4])];
        Gen.Select(Points(5), Points(5)).Sample(
            (members, places) =>
            {
                float walk = Walk(members, places, Assign(members, places));

                Assert.IsLessThanOrEqualTo(permutations.Min(other => Walk(members, places, other)) + 0.01f, walk);
            },
            iter: 400);
    }

    // In a line every order is equally long, but rounding makes some of them seem shorter.
    [TestMethod]
    public void MembersInALineKeepTheirOrder()
    {
        Vector3[] members = [.. Enumerable.Range(0, 6).Select(index => new Vector3(0, 0, index * -0.7f))];
        Vector3[] places = [.. Enumerable.Range(0, 6).Select(index => new Vector3(0, 0, 33.3f + (index * -1.1f)))];

        Assert.AreSequenceEqual(Enumerable.Range(0, 6), Assign(members, places));
    }

    [TestMethod]
    public void PointsThatCannotBeAssignedAreRefused()
    {
        Vector3[] points = new Vector3[PlaceAssignment.MaxMembers + 1];

        Assert.HasCount(PlaceAssignment.MaxMembers, Assign(points[1..], points[1..]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Assign(points, points));
        Assert.ThrowsExactly<ArgumentException>(() => Assign(points[..2], points[..3]));
        Assert.ThrowsExactly<ArgumentException>(() => Assign([new(float.NaN, 0, 0), default], points[..2]));
    }

    [TestMethod]
    [DoNotParallelize]
    public void AssigningAllocatesNothing()
    {
        Vector3[] points = RandomPoints(new Random(1), 6);
        int[] placeOfMember = new int[6];

        Assert.AreEqual(0, Allocations.WhenWarm(() => PlaceAssignment.Assign(points, points, placeOfMember)));
    }

    private static int[] Assign(Vector3[] members, Vector3[] places)
    {
        int[] placeOfMember = new int[members.Length];
        PlaceAssignment.Assign(members, places, placeOfMember);
        return placeOfMember;
    }

    private static float Walk(Vector3[] members, Vector3[] places, int[] placeOfMember) =>
        members.Select((member, index) => Vector3.Distance(member, places[placeOfMember[index]])).Sum();

    private static Gen<Vector3[]> Points(int count) =>
        Gen.Select(Gen.Float[0, 10], Gen.Float[0, 10], static (x, z) => new Vector3(x, 0, z)).Array[count];

    private static Vector3[] RandomPoints(Random random, int count) =>
        [.. Enumerable.Range(0, count).Select(_ => new Vector3(random.NextSingle(), 0, random.NextSingle()) * 10)];

    private static IEnumerable<int[]> Permutations(int[] items) => items.Length == 0
        ? [[]]
        : items.SelectMany(first => Permutations([.. items.Where(item => item != first)]), (first, rest) => (int[])[first, .. rest]);
}
