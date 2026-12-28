// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>What falls due: a state of an entity, or the entry with a key in a list. The key of a state is 0.</summary>
internal readonly record struct DueEntry(EntityId Entity, ulong Key);
