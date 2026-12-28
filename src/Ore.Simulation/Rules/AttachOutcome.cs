// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>What came of <see cref="Attach"/>.</summary>
/// <param name="Use">The use of the rule. If one was renewed, it is that one, and the identifier that was given when it was asked for
/// never exists.</param>
/// <param name="Kind">Whether it is new.</param>
public readonly record struct AttachOutcome(EntityId Use, AttachOutcomeKind Kind)
{
    internal StackPlan? Plan { get; init; }
}

/// <summary>What became of a use of a rule that was attached.</summary>
public enum AttachOutcomeKind
{
    /// <summary>It is new beside those that were there.</summary>
    Attached,

    /// <summary>One that was there was renewed, and nothing was attached.</summary>
    Renewed,

    /// <summary>It was attached in place of others.</summary>
    Replaced,
}
