// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>A rule, or an operation that it asked for, that failed with an exception. What the rule asked for in that call was
/// dropped, and the operation was refused.</summary>
/// <param name="Name">The name of the rule or the operation.</param>
/// <param name="Use">The use of the rule, which may have ended since, or the default when the game asked.</param>
/// <param name="Exception">What it failed with.</param>
public sealed record RuleError(string Name, EntityId Use, Exception Exception)
{
    /// <summary>What that use of the rule was given, which tells it from others of the same rule, or null for something that is no rule.</summary>
    public RuleParameters? Parameters { get; init; }
}
