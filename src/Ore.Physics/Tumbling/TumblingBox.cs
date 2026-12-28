// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
using System.Numerics;
using Ore.Physics.Shapes;

namespace Ore.Physics.Tumbling;

/// <summary>A box that falls freely, strikes what is solid and comes to rest, see <see cref="ISolidGround.Tumble"/>. It weighs the same everywhere.</summary>
/// <param name="Size">The full length along each of its axes, each above 0.</param>
/// <param name="Elasticity">The share of the speed towards a surface with which it leaves that again, from 0 to 1.</param>
/// <param name="Friction">The coefficient of friction, from 0. A strike at 45 degrees loses this share of the speed along the surface.</param>
public readonly record struct TumblingBox(Vector3 Size, float Elasticity, float Friction);

/// <summary>Where a box is and how it moves, in world space.</summary>
/// <param name="Position">Where its middle is.</param>
/// <param name="Orientation">How it is turned.</param>
/// <param name="Velocity">In metres per second.</param>
/// <param name="AngularVelocity">In radians per second about each axis.</param>
public readonly record struct TumbleMotion(Vector3 Position, Quaternion Orientation, Vector3 Velocity, Vector3 AngularVelocity);

/// <summary>The hardest strike of a box in a step.</summary>
/// <param name="Point">Where it touched.</param>
/// <param name="Normal">The direction away from the surface, of length 1.</param>
/// <param name="Speed">How fast it came towards the surface there, in metres per second, or 0 for no strike.</param>
public readonly record struct TumbleStrike(Vector3 Point, Vector3 Normal, float Speed);

/// <summary>A box that stands still and is solid.</summary>
/// <param name="Shape">Its size and how it is turned.</param>
/// <param name="Center">Where its middle is.</param>
public readonly record struct SolidBox(BoxShape Shape, Vector3 Center);
