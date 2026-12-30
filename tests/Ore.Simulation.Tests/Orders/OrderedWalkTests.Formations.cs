// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation.Actors;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Orders;

public sealed partial class OrderedWalkTests
{
    private static readonly FormationPlace[] Wedge = [new(-1, 1), new(1, 1), new(-2, 2), new(2, 2), new(0, 2)];

    private readonly Operation<FaceFormation, FormationFaced> _face;

    [TestMethod]
    public void FollowersStandBehindWhereTheLeaderGoesAndStayWhenTheLeaderOnlyTurns()
    {
        EntityId[] party = CreateParty(-4, 0, followers: 5);
        _world.Attach(party[0], new MoveTo(new Walk(At(4, 0), 3)));
        RunParty(party, 6);
        // It looks along the X axis, so behind is toward lower X.
        Vector3[] places = [.. Wedge.Select(static place => new Vector3(4 - place.Behind, 0, place.Right))];
        Vector3[] stand = [.. party[1..].Select(PositionOf)];
        Assert.IsTrue(places.All(place => stand.Count(position => Vector3.Distance(place, position) < 0.3f) == 1), string.Join(" ", stand));

        _world.Attach(party[0], new Face(facing: 0));
        _world.Attach(party[0], new MoveTo(new Walk(At(4.2f, 0), 3)));
        RunParty(party, 2);
        Assert.IsTrue(party[1..].Zip(stand).All(pair => Vector3.Distance(PositionOf(pair.First), pair.Second) < 0.3f));
    }

    [TestMethod]
    public void AFormationFacesTheDirectionAskedForWhileItsLeaderStands()
    {
        EntityId[] party = CreateParty(-4, 0, followers: 5);
        Assert.IsTrue(_world.View.TryGetGroup(party[0], out EntityId group));
        _world.Request(_face, new FaceFormation(group, MathF.PI / 2));
        _world.Step();
        Vector3[] places = PlacesOf(party[1..]);
        Assert.IsTrue(places.All(static place => place.X < -4.9f), string.Join(' ', places));

        // Ten degrees are too few.
        _world.Request(_face, new FaceFormation(group, (MathF.PI / 2) + 0.17f));
        RunParty(party, 1);
        Assert.AreSequenceEqual(places, PlacesOf(party[1..]));

        _world.Attach(party[0], new MoveTo(new Walk(At(-4, 5), 3)));
        RunParty(party, 0.5f);
        Assert.IsTrue(PlacesOf(party[1..]).All(static place => place.Z < 4.1f), "On a walk the way counts.");
        RunParty(party, 3);
        Assert.IsTrue(PlacesOf(party[1..]).All(static place => place.X < -4.5f), "Then the direction counts again.");

        _world.Request(_face, new FaceFormation(group, null));
        _world.Attach(party[0], new MoveTo(new Walk(At(-4, 0), 3)));
        RunParty(party, 3);
        Assert.IsTrue(PlacesOf(party[1..]).All(static place => place.Z > 0.9f), string.Join(' ', PlacesOf(party[1..])));
    }

    [TestMethod]
    public void FormationFacesTheWayOfItsLeaderAlsoWithACornerRightBeforeTheGoal()
    {
        _navigator.AddsLastCorner = true;
        EntityId[] party = CreateParty(-4, 0, followers: 5);
        _world.Attach(party[0], new MoveTo(new Walk(At(4, 0), 3)));

        RunParty(party, 1);

        Vector3[] places = PlacesOf(party[1..]);
        Assert.IsTrue(places.All(static place => place.X < 3.5f), string.Join(' ', places));
    }

    [TestMethod]
    public void PartyGoesThroughADoorAndBack()
    {
        (_navigator, _world) = CreateWorld([(-0.2f, -10, 0.2f, -0.8f), (-0.2f, 0.8f, 0.2f, 10)]);
        EntityId[] party = CreateParty(-5, 0, followers: 5);
        foreach (float goal in (float[])[5, -5])
        {
            EntityId order = _world.Attach(party[0], new MoveTo(new Walk(At(goal, 0), 3) { Precedence = 1 }));
            int steps = 0;
            for (; steps < 200 && (steps == 0 || _world.Exists(order)); steps++)
            {
                RunParty(party, 1f / TicksPerSecond);
            }
            // Alone it takes 10 m at 3 m/s. On the way back all followers stand before the door.
            Assert.IsLessThan(((10f / 3) + 1.5f) * TicksPerSecond, steps);
            RunParty(party, 5);
            Assert.IsTrue(party.All(who => Math.Sign(PositionOf(who).X) == Math.Sign(goal)));
            Assert.IsTrue(party[1..].All(who => Vector3.Distance(PositionOf(who), PositionOf(party[0])) < 3.5f));
        }
    }

    [TestMethod]
    public void AFollowerKeepsUpOnAWayAroundAWallAsOnAnOpenField()
    {
        (float openSetOut, float openMost) = FollowALeader([], At(-7, -7), At(7, 7));
        (float setOut, float most) = FollowALeader([(-0.2f, -10, 0.2f, 4)], At(-2, -5), At(2, -5));

        Assert.IsLessThan(1, setOut, $"On an open field it is {openSetOut} s.");
        Assert.IsLessThan(openMost + 0.3f, most);
    }

    // When the follower sets off, in seconds, and how far they are from the leader at most.
    private (float SetOut, float Most) FollowALeader((float X, float Z, float ToX, float ToZ)[] walls, NavigationPlace from, NavigationPlace to)
    {
        (_navigator, _world) = CreateWorld(walls);
        EntityId[] party = CreateParty(from.Position.X, from.Position.Z, followers: 1);
        RunParty(party, 1);
        Vector3 start = PositionOf(party[1]);
        EntityId order = _world.Attach(party[0], new MoveTo(new Walk(to, 3)));
        float setOut = float.PositiveInfinity;
        float most = 0;
        for (int step = 1; step == 1 || _world.Exists(order); step++)
        {
            RunParty(party, 1f / TicksPerSecond);
            most = Math.Max(most, Vector3.Distance(PositionOf(party[0]), PositionOf(party[1])));
            setOut = PositionOf(party[1]) == start ? setOut : Math.Min(setOut, (float)step / TicksPerSecond);
        }
        Assert.IsLessThan(0.3f, Vector3.Distance(to.Position, PositionOf(party[0])));
        return (setOut, most);
    }

    // They are nearer to the end of the way than the leader, but on the other side of the wall.
    [TestMethod]
    public void WhoeverIsFarBehindTheLeaderOnAWayAroundAWallHurries()
    {
        (_navigator, _world) = CreateWorld([(-0.2f, -10, 0.2f, 4)]);
        EntityId[] party = CreateParty(1.5f, -3, followers: 1);
        _world.PutBodies([new BodyPlacement(party[1], At(-1.5f, -6))]);
        _world.Attach(party[0], new MoveTo(new Walk(At(1.5f, -9), 3)));

        for (int look = 0; look < 6; look++)
        {
            RunParty(party, 0.25f);
            Assert.IsTrue(_world.View.TryGetWalk(party[1], out CurrentWalk walk), $"Look {look}");
            Assert.AreEqual(3 * 1.3f, walk.Speed, 1e-3f, $"Look {look}");
        }
    }

    [TestMethod]
    public void FollowersBehindACornerDoNotAllSearchInOneStep()
    {
        // The leader goes around the first wall, and the followers stand behind the second.
        (_navigator, _world) = CreateWorld([(-0.2f, -10, 0.2f, 4), (3, -10, 3.4f, 4)]);
        EntityId[] party = CreateParty(-2, -5, followers: 20);
        _world.PutBodies([.. party[1..].Select(static (who, index) => new BodyPlacement(who, At(4.5f + (index % 5 * 0.9f), -8 + (index / 5 * 0.9f))))]);
        _world.Attach(party[0], new MoveTo(new Walk(At(2, -5), 3)));
        Run(0.5f, isLoaded: true);
        int before = _navigator.Searches;
        int most = 0;
        for (int step = 0; step < TicksPerSecond; step++)
        {
            int searches = _navigator.Searches;
            RunParty(party, 1f / TicksPerSecond);
            most = Math.Max(most, _navigator.Searches - searches);
        }

        Assert.IsGreaterThan(20, _navigator.Searches - before);
        Assert.IsLessThan(10, most);
    }

    [TestMethod]
    public void WhoeverHasNoGroundAtTheirPlaceFollowsWhereTheLeaderHasWalked()
    {
        // A corridor, in which only the place right behind the leader has room.
        (_navigator, _world) = CreateWorld([(-10, 0.6f, 10, 1), (-10, -1, 10, -0.6f)]);
        EntityId[] party = CreateParty(-8, 0, followers: 1);
        _world.Attach(party[0], new MoveTo(new Walk(At(5, 0), 3)));
        RunParty(party, 1);
        Assert.IsTrue(_world.View.TryGetFormationPlace(party[1], out NavigationPlace place));
        Assert.AreEqual(0, place.Position.Z, 0.1f);
        Assert.AreEqual(5 - MathF.Sqrt(2), place.Position.X, 0.1f);
        RunParty(party, 5);
        Assert.AreEqual(5 - MathF.Sqrt(2), PositionOf(party[1]).X, 0.3f);
    }

    [TestMethod]
    public void NobodyIsSentToTheSpotOfALeaderWhoIsPutWhereTheFormationHasNoRoom()
    {
        (_navigator, _world) = CreateWorld([(-10, 0.6f, 10, 1), (-10, -1, 10, -0.6f)]);
        EntityId[] party = CreateParty(-5, 0, followers: 3);
        Assert.AreSequenceEqual(party[1..].Select(PositionOf), PlacesOf(party[1..]), "Whoever stands near the leader stays there.");

        _world.PutBodies([new BodyPlacement(party[0], At(5, 0))]);
        RunParty(party, 6);

        Vector3[] places = [PositionOf(party[0]), .. PlacesOf(party[1..])];
        for (int one = 1; one < places.Length; one++)
        {
            Assert.IsTrue(places.Take(one).All(other => Vector3.Distance(other, places[one]) > 0.85f), string.Join(' ', places));
            Assert.IsLessThan(3.5f, Vector3.Distance(PositionOf(party[one]), At(5, 0).Position));
        }

        // The first comes from afar and the others stand there already.
        (_navigator, _world) = CreateWorld([(-10, 0.6f, 10, 1), (-10, -1, 10, -0.6f)]);
        party = [CreateAt(5, 0), CreateAt(-5, 0), CreateAt(4.1f, 0), CreateAt(5.9f, 0)];
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new Formation(Wedge)] });
        foreach (EntityId who in party)
        {
            _world.Attach(who, new Member(group));
        }
        _world.Step();
        Assert.AreSequenceEqual(party[2..].Select(PositionOf), PlacesOf(party[2..]), "Nobody from afar gets the spot of whoever stands there.");
    }

    [TestMethod]
    public void WayAheadOverAHillLiesOnTheGround()
    {
        EntityId[] party = CreatePartyBeforeARidge(followers: 0);
        _world.Attach(party[0], new MoveTo(new Walk(At(4.6f, 0), 3)));
        Run(0.5f, isLoaded: true);

        Assert.IsTrue(_world.View.TryGetWalk(party[0], out CurrentWalk walk));
        List<NavigationPlace> ahead = [];
        _world.View.GetPathAhead(walk.Walk, ahead);
        Assert.AreEqual(1.8f, ahead.Max(static corner => corner.Position.Y), 0.3f);
        Assert.AreEqual(0, _navigator.Searches);
    }

    [TestMethod]
    public void FollowersSetOutAtOnceForPlacesOnAHill()
    {
        EntityId[] party = CreatePartyBeforeARidge(followers: 2);
        _world.Attach(party[0], new MoveTo(new Walk(At(4.6f, 0), 3)));

        RunParty(party, 2.5f);

        Assert.IsTrue(party[1..].All(body => PositionOf(body).X > -6), string.Join(' ', party.Select(PositionOf)));
    }

    // A ridge 1.8 m high, so narrow that only the places right behind a leader have room.
    private EntityId[] CreatePartyBeforeARidge(int followers)
    {
        (float X, float Y)[] ridge = [(-10, 0), (-0.5f, 0), (2, 1.8f), (4.5f, 0), (10, 0)];
        List<Vector3> vertices = [.. ridge.SelectMany(static point => new Vector3[] { new(point.X, point.Y, -0.6f), new(point.X, point.Y, 0.6f) })];
        List<int> triangles = [.. Enumerable.Range(0, ridge.Length - 1).SelectMany(
            static part => new[] { 2 * part, (2 * part) + 1, (2 * part) + 2, (2 * part) + 2, (2 * part) + 1, (2 * part) + 3 })];
        NavigationGeometry geometry = new()
        {
            Vertices = vertices,
            Triangles = triangles,
            TriangleLayers = [.. Enumerable.Repeat(1u, triangles.Count / 3)],
        };
        (_navigator, _world) = CreateWorld(geometry, []);
        return CreateParty(-7, 0, followers);
    }

    [TestMethod]
    public void PlacesAreLaidAnewOnceASteeredLeaderHasMovedOnAndWhenAMemberLeaves()
    {
        EntityId[] party = CreateParty(-6, 0, followers: 3);
        RunParty(party, 2);
        EntityId steer = _world.Attach(party[0], new Steer(MathF.PI / 2, 2));
        Vector3[] before = PlacesOf(party[1..]);
        RunParty(party, 1);
        Assert.AreSequenceEqual(before, PlacesOf(party[1..]));
        RunParty(party, 1);
        Assert.IsTrue(PlacesOf(party[1..]).All(place => place.X > -5.5f));
        _world.End(steer);

        // The next leader has no place any more, and the two others still have one each.
        _world.Request(_life.Kill, new Kill(party[0]));
        RunParty(party[1..], 1);
        Assert.IsFalse(_world.View.TryGetFormationPlace(party[1], out _));
        Assert.HasCount(2, PlacesOf(party[2..]).Distinct().ToArray());
    }

    [TestMethod]
    public void SeveralSentToAWallGetPlacesOfTheirOwnWhereTheyCanStand()
    {
        (_navigator, _world) = CreateWorld([(-10, 0.6f, 10, 1)]);
        EntityId[] bodies = [.. Enumerable.Range(0, 14).Select(index => CreateAt(-8 + (index % 7), -4 - (index / 7)))];
        List<NavigationPlace> places = [];
        Assert.IsTrue(FormationPlaces.TryFind(_world.View, At(3, 0), 0, Wedge, bodies, places));
        Assert.HasCount(bodies.Length, places);
        Assert.IsTrue(places.TrueForAll(place => place.Position.Z < 0.3f));
        for (int one = 0; one < places.Count; one++)
        {
            Assert.IsTrue(places.Take(one).All(other => Vector3.Distance(other.Position, places[one].Position) > 0.85f));
        }
        Assert.IsFalse(FormationPlaces.TryFind(_world.View, At(40, 0), 0, Wedge, bodies, places));
    }

    // The upper floor is 3 m above the eastern half of the lower one, with a ramp at the side.
    [TestMethod]
    public void WhoeverStandsBelowTheirPlaceWalksUpToIt()
    {
        (_navigator, _world) = CreateWorld(new()
        {
            Vertices =
            [
                new(-14, 0, -3), new(-14, 0, 3), new(10, 0, 3), new(10, 0, -3),
                new(-14, 0, 3), new(-14, 0, 6), new(-10, 0, 6), new(-10, 0, 3),
                new(-10, 0, 3.5f), new(-10, 0, 6), new(-2, 3, 6), new(-2, 3, 3.5f),
                new(-2, 3, -3), new(-2, 3, 6), new(10, 3, 6), new(10, 3, -3),
            ],
            Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7, 8, 9, 10, 8, 10, 11, 12, 13, 14, 12, 14, 15],
            TriangleLayers = [.. Enumerable.Repeat(1u, 8)],
        }, []);
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new Formation(Wedge)] });
        EntityId[] party = [.. Enumerable.Range(5, 2).Reverse().Select(x => _world.Create(new NewEntity { States = [_life.WithValue(10)], Body = Person, Place = new(new Vector3(x, 3, 0)), Rules = [new Member(group)] }))];
        Run(0.2f);
        Assert.IsTrue(_world.View.TryGetFormationPlace(party[1], out NavigationPlace place));
        Assert.AreEqual(3, place.Position.Y, 0.2f);
        _world.PutBodies([new BodyPlacement(party[1], new(place.Position with { Y = 0 }))]);
        Run(0.1f);
        Assert.AreEqual(0, PositionOf(party[1]).Y, 0.2f);

        _world.Attach(party[1], new KeepPlace(3));
        Run(20);

        Assert.AreEqual(0, Vector3.Distance(place.Position, PositionOf(party[1])), 0.3f);
    }

    // The leader is the first.
    private EntityId[] CreateParty(float x, float z, int followers)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new Formation(Wedge)] });
        EntityId[] party = [.. Enumerable.Range(0, followers + 1).Select(index => CreateAt(x - (index * 0.9f), z))];
        foreach (EntityId who in party)
        {
            _world.Attach(who, new Member(group));
        }
        _world.Step();
        return party;
    }

    // As the decisions of a follower do: whoever is far from their place goes there.
    private void RunParty(EntityId[] party, float seconds)
    {
        for (int step = 0; step < MathF.Round(seconds * TicksPerSecond); step++)
        {
            foreach (EntityId who in party)
            {
                if (_world.View.TryGetFormationPlace(who, out NavigationPlace place)
                    && Vector3.Distance(place.Position, PositionOf(who)) > 1)
                {
                    _world.Attach(who, new KeepPlace(3));
                }
            }
            Run(1f / TicksPerSecond, isLoaded: true);
        }
    }

    private Vector3[] PlacesOf(EntityId[] followers) =>
        [.. followers.Select(who => _world.View.TryGetFormationPlace(who, out NavigationPlace place)
            ? place.Position
            : throw new InvalidOperationException($"{who} has no place."))];
}
