// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>The last call of a rule. It may still act on others, but start nothing that it would have to hear from.
/// A rule that was never told <see cref="Attached"/> is not told this either. Whoever watches the rule hears it through <see cref="IReactToWatched{TEvent}"/> in any case, also of a step
/// that never had its turn.</summary>
public readonly record struct Ended(EndReason Reason)
{
    /// <summary>Why it failed, or which condition stopped it, see <see cref="Rule{TParameters}.GetStoppedBy"/>.</summary>
    public Refusal? Why { get; init; }
}
