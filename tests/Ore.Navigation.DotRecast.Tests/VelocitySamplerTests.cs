// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using DotRecast.Core.Numerics;
using DotRecast.Detour.Crowd;

namespace Ore.Navigation.DotRecast.Tests;

[TestClass]
public sealed class VelocitySamplerTests
{
    private readonly DtObstacleAvoidanceQuery _detour = new(VelocitySampler.MostCircles, VelocitySampler.MostEdges);

    private readonly DtObstacleAvoidanceParams _settings = new()
    {
        velBias = 0.4f,
        weightDesVel = 2,
        weightCurVel = 0.75f,
        weightSide = 0.75f,
        weightToi = 2.5f,
        horizTime = 0.5f,
        gridSize = 33,
        adaptiveDivs = 7,
        adaptiveRings = 2,
        adaptiveDepth = 3,
    };

    [TestMethod]
    public void SampleGivesWhatDetourGivesToTheLastBit()
    {
        Random random = new(3);
        VelocitySampler sampler = new();
        for (int round = 0; round < 20_000; round++)
        {
            float spread = 1 + (random.NextSingle() * 4);
            AvoidanceAgent walker = MakeAgent(random, 0.3f);
            AvoidanceAgent[] others = [.. Enumerable.Range(0, random.Next(20)).Select(_ => MakeAgent(random, spread))];
            GroundEdge[] edges = [.. Enumerable.Range(0, random.Next(3) == 0 ? random.Next(20) : 0).Select(_ => new GroundEdge(MakePoint(random, 3), MakePoint(random, 3)))];
            float speed = random.NextSingle() * 6;

            Vector3 found = sampler.Sample(walker, others, edges, speed);

            Vector3 expected = SampleWithDetour(walker, others, edges, speed);
            Assert.AreEqual(BitsOf(expected), BitsOf(found), $"Round {round}: {expected} and {found}.");
        }
    }

    [TestMethod]
    public void SampleAtTheSamePointAsAnotherGivesWhatDetourGives()
    {
        AvoidanceAgent walker = new() { Position = Vector3.Zero, Radius = 0.4f, Velocity = Vector3.UnitX, WantedVelocity = Vector3.UnitX };

        Vector3 found = new VelocitySampler().Sample(walker, [walker], [], 3);

        Assert.AreEqual(BitsOf(SampleWithDetour(walker, [walker], [], 3)), BitsOf(found));
    }

    private static (int X, int Z) BitsOf(Vector3 velocity) =>
        (BitConverter.SingleToInt32Bits(velocity.X), BitConverter.SingleToInt32Bits(velocity.Z));

    private static Vector3 MakePoint(Random random, float within) =>
        new((random.NextSingle() - 0.5f) * 2 * within, 0, (random.NextSingle() - 0.5f) * 2 * within);

    // Some stand, some go where they want, and some are at round places, where ties are likely.
    private static AvoidanceAgent MakeAgent(Random random, float within)
    {
        Vector3 position = MakePoint(random, within);
        Vector3 velocity = random.Next(4) == 0 ? Vector3.Zero : MakePoint(random, 3);
        return new()
        {
            Position = random.Next(6) == 0 ? Vector3.Round(position * 2) / 2 : position with { Y = random.NextSingle() },
            Radius = 0.2f + (random.NextSingle() * 0.6f),
            Velocity = velocity,
            WantedVelocity = random.Next(4) == 0 ? velocity : MakePoint(random, 3),
        };
    }

    private Vector3 SampleWithDetour(in AvoidanceAgent walker, AvoidanceAgent[] others, GroundEdge[] edges, float speed)
    {
        _detour.Reset();
        foreach (AvoidanceAgent other in others)
        {
            _detour.AddCircle(Of(other.Position), other.Radius, Of(other.Velocity), Of(other.WantedVelocity));
        }
        foreach (GroundEdge edge in edges)
        {
            _detour.AddSegment(Of(edge.Start), Of(edge.End));
        }
        _detour.SampleVelocityAdaptive(
            Of(walker.Position), walker.Radius, speed, Of(walker.Velocity), Of(walker.WantedVelocity), out RcVec3f found, _settings, null);
        return new(found.X, 0, found.Z);
    }

    private static RcVec3f Of(Vector3 vector) => new(vector.X, vector.Y, vector.Z);
}
