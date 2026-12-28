// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Movement;

/// <summary>Where a platform is and how it is turned at one moment. It turns points of the world into points on the deck and back.</summary>
/// <param name="Position">The middle of its volume, in world coordinates.</param>
/// <param name="Facing">How that is turned, as <see cref="VolumeShape.Facing"/>.</param>
public readonly record struct PlatformFrame(Vector3 Position, float Facing)
{
    internal static PlatformFrame Of(in Volume deck) => new(deck.Position, deck.Shape.Facing);

    /// <summary>Where a point on the deck is in the world.</summary>
    /// <param name="offset">The point as <see cref="ToDeck"/> gives it.</param>
    public Vector3 ToWorld(Vector3 offset) => Position + Turn(offset, Facing);

    /// <summary>Where a point of the world is from the middle of the platform, as if that was not turned.</summary>
    public Vector3 ToDeck(Vector3 point) => Turn(point - Position, -Facing);

    private static Vector3 Turn(Vector3 way, float radians) =>
        radians == 0 ? way : Vector3.Transform(way, Quaternion.CreateFromAxisAngle(Vector3.UnitY, radians));
}
