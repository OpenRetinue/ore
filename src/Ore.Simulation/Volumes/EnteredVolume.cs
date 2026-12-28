// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Volumes;

/// <summary>A body is inside a volume now. The rules of the body are told, then those of the volume. It cannot be refused. The rules of one that sleeps hear of it once it
/// is awake, before the rules of that step run, if the body is still inside. Nobody else hears of it again.</summary>
/// <remarks>The game hears it once, with the body as its target.</remarks>
/// <param name="Volume">The volume.</param>
/// <param name="Who">The body.</param>
public readonly record struct EnteredVolume(EntityId Volume, EntityId Who);
