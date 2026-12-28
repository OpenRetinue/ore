// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>Lets a projectile circle around a body and along with it. It strikes bodies on its curved way, and walls do not stop it.
/// Nothing else steers it meanwhile: its velocity follows from the circle, and gravity, turning and acceleration wait.</summary>
/// <remarks>It flies on along its direction once a <see cref="ChangeProjectile"/> gives it a velocity, or the body is dead, away or gone, unless that
/// holds it, see <see cref="IsHeld"/>.</remarks>
/// <param name="Around">Whose body is in the middle.</param>
/// <param name="Radius">In metres.</param>
/// <param name="Height">Above the place where the body stands, in metres.</param>
/// <param name="RadiansPerSecond">How fast it goes round, at most <see cref="FastestTurn"/>. Below 0 it goes the other way.</param>
/// <param name="Angle">Where on the circle it is, seen from the middle, as a facing.</param>
public readonly record struct ProjectileCircle(EntityId Around, float Radius, float Height, float RadiansPerSecond, float Angle)
{
    /// <summary>In radians per second.</summary>
    public const float FastestTurn = 100;

    /// <summary>By how much the circle leans, in radians, or 0 for a level one. Above 0 it is higher on the left of <see cref="TiltsAlong"/>.</summary>
    public float Tilt { get; init; }

    /// <summary>The direction, as a facing, along which the circle stays level while it leans to the side.</summary>
    public float TiltsAlong { get; init; }

    /// <summary>Whether the projectile belongs to the body, as something that it holds. Then it is removed without a word once the body is dead, away or gone, it strikes nobody whom
    /// something solid parts from the middle of the body, and its blows come from there.</summary>
    public bool IsHeld { get; init; }

    /// <summary>The point on the circle, such as for the place where the projectile starts.</summary>
    /// <param name="place">Where the body stands.</param>
    public Vector3 GetPoint(Vector3 place) =>
        place + new Vector3(0, Height, 0) + Turn(new(Radius * MathF.Sin(Angle), 0, Radius * MathF.Cos(Angle)));

    /// <summary>Turns what is level into the plane of the circle.</summary>
    internal Vector3 Turn(Vector3 level) =>
        Tilt == 0 ? level : Vector3.Transform(level, Quaternion.CreateFromAxisAngle(new(MathF.Sin(TiltsAlong), 0, MathF.Cos(TiltsAlong)), Tilt));

    // The squares have to be finite, as for a velocity.
    internal bool IsPossible =>
        Radius >= 0 && Math.Abs(RadiansPerSecond) <= FastestTurn && float.IsFinite(Angle) && float.IsFinite(Tilt) && float.IsFinite(TiltsAlong)
            && Projectile.CanFlyWith(new(Radius * FastestTurn, Height, 0));
}
