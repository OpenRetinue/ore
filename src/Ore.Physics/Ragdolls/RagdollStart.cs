// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics.Ragdolls;

/// <summary>How a body begins to fall.</summary>
/// <param name="Position">Where the root bone is.</param>
/// <param name="Orientation">How the body is turned, such as by its facing.</param>
/// <param name="Velocity">How fast the body was moving, in metres per second.</param>
public readonly record struct RagdollStart(Vector3 Position, Quaternion Orientation, Vector3 Velocity)
{
    /// <summary>How fast the body turns as a whole about its root bone, in radians per second about each axis.</summary>
    public Vector3 AngularVelocity { get; init; }
}
