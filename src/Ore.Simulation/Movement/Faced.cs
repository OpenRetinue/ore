// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>A body faces for the first time what a <see cref="Movement.Face"/> turns it to. Each tells this once at most, when all
/// bodies have moved.</summary>
/// <param name="Body">Who faces it.</param>
/// <param name="Face">The use of the rule.</param>
public readonly record struct Faced(EntityId Body, EntityId Face);
