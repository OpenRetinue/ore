// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>The sources of one target: the first of them, and how many there are.</summary>
internal readonly record struct LinkChain(EntityId First, int Count);
