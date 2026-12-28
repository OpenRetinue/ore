// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>
/// One link, kept at its source. The sources of a target form a chain, in which each knows its neighbours. The serial
/// tells a link from an earlier one between the same entities.
/// </summary>
internal readonly record struct Link(EntityId Target, EntityId Previous, EntityId Next, ulong Serial);
