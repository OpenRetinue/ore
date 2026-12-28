// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>An amount of the target has fallen to 0, such as a guard, also since its maximum did. It is told after <see cref="AmountChanged"/>. Life does not tell
/// it.</summary>
/// <param name="Amount">The amount.</param>
/// <param name="Source">Who did it, or the default for nobody, such as when it faded by itself. They may be gone.</param>
public readonly record struct AmountEmptied(Amount Amount, EntityId Source);
