// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Told to a rule whose replacement was applied.</summary>
/// <param name="Before">The outcome that the rule was given.</param>
/// <param name="After">What it made of it. Rules after it may have changed it again.</param>
public readonly record struct OutcomeReplaced<TOutcome>(TOutcome Before, TOutcome After)
    where TOutcome : struct;
