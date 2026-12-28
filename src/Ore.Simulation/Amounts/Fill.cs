// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Rules;

namespace Ore.Simulation.Amounts;

/// <summary>Fills an amount of its owner, and ends at once. Life is set to the full life.</summary>
/// <param name="Amount">The id of an amount of the content, or <c>life</c>.</param>
public sealed record Fill(string Amount) : RuleParameters
{
    /// <summary>Whether whoever is down stands up, as when life comes back by itself. The dead stay dead.</summary>
    public bool Wakes { get; init; }
}
