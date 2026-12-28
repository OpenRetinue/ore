// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Movement;

/// <summary>What <see cref="MovePlatform"/> did. It is told in each step of a ride.</summary>
/// <param name="Platform">The platform.</param>
/// <param name="Before">The volume as it was.</param>
/// <param name="After">The volume as it is now.</param>
/// <param name="HasLeft">Whether the ride began with this move.</param>
/// <param name="HasArrived">Whether the ride ended with it.</param>
public readonly record struct PlatformMoved(EntityId Platform, Volume Before, Volume After, bool HasLeft, bool HasArrived);
