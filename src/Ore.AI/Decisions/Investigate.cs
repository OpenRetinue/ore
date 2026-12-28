// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Statuses;

namespace Ore.AI.Decisions;

/// <summary>Goes to where somebody unseen has struck the actor from, and looks there. Whoever was only told of a blow stays. It is over when they are there, when they see that
/// one or no longer know them, or when it would lead too far from where they belong. Then only another blow begins it anew. Content calls it <c>ai:investigate</c>.</summary>
/// <param name="Speed">In metres per second.</param>
public sealed record Investigate(float Speed) : ChoiceSettings
{
    /// <summary>With it the actor goes instead to where they last knew whoever gave them this status, such as one of a mood, and stays there. It is over when they have no such status or no longer know that one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DefinitionReference<StatusDefinition>? Status { get; init; }

    /// <summary>For how long they stand and wait after the first blow, in seconds. They set out with the first decision after that.</summary>
    public float WaitSeconds { get; init; }

    /// <summary>How near they go to the place, in metres.</summary>
    public float Within { get; init; } = 1.5f;

    /// <inheritdoc/>
    protected internal override string? FindFault() =>
        !(Speed > 0 && float.IsFinite(Speed)) ? "'speed' is above 0, and finite"
        : !(WaitSeconds >= 0 && float.IsFinite(WaitSeconds)) ? "'waitSeconds' is 0 or more, and finite"
        : Status is not null && WaitSeconds > 0 ? "'waitSeconds' counts from a blow, and not with 'status'"
        : !(Within >= 0 && float.IsFinite(Within)) ? "'within' is 0 or more, and finite"
        : null;
}
