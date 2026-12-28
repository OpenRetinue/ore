// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Facts;

/// <summary>A fact has another value now. It is told to the world for a fact of the world, and otherwise to whoever has it.</summary>
/// <param name="Fact">The fact.</param>
/// <param name="Before">The value before.</param>
/// <param name="After">The value now.</param>
/// <param name="Source">Who did it, or the default for nobody.</param>
public readonly record struct FactChanged(FactDefinition Fact, float Before, float After, EntityId Source);
