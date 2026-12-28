// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Volumes;

/// <summary>A volume has another shape, or was turned off or on.</summary>
/// <param name="Volume">The volume.</param>
/// <param name="Before">How it was.</param>
/// <param name="After">How it is now.</param>
public readonly record struct VolumeChanged(EntityId Volume, Volume Before, Volume After);
