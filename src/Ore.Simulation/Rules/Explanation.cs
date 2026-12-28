// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Simulation.Rules;

/// <summary>What a value is and from where it began, for <see cref="WorldView.Explain"/>.</summary>
/// <param name="Start">The number before any contribution.</param>
/// <param name="Value">The number with all contributions and within its limits.</param>
public readonly record struct Explanation(double Start, double Value);
