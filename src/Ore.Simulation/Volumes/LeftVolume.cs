// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Volumes;

/// <summary>A body is no longer inside a volume. The rules of the body are told, then those of the volume, also when one of the two is
/// gone. It cannot be refused.</summary>
/// <remarks>The game hears it once, with the body as its target.</remarks>
/// <param name="Volume">The volume.</param>
/// <param name="Who">The body.</param>
/// <param name="Reason">Why.</param>
public readonly record struct LeftVolume(EntityId Volume, EntityId Who, LeftVolumeReason Reason);
