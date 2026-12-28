// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>What is saved of a <see cref="Projectile"/>. Those whom it has struck are in a list.</summary>
internal readonly record struct ProjectileState(
    Vector3 Position,
    Vector3 Velocity,
    long TicksLeft,
    float Radius,
    float Gravity,
    float Mass,
    WeakId Shooter,
    WeakId Target,
    int PassesThrough,
    float? TurnRate,
    ProjectileAcceleration? Acceleration = null,
    CircleState? Circle = null,
    int Deflections = 0,
    Vector3? DeflectedAt = null,
    ProjectileApproach Approach = ProjectileApproach.NotBegun,
    ProjectileBounces? Bounces = null,
    float? HitsAgainAfter = null);

/// <summary>How far a projectile has come with whom it is aimed at, since its beginning or its last change.</summary>
internal enum ProjectileApproach
{
    /// <summary>It has not come nearer to them yet.</summary>
    NotBegun,

    /// <summary>It has come nearer to them.</summary>
    Nears,

    /// <summary>It has struck them or flown past them.</summary>
    IsOver,
}
