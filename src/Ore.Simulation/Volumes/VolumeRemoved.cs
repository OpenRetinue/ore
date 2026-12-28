// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Volumes;

/// <summary>A volume was removed, and everybody has left it. The rules of the world are told.</summary>
/// <param name="Volume">The volume. It can be read until the next step begins.</param>
public readonly record struct VolumeRemoved(EntityId Volume);
