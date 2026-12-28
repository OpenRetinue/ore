// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>A game's own check whether one more claim fits on an entity. It is asked again when a value changes, and when the rule
/// that holds it wakes.</summary>
public abstract class ClaimFit<T>
    where T : struct
{
    /// <param name="target">What is claimed.</param>
    /// <param name="present">The values that are held there by other rules, the earliest first.</param>
    /// <param name="wanted">The value to add.</param>
    /// <param name="world">The world.</param>
    /// <returns>Why it does not fit, or null.</returns>
    protected internal abstract Refusal? Check(EntityId target, ReadOnlySpan<T> present, in T wanted, WorldView world);
}
