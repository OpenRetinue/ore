// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Trade;

/// <summary>What a price takes of one amount.</summary>
/// <param name="Amount">The amount, such as gold.</param>
/// <param name="By">How much, a whole number above 0.</param>
public readonly record struct PricePart(Amount Amount, double By);
