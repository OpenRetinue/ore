// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>An amount of the target has risen to its maximum, such as a charge. It is told after <see cref="AmountChanged"/>, and not when the maximum falls to
/// what they have. Life does not tell it.</summary>
/// <param name="Amount">The amount.</param>
/// <param name="Source">Who did it, or the default for nobody, such as when it came back by itself. They may be gone.</param>
public readonly record struct AmountFilled(Amount Amount, EntityId Source);
