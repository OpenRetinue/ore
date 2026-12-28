// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>What is saved of a <see cref="ProjectileCircle"/>.</summary>
internal readonly record struct CircleState(
    WeakId Around, float Radius, float Height, float RadiansPerSecond, float Angle, float Tilt = 0, float TiltsAlong = 0, bool IsHeld = false)
{
    public CircleState(in ProjectileCircle circle)
        : this(new(circle.Around), circle.Radius, circle.Height, circle.RadiansPerSecond, circle.Angle, circle.Tilt, circle.TiltsAlong, circle.IsHeld)
    {
    }

    public ProjectileCircle ToCircle() => new(Around.Target, Radius, Height, RadiansPerSecond, Angle) { Tilt = Tilt, TiltsAlong = TiltsAlong, IsHeld = IsHeld };
}
