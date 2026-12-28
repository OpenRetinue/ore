// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Somebody got, lost or rearranged items. It is told to the holder once for each <see cref="MoveItems"/>, however many items there
/// were, and once for each item that is created there. Whoever was created in the same step is not told of those.</summary>
/// <param name="Holder">The holder.</param>
/// <param name="By">Who did it, or the default for nobody.</param>
/// <param name="Cause">As in <see cref="MoveItems.Cause"/>.</param>
public readonly record struct ItemsChanged(EntityId Holder, EntityId By, DefinitionId Cause);
