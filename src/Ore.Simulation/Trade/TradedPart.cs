// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Trade;

/// <summary>What was paid in one amount for an item in its last trade.</summary>
/// <param name="Amount">The id of the amount.</param>
/// <param name="By">How much of it, for one of the item.</param>
internal readonly record struct TradedPart(string Amount, double By);
