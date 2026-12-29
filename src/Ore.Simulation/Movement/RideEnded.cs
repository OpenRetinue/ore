// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>A body rides no longer: the platform has arrived or is gone, or they have left it on the way.</summary>
/// <param name="Body">Who rode.</param>
/// <param name="Platform">The platform, which may be gone.</param>
/// <param name="Frame">Where the platform was as the ride ended.</param>
/// <param name="HasArrived">Whether it has arrived with them.</param>
/// <param name="Velocity">How fast the platform carried them in its last step, in metres per second in the world and with what its turning adds where they stood, such as to throw them on. It is
/// zero for whoever was in the air, as <see cref="WorldView.GetPlatformVelocity"/> is.</param>
public readonly record struct RideEnded(EntityId Body, EntityId Platform, PlatformFrame Frame, bool HasArrived, Vector3 Velocity);
