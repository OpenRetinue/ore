// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>The answer of a <see cref="Choice{TSettings}"/>, from <see cref="DecisionContext"/>.</summary>
public readonly record struct Chosen
{
    internal RuleParameters? Order { get; init; }

    internal EntityId Target { get; init; }

    internal bool IsRenewed { get; init; }

    /// <summary>Whether an ability under way comes to its end before the order, if it is still for the same.</summary>
    internal bool IsNext { get; init; }

    internal bool IsRest { get; init; }

    /// <summary>Whether the beat of <see cref="UseAbilities.Every"/> is used up, also if nothing passed its chance.</summary>
    internal bool TakesBeat { get; init; }

    internal string? Why { get; init; }
}
