// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Presentation.Maps;

/// <summary>What a marker stands for, which is equal for as long as it is the same thing, so that a host can fade one that has left. The ids of a world mean nobody in another one, so begin
/// anew after a load.</summary>
/// <param name="Source">The <see cref="MapMarkerSource.Name"/> of its source.</param>
/// <param name="Who">Who or what it is, or the default for what is known by name.</param>
/// <param name="Name">The name of a place.</param>
/// <param name="Quest">The quest that leads there.</param>
/// <param name="Task">The task of the quest.</param>
public readonly record struct MapMarkerKey(string Source, EntityId Who = default, DefinitionId Name = default, DefinitionId Quest = default, string? Task = null);
