// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Volumes;

/// <summary>There is a new volume. The rules of the world are told, once those of the volume are attached. Whoever is in it enters it only afterwards.</summary>
/// <param name="Volume">The volume.</param>
public readonly record struct VolumeCreated(EntityId Volume);
