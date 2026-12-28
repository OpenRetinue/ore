// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation.DotRecast.Tests;

[TestClass]
public sealed class DotRecastAvoidanceTests
{
    private const float StepSeconds = 1 / 30f;
    private const float Radius = 0.4f;
    private const float MaxSpeed = 4;

    // A wall with a door of 1.2 m around the origin.
    private const float HalfDoor = 0.6f;
    private const float HalfWall = 0.2f;

    private static readonly GroundEdge[] Walls = WallsAround(HalfDoor, HalfWall);

    private static readonly GroundEdge[] Edges = WallsAround(HalfDoor - Radius, HalfWall + Radius);

    [TestMethod]
    [DataRow(25, 0, 20)]
    [DataRow(6, 6, 40)]
    [DataRow(12, 12, 60)]
    public void CrowdGetsThroughANarrowDoor(int there, int back, int seconds)
    {
        Assert.AreEqual(0, CountStuckAtDoor(there, back, seconds));
    }

    [TestMethod]
    public void WalkersPassEachOtherWithoutTouching()
    {
        DotRecastAvoidance avoidance = new(StepSeconds);
        AvoidanceAgent one = Agent(new(-5, 0, 0), new(MaxSpeed, 0, 0));
        AvoidanceAgent other = Agent(new(5, 0, 0), new(-MaxSpeed, 0, 0));
        float nearest = float.PositiveInfinity;
        for (int step = 0; step < 120; step++)
        {
            Vector3 first = avoidance.ProposeVelocity(one, [other], [], MaxSpeed, false);
            Vector3 second = avoidance.ProposeVelocity(other, [one], [], MaxSpeed, false);
            one = one with { Position = one.Position + (first * StepSeconds), Velocity = first };
            other = other with { Position = other.Position + (second * StepSeconds), Velocity = second };
            nearest = Math.Min(nearest, Vector3.Distance(one.Position, other.Position));
        }

        Assert.IsGreaterThan(2 * Radius, nearest);
        Assert.IsGreaterThan(5, one.Position.X);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OverlappingWalkersArePushedApart(bool forcesItsWay)
    {
        DotRecastAvoidance avoidance = new(StepSeconds);
        AvoidanceAgent walker = Agent(Vector3.Zero, Vector3.Zero);

        Vector3 velocity = avoidance.ProposeVelocity(
            walker, [Agent(new(0.7f, 0.1f, 0), Vector3.Zero)], [], MaxSpeed, forcesItsWay);

        Assert.IsLessThan(-1, velocity.X);
        Assert.AreEqual(0, velocity.Y);
    }

    [TestMethod]
    [DataRow(0.02f, 0, 0.02f / StepSeconds)]
    [DataRow(0.5f, 9, 9, DisplayName = "As fast as a fast leader")]
    [DataRow(0.7f, 1, 4, DisplayName = "No faster than that")]
    public void WhoeverMakesWayWalksOffTheWholeOverlapAndFasterThanItWalks(float overlap, float leaderSpeed, float pushSpeed)
    {
        DotRecastAvoidance avoidance = new(StepSeconds);
        AvoidanceAgent walker = Agent(Vector3.Zero, Vector3.Zero) with { Weight = 100 };
        AvoidanceAgent leader = Agent(new((2 * Radius) - overlap, 0, 0), Vector3.Zero) with
        {
            // A step of the ground can lift it fast.
            Velocity = new(-leaderSpeed, 47, 0),
            WantedVelocity = new(-leaderSpeed, 0, 0),
            Weight = 1,
            HasPrecedence = true,
        };

        Vector3 velocity = avoidance.ProposeVelocity(walker, [leader], [], maxSpeed: 0.1f, true);

        Assert.AreEqual(0, Vector3.Distance(new(-pushSpeed, 0, 0), velocity), 1e-3f);
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(60)]
    public void NobodyPushesThroughThoseWhoKeepTheirPlace(int stepsPerSecond)
    {
        DotRecastAvoidance avoidance = new(1f / stepsPerSecond);
        AvoidanceAgent[] row =
        [
            .. new[] { 0, -0.9f, 0.9f }.Select(x =>
                Agent(new(x, 0, 0), Vector3.Zero) with { KeepsPlace = true }),
        ];
        AvoidanceAgent walker = Agent(new(0.1f, 0, -2), new(0, 0, MaxSpeed));
        float nearest = float.PositiveInfinity;

        for (int step = 0; step < 10 * stepsPerSecond; step++)
        {
            Vector3 velocity = avoidance.ProposeVelocity(walker, row, [], MaxSpeed, true);
            walker = walker with { Position = walker.Position + (velocity / stepsPerSecond), Velocity = velocity };
            nearest = Math.Min(nearest, row.Min(other => Vector3.Distance(other.Position, walker.Position)));
        }

        Assert.AreEqual(2 * Radius, nearest, 1e-3f);
        Assert.IsLessThan(0, walker.Position.Z);
    }

    [TestMethod]
    public void WalkerSlidesPastSomebodyWhoKeepsItsPlaceAndIsLedOut()
    {
        AvoidanceAgent other = Agent(new(0, 0, 2 * Radius), Vector3.Zero) with { KeepsPlace = true };
        AvoidanceAgent touching = Agent(Vector3.Zero, Vector3.Zero);
        AvoidanceAgent inside = Agent(new(0, 0, 0.1f), Vector3.Zero);

        Vector3 past = Avoidance.KeepOut(touching, [other], new(1, 0, 3), MaxSpeed, StepSeconds);
        Vector3 led = Avoidance.KeepOut(inside, [other], new(0, 0, 3), MaxSpeed, StepSeconds);

        Assert.AreEqual(0, Vector3.Distance(new(1, 0, 0), past), 1e-4f);
        Assert.AreEqual(0, Vector3.Distance(new(0, 0, -0.1f), led * StepSeconds), 1e-4f);
    }

    [TestMethod]
    [DoNotParallelize]
    public void ProposingAllocatesNothing()
    {
        DotRecastAvoidance avoidance = new(StepSeconds);
        AvoidanceAgent walker = Agent(Vector3.Zero, new(MaxSpeed, 0, 0));
        AvoidanceAgent[] neighbors = [Agent(new(2, 0, 0), Vector3.Zero), Agent(new(0.5f, 0, 0.5f), Vector3.Zero)];

        Assert.AreEqual(0, Allocations.WhenWarm(() => avoidance.ProposeVelocity(walker, neighbors, Edges, MaxSpeed, false)));
    }

    private static GroundEdge[] WallsAround(float halfDoor, float halfWall) =>
    [
        new(new(-9, 0, -halfWall), new(-halfDoor, 0, -halfWall)),
        new(new(-halfDoor, 0, -halfWall), new(-halfDoor, 0, halfWall)),
        new(new(-halfDoor, 0, halfWall), new(-9, 0, halfWall)),
        new(new(9, 0, -halfWall), new(halfDoor, 0, -halfWall)),
        new(new(halfDoor, 0, -halfWall), new(halfDoor, 0, halfWall)),
        new(new(halfDoor, 0, halfWall), new(9, 0, halfWall)),
    ];

    private static AvoidanceAgent Agent(Vector3 position, Vector3 wanted) =>
        new() { Position = position, Radius = Radius, Velocity = wanted, WantedVelocity = wanted };

    // Those that have not come forward for a second force their way for the next one.
    private static int CountStuckAtDoor(int there, int back, int seconds)
    {
        DotRecastAvoidance avoidance = new(StepSeconds);
        Random random = new(1);
        List<Walker> walkers = [];
        for (int i = 0; i < there + back; i++)
        {
            int direction = i < there ? 1 : -1;
            int place = i < there ? i : i - there;
            float side = (((place % 5) - 2) * 1.1f) + (random.NextSingle() * 0.1f);
            walkers.Add(new(new(side, 0, -direction * (2 + (place / 5 * 1.1f))), direction));
        }
        for (int step = 0; step < seconds * 30 && walkers.Count > 0; step++)
        {
            AvoidanceAgent[] agents =
            [
                .. walkers.Select(walker =>
                    Agent(walker.Position, walker.Wanted) with { Velocity = walker.Velocity }),
            ];
            Vector3[] proposed = [.. walkers.Select((walker, index) => avoidance.ProposeVelocity(
                agents[index],
                [.. agents.Where((_, other) => other != index)
                    .OrderBy(other => Vector3.Distance(other.Position, walker.Position)).Take(8)],
                Edges,
                MaxSpeed,
                walker.StalledSeconds > 1))];
            for (int i = 0; i < walkers.Count; i++)
            {
                walkers[i].Move(proposed[i]);
            }
            walkers.RemoveAll(walker => walker.Progress > 3);
        }
        return walkers.Count;
    }

    private sealed class Walker(Vector3 position, int direction)
    {
        private float _farthest = position.Z * direction;

        public Vector3 Position { get; private set; } = position;

        public Vector3 Velocity { get; private set; }

        public float StalledSeconds { get; private set; }

        public float Progress => Position.Z * direction;

        public Vector3 Wanted
        {
            get
            {
                float room = HalfDoor - Radius - 0.02f;
                bool isBeside = Progress < -0.7f && Math.Abs(Position.X) > room;
                Vector3 target = Progress < 0.25f
                    ? new(Math.Clamp(Position.X, -room, room), 0, (isBeside ? -0.65f : 0.45f) * direction)
                    : new(Position.X, 0, 10 * direction);
                return Vector3.Normalize(target - Position) * MaxSpeed;
            }
        }

        public void Move(Vector3 velocity)
        {
            Vector3 moved = OutOfWalls(Position + (velocity * StepSeconds));
            Velocity = (moved - Position) / StepSeconds;
            Position = moved;
            StalledSeconds += StepSeconds;
            if (Progress > _farthest + 0.1f)
            {
                _farthest = Progress;
                StalledSeconds = 0;
            }
            else if (StalledSeconds > 2)
            {
                StalledSeconds = 0;
            }
        }

        private static Vector3 OutOfWalls(Vector3 position)
        {
            foreach (GroundEdge wall in Walls.Concat(Walls))
            {
                Vector3 along = wall.End - wall.Start;
                float share = Vector3.Dot(position - wall.Start, along) / along.LengthSquared();
                Vector3 nearest = wall.Start + (along * Math.Clamp(share, 0, 1));
                float distance = Vector3.Distance(position, nearest);
                if (distance < Radius)
                {
                    position = nearest + ((position - nearest) * (Radius / distance));
                }
            }
            return position;
        }
    }
}
