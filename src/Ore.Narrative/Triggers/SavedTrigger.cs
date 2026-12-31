// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Triggers;

namespace Ore.Narrative.Triggers;

/// <summary>What a save has of a trigger that is no longer as new. Its other memory is worked out anew when it begins.</summary>
/// <param name="Trigger">The trigger.</param>
/// <param name="State">How often it has fired, whether it is off, and which of its causes are met.</param>
/// <param name="Activator">The name of who came last, if they have one.</param>
/// <param name="Speaker">The name of who began the last talk that ended, if they have one.</param>
/// <param name="Listener">The name of who listened in it, if they have one.</param>
/// <param name="ActsAfterSeconds">What is left of its delay, or null if it does not wait to act.</param>
/// <param name="CoolsDownForSeconds">What is left of a cooldown that goes on after it has acted, or null.</param>
internal sealed record SavedTrigger(
    DefinitionId Trigger,
    TriggerState State,
    DefinitionId? Activator,
    DefinitionId? Speaker,
    DefinitionId? Listener,
    float? ActsAfterSeconds,
    float? CoolsDownForSeconds);

/// <param name="Changed">In the order of their ids. The world goes on while another thread may write them, so it has to be of what never changes.</param>
internal sealed record SavedTriggers(IEnumerable<SavedTrigger> Changed);
