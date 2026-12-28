// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>What is left of a claim that was lost, until its rule hears of it. It has no link to the target any more, so it also
/// outlasts that.</summary>
/// <param name="Kind">The name of its kind.</param>
/// <param name="Target">What it was held on.</param>
/// <param name="Reason">Why it was lost.</param>
/// <param name="NewHolder">The rule that took it, if one did.</param>
internal readonly record struct LostClaim(string Kind, WeakId Target, ClaimLossReason Reason, WeakId NewHolder);
