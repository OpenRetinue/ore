// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>An amount of the target has risen to its maximum, such as a charge. It is told after <see cref="AmountChanged"/>. Life does not tell
/// it.</summary>
public readonly record struct AmountFilled(Amount Amount);
