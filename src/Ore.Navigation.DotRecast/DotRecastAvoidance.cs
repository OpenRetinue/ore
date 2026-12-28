// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation.DotRecast;

/// <summary>
/// Avoidance by trying out velocities, as Detour's crowd does it. An instance is for one thread at a time, and looks at
/// 16 neighbours and 16 edges at most.
/// </summary>
public sealed class DotRecastAvoidance : IAvoidance
{
    private readonly float _stepSeconds;
    private readonly VelocitySampler _sampler = new();

    /// <param name="stepSeconds">How long a velocity is kept, which is one step of the simulation.</param>
    public DotRecastAvoidance(float stepSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepSeconds);
        _stepSeconds = stepSeconds;
    }

    /// <inheritdoc />
    public int MostNeighbors => VelocitySampler.MostCircles;

    /// <inheritdoc />
    public Vector3 ProposeVelocity(
        in AvoidanceAgent walker,
        ReadOnlySpan<AvoidanceAgent> neighbors,
        ReadOnlySpan<GroundEdge> edges,
        float maxSpeed,
        bool forcesItsWay)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxSpeed);
        Vector3 velocity = forcesItsWay || maxSpeed == 0
            ? walker.WantedVelocity
            : _sampler.Sample(walker, neighbors, edges, maxSpeed);
        Vector3 push = Avoidance.Push(walker, neighbors, _stepSeconds);
        velocity += push;
        float limit = Math.Max(maxSpeed, Math.Min(push.Length(), Avoidance.GetMostPushSpeed(walker, neighbors)));
        return Avoidance.KeepOut(walker, neighbors, velocity, limit, _stepSeconds);
    }
}
