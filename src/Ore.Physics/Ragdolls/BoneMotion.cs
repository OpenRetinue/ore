// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics.Ragdolls;

/// <summary>Where a bone is and how it moves, in world space.</summary>
/// <param name="Position">Where its origin is.</param>
/// <param name="Orientation">How it is turned.</param>
/// <param name="Velocity">How fast its origin moves, in metres per second.</param>
/// <param name="AngularVelocity">How fast it turns, in radians per second about each axis.</param>
public readonly record struct BoneMotion(Vector3 Position, Quaternion Orientation, Vector3 Velocity, Vector3 AngularVelocity);
