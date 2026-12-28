// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>An amount that changes hands together with items, as in a trade. The one who pays needs to have it, and the one who gets it
/// needs room for it below the maximum.</summary>
/// <param name="From">Who pays, or the default for nobody, as for a shop whose money never ends.</param>
/// <param name="To">Who gets it, or the default for nobody.</param>
/// <param name="Amount">Which amount. Life is none of them.</param>
/// <param name="By">How much, above 0.</param>
public readonly record struct Payment(EntityId From, EntityId To, Amount Amount, double By)
{
    /// <summary>Whether whoever gets it takes only what fits below the maximum, and the rest is lost, as <see cref="AmountPaid.Left"/> tells. Otherwise nothing moves then.</summary>
    public bool PaysWhatFits { get; init; }
}
